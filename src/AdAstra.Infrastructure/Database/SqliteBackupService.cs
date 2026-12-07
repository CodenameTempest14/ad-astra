using System.Globalization;
using AdAstra.Application;
using AdAstra.Application.Accounts;
using AdAstra.Application.Backup;
using AdAstra.Application.Data;
using AdAstra.Domain;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AdAstra.Infrastructure.Database;

/// <summary>
/// P04-06/07 backup and restore with SQLite's online backup API (<see cref="SqliteConnection.BackupDatabase"/>, plan
/// choice 7). The copy is a complete standalone file even while the source is in WAL mode, and it is checked with
/// <c>PRAGMA integrity_check</c> before it counts as a backup. Restore rules, in order:
/// <list type="number">
/// <item>The chosen file is copied to a staging file next to the database and checked THERE: intact, has Ad Astra's
/// migration history, and no migration this app does not know (a newer app made it). Any failure deletes the staging
/// file and leaves the live database untouched.</item>
/// <item>The live database is saved as <c>adastra-&lt;stamp&gt;-before-restore.db</c> in the backup folder.</item>
/// <item>All connections are released (pooling is off, so disposed contexts hold nothing), stale <c>-wal</c>/<c>-shm</c>
/// files of the old database are removed and the staging file is moved over the database (same folder, same drive).</item>
/// <item>The normal start-up path runs (migrations, WAL), the session is signed out and an audit row is written INTO the
/// restored database (the old audit trail comes back with it; the row says who restored and from which file).</item>
/// </list>
/// The daily backup (P04-F04, <see cref="ScheduledBackupRunner"/>) uses the same copy with a <c>-scheduled</c> name; one lock
/// keeps backups and restores apart. The history is the list of files in the folder (no <c>BackupRecords</c> table: s59,
/// DATABASE.md). The backup folder's access rights are written up in SECURITY.md.
/// </summary>
public sealed class SqliteBackupService(
    string databaseFile,
    string backupFolder,
    Guard guard,
    IAppDbContextFactory factory,
    ICurrentSession session,
    IDatabaseInitializer initializer,
    TimeProvider clock,
    ILogger<SqliteBackupService> log) : IBackupService
{
    private const string BackupAction = "BackupCreated";
    private const string RestoreAction = "BackupRestored";
    private const string PruneAction = "BackupsPruned";
    private const string FilePattern = "adastra-*.db";

    /// <summary>One backup or restore at a time: the daily backup runs on its own timer and must not meet a restore's swap.</summary>
    private readonly SemaphoreSlim _busy = new(1, 1);

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    // ---- backup ------------------------------------------------------------------------------------

    public async Task<BackupResult> CreateBackupAsync(Actor? actor)
    {
        await guard.RequireAsync(actor, Permission.ManageBackups, "CreateBackup");
        return await BackUpAsync(actor, suffix: "", detailPrefix: "", prune: false);
    }

    public Task<BackupResult> CreateScheduledBackupAsync() => BackUpAsync(actor: null, suffix: "-scheduled", detailPrefix: "scheduled: ", prune: true);

    private async Task<BackupResult> BackUpAsync(Actor? actor, string suffix, string detailPrefix, bool prune)
    {
        await _busy.WaitAsync();
        try
        {
            var path = Copy(databaseFile, NewBackupPath(suffix));
            await AuditAsync(factory, actor, BackupAction, AuditOutcome.Succeeded, detailPrefix + Path.GetFileName(path));
            log.LogInformation("Backup written: {BackupFile}", path);
            if (prune) await PruneAsync(keep: path);   // only after a backup that succeeded: a failing PC keeps its old ones
            return new BackupResult(path, null);
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Backup failed");
            await AuditAsync(factory, actor, BackupAction, AuditOutcome.Failed, detailPrefix + "backup failed");
            return new BackupResult(null, new UserFacingProblem(
                "The backup could not be made.",
                Why(ex),
                "Check that the drive has free space and that this Windows user may write to the backup folder, then try again."));
        }
        finally
        {
            _busy.Release();
        }
    }

    public IReadOnlyList<BackupFile> ListBackups()
    {
        if (!Directory.Exists(backupFolder)) return [];
        return new DirectoryInfo(backupFolder).EnumerateFiles(FilePattern)
            .Select(f => new BackupFile(f.FullName, f.CreationTimeUtc, f.Length))
            .OrderByDescending(b => b.Path, StringComparer.Ordinal)   // the UTC stamp in the name sorts oldest to newest
            .ToList();
    }

    /// <summary>
    /// Deletes the scheduled backups <see cref="BackupRetention"/> no longer needs (caller holds the lock). Never the file
    /// just written, never a manual backup or a safety copy. A file that cannot be deleted is left for next time; nothing
    /// here can fail the backup. One audit row names how many went.
    /// </summary>
    private async Task PruneAsync(string keep)
    {
        var deleted = 0;
        try
        {
            foreach (var old in BackupRetention.ToDelete(ListBackups()))
            {
                if (string.Equals(old.Path, keep, StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    File.Delete(old.Path);
                    deleted++;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    log.LogWarning(ex, "Old scheduled backup {BackupFile} could not be deleted; tried again after the next backup", old.Path);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.LogWarning(ex, "The backup folder could not be read to remove old scheduled backups");
        }
        if (deleted == 0) return;
        log.LogInformation("Removed {Count} old scheduled backup(s)", deleted);
        await AuditAsync(factory, null, PruneAction, AuditOutcome.Succeeded, $"deleted {deleted} old scheduled backups");
    }

    // ---- restore -----------------------------------------------------------------------------------

    public async Task<RestoreResult> RestoreAsync(Actor? actor, string backupFile)
    {
        await guard.RequireAsync(actor, Permission.ManageBackups, "RestoreBackup");
        await _busy.WaitAsync();   // never swap the file while a (scheduled) backup copies it
        try
        {
            return await RestoreLockedAsync(actor, backupFile);
        }
        finally
        {
            _busy.Release();
        }
    }

    private async Task<RestoreResult> RestoreLockedAsync(Actor? actor, string backupFile)
    {
        var staging = databaseFile + ".restoring";
        try
        {
            if (!File.Exists(backupFile))
                return await FailAsync(actor, "the file is missing", "The backup file could not be found.",
                    "Ad Astra could not find that file. It may have been moved or deleted.", "Choose another backup from the list.");

            // 1. Stage and check. The chosen file itself is never opened for writing.
            // (A file that is not a database at all, e.g. plain text, already fails while it is copied, before Validate sees it: s50.)
            (string Why, string Fix)? problem;
            try
            {
                Copy(backupFile, staging, overwrite: true, check: false);
                problem = Validate(staging);
            }
            catch (SqliteException)
            {
                problem = NotReadable;
            }
            if (problem is not null)
            {
                DeleteQuietly(staging);
                return await FailAsync(actor, "file refused", "That backup cannot be restored.", problem.Value.Why, problem.Value.Fix);
            }

            // 2. Safety copy of what is live now.
            var safety = Copy(databaseFile, NewBackupPath(suffix: "-before-restore"));

            // 3. Swap. Nothing may hold the file; the old database's WAL files must not meet the new file.
            SqliteConnection.ClearAllPools();
            DeleteQuietly(databaseFile + "-wal");
            DeleteQuietly(databaseFile + "-shm");
            File.Move(staging, databaseFile, overwrite: true);
            DeleteQuietly(staging + "-wal");
            DeleteQuietly(staging + "-shm");

            // 4. Bring the schema up to date, sign out, record it.
            var init = initializer.Initialize();
            session.SignOut();
            if (!init.Success)
            {
                log.LogError("Database could not be opened after the restore: {Problem}", init.Problem?.Why);
                return new RestoreResult(safety, new UserFacingProblem(
                    "The backup was restored, but the database could not be opened afterwards.",
                    init.Problem?.Why ?? "unknown",
                    $"Your previous data is saved as {Path.GetFileName(safety)} in the backup folder. Ask the administrator for help."));
            }

            await AuditAsync(factory, actor, RestoreAction, AuditOutcome.Succeeded, $"from {Path.GetFileName(backupFile)}; previous data kept as {Path.GetFileName(safety)}");
            log.LogInformation("Restored from {BackupFile}; previous state in {SafetyCopy}", backupFile, safety);
            return new RestoreResult(safety, null);
        }
        catch (Exception ex) when (ex is not NotAuthorizedException)
        {
            log.LogError(ex, "Restore failed");
            DeleteQuietly(staging);
            return await FailAsync(actor, "restore failed", "The restore did not finish.", Why(ex),
                "Your current data was not changed unless the message says otherwise. Check the backup folder for a before-restore file and ask the administrator for help.");
        }
    }

    // ---- helpers -----------------------------------------------------------------------------------

    /// <summary>Intact, an Ad Astra database, and not newer than this app. Null = fine.</summary>
    private static (string Why, string Fix)? Validate(string file)
    {
        try
        {
            using (var c = new SqliteConnection(AdAstraDbContext.ConnectionString(file)))
            {
                c.Open();
                if (IntegrityCheck(c) != "ok")
                    return ("The file is damaged (SQLite's own check failed).", "Choose another backup. Backups from earlier days are in the same folder.");
            }

            using var db = AdAstraDbContext.ForFile(file);
            var applied = db.Database.GetAppliedMigrations().ToList();
            if (applied.Count == 0)
                return ("The file is not an Ad Astra database.", "Choose a file from the backup folder (its name starts with \"adastra-\").");
            if (applied.Except(db.Database.GetMigrations()).Any())
                return ("The backup was made by a newer version of Ad Astra than this one.", "Update Ad Astra on this PC first, or choose an older backup.");
            return null;
        }
        catch (SqliteException)
        {
            return NotReadable;
        }
    }

    private static readonly (string Why, string Fix) NotReadable =
        ("The file is not a readable database (it is damaged or a different kind of file).", "Choose another backup.");

    private string NewBackupPath(string suffix)
    {
        Directory.CreateDirectory(backupFolder);
        var stamp = Now.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        var path = Path.Combine(backupFolder, $"adastra-{stamp}{suffix}.db");
        for (var n = 2; File.Exists(path); n++)   // never overwrite an earlier backup
            path = Path.Combine(backupFolder, $"adastra-{stamp}{suffix}-{n}.db");
        return path;
    }

    /// <summary>
    /// Online backup of <paramref name="source"/> into <paramref name="destination"/>. Written to a ".partial" file first
    /// and renamed once it is checked, so a half-written file never looks like a backup.
    /// </summary>
    private static string Copy(string source, string destination, bool overwrite = false, bool check = true)
    {
        var partial = destination + ".partial";
        DeleteQuietly(partial);
        if (overwrite) DeleteQuietly(destination);
        try
        {
            using (var from = new SqliteConnection(AdAstraDbContext.ConnectionString(source)))
            using (var to = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = partial, Pooling = false }.ToString()))
            {
                from.Open();
                to.Open();
                from.BackupDatabase(to);
                if (check && IntegrityCheck(to) != "ok") throw new InvalidDataException("The copy failed SQLite's integrity check.");
            }
            File.Move(partial, destination, overwrite: false);
            DeleteQuietly(partial + "-wal");
            DeleteQuietly(partial + "-shm");
            return destination;
        }
        catch
        {
            DeleteQuietly(partial);
            DeleteQuietly(partial + "-wal");
            DeleteQuietly(partial + "-shm");
            throw;
        }
    }

    private static string IntegrityCheck(SqliteConnection c)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = "PRAGMA integrity_check;";
        return Convert.ToString(cmd.ExecuteScalar(), CultureInfo.InvariantCulture) ?? "";
    }

    private async Task<RestoreResult> FailAsync(Actor? actor, string detail, string what, string why, string fix)
    {
        await AuditAsync(factory, actor, RestoreAction, AuditOutcome.Failed, detail);
        return new RestoreResult(null, new UserFacingProblem(what, why, fix));
    }

    /// <summary>
    /// Writes one audit row. <paramref name="actor"/> may not exist in a restored database (the old accounts come back),
    /// so the actor column is filled only when that user is there. Details never hold a path or a secret (P04-08).
    /// </summary>
    private async Task AuditAsync(IAppDbContextFactory f, Actor? actor, string action, AuditOutcome outcome, string details)
    {
        try
        {
            using var db = f.Create();
            var actorId = actor is not null && await db.Users.AnyAsync(u => u.Id == actor.UserId) ? actor.UserId : (long?)null;
            db.AuditEvents.Add(new AuditEvent { OccurredUtc = Now, ActorUserId = actorId, Action = action, Outcome = outcome, Details = details });
            await db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Audit row {Action} could not be written", action);   // the operation's own result still stands
        }
    }

    private static string Why(Exception ex) => ex switch
    {
        IOException or UnauthorizedAccessException => "Windows would not let Ad Astra read or write a file (disk full, missing permission, or a program is using it).",
        _ => $"An unexpected problem happened ({ex.GetType().Name}).",
    };

    private static void DeleteQuietly(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (IOException) { /* a later step reports the real problem */ }
        catch (UnauthorizedAccessException) { }
    }
}
