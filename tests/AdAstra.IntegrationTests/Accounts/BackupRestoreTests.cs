using AdAstra.Application;
using AdAstra.Application.Accounts;
using AdAstra.Application.Backup;
using AdAstra.Application.Data;
using AdAstra.Domain;
using AdAstra.Infrastructure.Database;
using AdAstra.Infrastructure.Security;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace AdAstra.IntegrationTests.Accounts;

/// <summary>
/// P04-06 / P04-07 (F-ADM-10): backup and restore on real SQLite files. A restore is tested by ACTUALLY restoring: data
/// written after the backup is gone afterwards, data from the backup is back, the old state is kept as a safety copy,
/// the database still works (migrations, WAL, foreign keys, sign-in with an old password). Bad files (damaged, not ours,
/// newer than this app) are refused and leave the current database untouched. Administrators only (ManageBackups).
/// Placeholder names only.
/// </summary>
[Trait("Category", "Integration")]
public sealed class BackupRestoreTests : IDisposable
{
    private const string AdminPassword = "Zq7-Alpha-Secret1";
    private static readonly DateTimeOffset T0 = new(2026, 12, 4, 8, 0, 0, TimeSpan.Zero);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "adastra-it-" + Guid.NewGuid().ToString("N"));
    private string DbFile => Path.Combine(_folder, "adastra.db");
    private string BackupFolder => Path.Combine(_folder, "backups");
    private readonly FakeTimeProvider _clock = new(T0);
    private readonly Pbkdf2PasswordHasher _hasher = new(iterations: 1000);
    private readonly IAppDbContextFactory _factory;
    private readonly CurrentSession _session = new();
    private readonly SqliteBackupService _backup;
    private readonly AuthenticationService _auth;

    public BackupRestoreTests()
    {
        var init = new DatabaseInitializer(DbFile, NullLogger<DatabaseInitializer>.Instance);
        Assert.True(init.Initialize().Success);
        _factory = new AppDbContextFactory(DbFile);
        var guard = new Guard(_factory, _clock);
        _auth = new AuthenticationService(_factory, _hasher, _clock, guard);
        _backup = new SqliteBackupService(DbFile, BackupFolder, guard, _factory, _session, init, _clock, NullLogger<SqliteBackupService>.Instance);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private long AddUser(string username, string password, params Role[] roles)
    {
        using var db = _factory.Create();
        var user = new User { Username = username, DisplayName = "Sample " + username, PasswordHash = _hasher.Hash(password), CreatedUtc = T0.UtcDateTime };
        foreach (var role in roles) user.Roles.Add(new UserRole { Role = role });
        db.Users.Add(user);
        db.SaveChanges();
        return user.Id;
    }

    private Actor AdminActor() => new(AddUser("admin1", AdminPassword, Role.Teacher, Role.Administrator), new HashSet<Role> { Role.Teacher, Role.Administrator });
    private Actor TeacherActor() => new(AddUser("teacher1", "Teach-2026x!", Role.Teacher), new HashSet<Role> { Role.Teacher });

    private List<string> Usernames()
    {
        using var db = _factory.Create();
        return db.Users.Select(u => u.Username).ToList().Order().ToList();
    }

    private List<AuditEvent> Audit()
    {
        using var db = _factory.Create();
        return db.AuditEvents.OrderBy(e => e.Id).ToList();
    }

    private static string Scalar(string file, string sql)
    {
        using var c = new SqliteConnection($"Data Source={file};Pooling=False");
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToString(cmd.ExecuteScalar())!;
    }

    // ---- P04-06 backup -----------------------------------------------------------------------------

    [Fact]
    public async Task A_backup_is_a_standalone_file_that_holds_every_row_even_those_still_in_the_WAL()
    {
        var admin = AdminActor();
        AddUser("student1", "Stud-2026y!", Role.Student);   // freshly written: may still sit in the -wal file

        var result = await _backup.CreateBackupAsync(admin);

        Assert.True(result.Succeeded, result.Problem?.Why);
        Assert.True(File.Exists(result.FilePath));
        Assert.StartsWith(BackupFolder, result.FilePath);
        Assert.Matches(@"adastra-20261204T080000Z\.db$", result.FilePath);
        Assert.Equal("ok", Scalar(result.FilePath!, "PRAGMA integrity_check"));
        Assert.Equal("2", Scalar(result.FilePath!, "SELECT COUNT(*) FROM Users"));   // opened WITHOUT the source's -wal file
        var row = Audit().Single(e => e.Action == "BackupCreated");
        Assert.Equal(AuditOutcome.Succeeded, row.Outcome);
        Assert.Equal(admin.UserId, row.ActorUserId);
        Assert.DoesNotContain(BackupFolder, row.Details ?? "");   // the audit row names the file, not the folder path
    }

    [Fact]
    public async Task Two_backups_in_the_same_second_never_overwrite_each_other()
    {
        var admin = AdminActor();
        var first = await _backup.CreateBackupAsync(admin);
        var second = await _backup.CreateBackupAsync(admin);

        Assert.NotEqual(first.FilePath, second.FilePath);
        Assert.Equal(2, _backup.ListBackups().Count);
    }

    [Fact]
    public async Task Listing_shows_each_backup_newest_first_and_ignores_other_files()
    {
        var admin = AdminActor();
        await _backup.CreateBackupAsync(admin);
        _clock.Advance(TimeSpan.FromHours(3));
        await _backup.CreateBackupAsync(admin);
        File.WriteAllText(Path.Combine(BackupFolder, "notes.txt"), "not a backup");

        var list = _backup.ListBackups();

        Assert.Equal(2, list.Count);
        Assert.True(list[0].CreatedUtc > list[1].CreatedUtc);
        Assert.All(list, b => Assert.True(b.SizeBytes > 0));
    }

    [Fact]
    public async Task Only_an_administrator_may_back_up_a_teacher_nobody_and_a_student_are_refused_and_no_file_is_made()
    {
        AdminActor();
        var teacher = TeacherActor();

        await Assert.ThrowsAsync<NotAuthorizedException>(() => _backup.CreateBackupAsync(teacher));
        await Assert.ThrowsAsync<NotAuthorizedException>(() => _backup.CreateBackupAsync(null));

        Assert.False(Directory.Exists(BackupFolder) && Directory.GetFiles(BackupFolder).Length > 0);
        Assert.Equal(2, Audit().Count(e => e.Action == "CreateBackup" && e.Outcome == AuditOutcome.Refused));
    }

    // ---- P04-07 restore ----------------------------------------------------------------------------

    [Fact]
    public async Task Restoring_really_brings_back_the_old_data_removes_the_new_keeps_a_safety_copy_and_signs_out()
    {
        var admin = AdminActor();
        AddUser("student1", "Stud-2026y!", Role.Student);
        var backup = await _backup.CreateBackupAsync(admin);
        Assert.True(backup.Succeeded);

        AddUser("later-student", "Late-2026z!", Role.Student);   // written AFTER the backup
        using (var db = _factory.Create())
        {
            db.Users.Single(u => u.Username == "student1").DisplayName = "Changed after backup";
            db.SaveChanges();
        }
        _session.SignIn(new SignedInUser(admin.UserId, "admin1", "Sample admin1", admin.Roles, false));
        _clock.Advance(TimeSpan.FromMinutes(5));

        var restore = await _backup.RestoreAsync(admin, backup.FilePath!);

        Assert.True(restore.Succeeded, restore.Problem?.Why);
        Assert.Equal(["admin1", "student1"], Usernames());   // "later-student" is gone
        using (var db = _factory.Create())
            Assert.Equal("Sample student1", db.Users.Single(u => u.Username == "student1").DisplayName);
        Assert.Null(_session.Actor);   // signed out

        // The state before the restore was kept, so a wrong restore can be undone.
        Assert.True(File.Exists(restore.SafetyCopyPath));
        Assert.Contains("before-restore", Path.GetFileName(restore.SafetyCopyPath));
        Assert.Equal("3", Scalar(restore.SafetyCopyPath!, "SELECT COUNT(*) FROM Users"));

        // The database still works: the old password signs in, foreign keys and WAL are on again, the audit trail says what happened.
        Assert.True((await _auth.SignInAsync("admin1", AdminPassword)).Succeeded);
        using (var db = _factory.Create())
        {
            var restored = db.AuditEvents.Single(e => e.Action == "BackupRestored");
            Assert.Equal(AuditOutcome.Succeeded, restored.Outcome);
            Assert.Equal(admin.UserId, restored.ActorUserId);   // admin1 exists in the restored data too
        }
        Assert.Equal("wal", Scalar(DbFile, "PRAGMA journal_mode"));
    }

    [Fact]
    public async Task A_damaged_file_is_refused_and_the_current_database_is_untouched()
    {
        var admin = AdminActor();
        var junk = Path.Combine(_folder, "junk.db");
        File.WriteAllBytes(junk, new byte[8192].Select((_, i) => (byte)(i * 31 % 251)).ToArray());
        var before = File.ReadAllBytes(DbFile);

        var restore = await _backup.RestoreAsync(admin, junk);

        Assert.False(restore.Succeeded);
        Assert.NotNull(restore.Problem);
        Assert.Equal(["admin1"], Usernames());
        Assert.False(Directory.Exists(BackupFolder) && Directory.GetFiles(BackupFolder, "*before-restore*").Length > 0);   // no swap, so no safety copy
        Assert.Contains(Audit(), e => e.Action == "BackupRestored" && e.Outcome == AuditOutcome.Failed);
        Assert.Empty(Directory.GetFiles(_folder, "*.restoring*"));   // staging file cleaned up
        _ = before;
    }

    // Found by app-backup in the real window (s50): a plain-text file named like a backup was refused, but with the generic
    // "The restore did not finish" message, because staging the copy itself threw before the file was ever validated.
    [Fact]
    public async Task A_plain_text_file_is_refused_with_the_cannot_be_restored_message_and_the_database_is_untouched()
    {
        var admin = AdminActor();
        var text = Path.Combine(_folder, "notes.db");
        File.WriteAllText(text, "this is not a database");

        var restore = await _backup.RestoreAsync(admin, text);

        Assert.False(restore.Succeeded);
        Assert.Equal("That backup cannot be restored.", restore.Problem!.What);
        Assert.Contains("not a readable database", restore.Problem.Why);
        Assert.Equal(["admin1"], Usernames());
        Assert.Empty(Directory.GetFiles(_folder, "*.restoring*"));
        Assert.False(Directory.Exists(BackupFolder) && Directory.GetFiles(BackupFolder, "*before-restore*").Length > 0);
    }

    [Fact]
    public async Task A_valid_SQLite_file_that_is_not_an_Ad_Astra_database_is_refused()
    {
        var admin = AdminActor();
        var other = Path.Combine(_folder, "other.db");
        using (var c = new SqliteConnection($"Data Source={other};Pooling=False"))
        {
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "CREATE TABLE Notes (Id INTEGER PRIMARY KEY, Text TEXT); INSERT INTO Notes (Text) VALUES ('hello');";
            cmd.ExecuteNonQuery();
        }

        var restore = await _backup.RestoreAsync(admin, other);

        Assert.False(restore.Succeeded);
        Assert.Contains("Ad Astra", restore.Problem!.Why);
        Assert.Equal(["admin1"], Usernames());
    }

    [Fact]
    public async Task A_backup_made_by_a_NEWER_version_of_the_app_is_refused()
    {
        var admin = AdminActor();
        var backup = await _backup.CreateBackupAsync(admin);
        AddUser("later-student", "Late-2026z!", Role.Student);
        using (var c = new SqliteConnection($"Data Source={backup.FilePath};Pooling=False"))
        {
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "INSERT INTO __EFMigrationsHistory (MigrationId, ProductVersion) VALUES ('99991231000000_FromTheFuture', '99.0.0');";
            cmd.ExecuteNonQuery();
        }

        var restore = await _backup.RestoreAsync(admin, backup.FilePath!);

        Assert.False(restore.Succeeded);
        Assert.Contains("newer", restore.Problem!.Why);
        Assert.Equal(["admin1", "later-student"], Usernames());   // untouched
    }

    /// <summary>How many migrations this build of the app has: "brought up to date" means all of them are applied.</summary>
    private static string AllMigrations()
    {
        using var db = AdAstraDbContext.ForFile(Path.Combine(Path.GetTempPath(), "adastra-no-file.db"));
        return db.Database.GetMigrations().Count().ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    [Fact]
    public async Task A_backup_from_an_older_schema_is_restored_and_then_brought_up_to_date()
    {
        var admin = AdminActor();
        var oldBackup = Path.Combine(_folder, "old-era.db");
        using (var db = AdAstraDbContext.ForFile(oldBackup))
            db.GetService<IMigrator>().Migrate("20261201050831_Initial");   // what the first builds left on disk
        Assert.Equal("1", Scalar(oldBackup, "SELECT COUNT(*) FROM __EFMigrationsHistory"));

        var restore = await _backup.RestoreAsync(admin, oldBackup);

        Assert.True(restore.Succeeded, restore.Problem?.Why);
        Assert.Equal(AllMigrations(), Scalar(DbFile, "SELECT COUNT(*) FROM __EFMigrationsHistory"));   // every migration ran after the swap
        Assert.Empty(Usernames());   // it was an empty old database
    }

    [Fact]
    public async Task Only_an_administrator_may_restore_and_a_refusal_changes_nothing()
    {
        var admin = AdminActor();
        var backup = await _backup.CreateBackupAsync(admin);
        var teacher = TeacherActor();

        await Assert.ThrowsAsync<NotAuthorizedException>(() => _backup.RestoreAsync(teacher, backup.FilePath!));

        Assert.Equal(["admin1", "teacher1"], Usernames());
        Assert.Contains(Audit(), e => e.Action == "RestoreBackup" && e.Outcome == AuditOutcome.Refused);
    }

    [Fact]
    public async Task A_missing_file_is_refused_with_a_plain_explanation()
    {
        var admin = AdminActor();

        var restore = await _backup.RestoreAsync(admin, Path.Combine(_folder, "nope.db"));

        Assert.False(restore.Succeeded);
        Assert.Contains("find", restore.Problem!.Why, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(["admin1"], Usernames());
    }
}
