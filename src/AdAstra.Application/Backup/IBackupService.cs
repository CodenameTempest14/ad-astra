using AdAstra.Application.Accounts;

namespace AdAstra.Application.Backup;

/// <summary>A backup file found in the backup folder.</summary>
public sealed record BackupFile(string Path, DateTime CreatedUtc, long SizeBytes)
{
    public string Name => System.IO.Path.GetFileName(Path);
}

/// <summary>Outcome of a backup. On failure <see cref="Problem"/> explains it (what / why / fix) and no file is left behind.</summary>
public sealed record BackupResult(string? FilePath, UserFacingProblem? Problem)
{
    public bool Succeeded => Problem is null;
}

/// <summary>Outcome of a restore. <see cref="SafetyCopyPath"/> is the database as it was just before the swap.</summary>
public sealed record RestoreResult(string? SafetyCopyPath, UserFacingProblem? Problem)
{
    public bool Succeeded => Problem is null;
}

/// <summary>
/// Backup and restore of the one SQLite database (F-ADM-10, P04-06/07). Both need <see cref="Permission.ManageBackups"/>:
/// a refusal throws <see cref="NotAuthorizedException"/> and writes a <c>Refused</c> audit row (P04-04). Anything else
/// that goes wrong comes back as a <see cref="UserFacingProblem"/>, never as an exception.
/// </summary>
public interface IBackupService
{
    /// <summary>Copies the live database to <c>backups\adastra-&lt;UTC stamp&gt;.db</c> and checks the copy.</summary>
    Task<BackupResult> CreateBackupAsync(Actor? actor);

    /// <summary>
    /// The daily backup the app makes by itself (P04-F04, <see cref="ScheduledBackupRunner"/>): same copy and check as
    /// <see cref="CreateBackupAsync"/>, file name ends in <c>-scheduled</c>, audit row without a user. No permission is
    /// checked because no person asks for it; it only ever adds a file.
    /// </summary>
    Task<BackupResult> CreateScheduledBackupAsync();

    /// <summary>Backups in the folder, newest first.</summary>
    IReadOnlyList<BackupFile> ListBackups();

    /// <summary>
    /// Replaces the live database with a backup. Checks the file first (intact, an Ad Astra database, not newer than
    /// this app), keeps the current database as a safety copy, swaps, brings the schema up to date and signs the user out.
    /// </summary>
    Task<RestoreResult> RestoreAsync(Actor? actor, string backupFile);
}
