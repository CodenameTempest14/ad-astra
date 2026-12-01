using AdAstra.Application;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AdAstra.Infrastructure.Database;

/// <summary>
/// Opens the database, applies pending migrations and switches on WAL mode (D-027). Every failure becomes a
/// <see cref="UserFacingProblem"/> (what / why / fix); the technical exception goes to the log. A damaged
/// database file is never deleted or "repaired" automatically.
/// </summary>
public sealed class DatabaseInitializer(string databaseFile, ILogger<DatabaseInitializer> log) : IDatabaseInitializer
{
    // SQLite result codes we can explain. https://www.sqlite.org/rescode.html
    private const int Busy = 5, Locked = 6, ReadOnly = 8, Corrupt = 11, Full = 13, CantOpen = 14, NotADatabase = 26;

    public DatabaseInitResult Initialize()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(databaseFile))!);
            using var db = AdAstraDbContext.ForFile(databaseFile);
            db.Database.Migrate();
            db.Database.ExecuteSqlRaw("PRAGMA journal_mode=WAL;");   // stays on in the file; readers no longer block the writer
            log.LogInformation("Database ready: {DatabaseFile}", databaseFile);
            return DatabaseInitResult.Ok();
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Database initialisation failed for {DatabaseFile}", databaseFile);
            return DatabaseInitResult.Failed(Explain(ex));
        }
    }

    private UserFacingProblem Explain(Exception ex)
    {
        var what = $"Ad Astra could not open its database ({databaseFile}).";
        return ex switch
        {
            IOException or UnauthorizedAccessException => new(what,
                "The folder for the database cannot be created or written to (it may not exist, be read-only, or be blocked by a file with the same name).",
                "Check that the folder exists and that this Windows user may write to it, or choose another data folder. Then start Ad Astra again."),
            SqliteException { SqliteErrorCode: NotADatabase or Corrupt } => new(what,
                "The file is not a valid Ad Astra database. It is damaged, or it is a different kind of file.",
                "Do not delete it. Restore the latest backup, or move the file aside so Ad Astra can create a new empty database, and ask the administrator for help. The file was not changed."),
            SqliteException { SqliteErrorCode: CantOpen } => new(what,
                "Windows would not let Ad Astra open the file (wrong folder, missing permission, or the drive is not available).",
                "Check the path and the permissions for this Windows user, then start Ad Astra again."),
            SqliteException { SqliteErrorCode: ReadOnly } => new(what,
                "The database file is read-only.",
                "Remove the read-only flag from the file or its folder, then start Ad Astra again."),
            SqliteException { SqliteErrorCode: Full } => new(what,
                "The disk is full.",
                "Free some space on the drive and start Ad Astra again."),
            SqliteException { SqliteErrorCode: Busy or Locked } => new(what,
                "Another program or another copy of Ad Astra is using the database right now.",
                "Close other copies of Ad Astra (check the system tray and Task Manager) and start it again."),
            _ => new(what,
                $"An unexpected problem happened ({ex.GetType().Name}).",
                "Start Ad Astra again. If it keeps happening, send the newest file from the logs folder to the administrator."),
        };
    }
}
