using AdAstra.Infrastructure.Database;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AdAstra.IntegrationTests.Database;

/// <summary>
/// P04-01 / DATABASE.md §1: every new migration is tested on a database made by the PREVIOUS migration that already
/// holds data, not only on an empty file. Here: a database left at <c>Initial</c> (what s01–s38 builds created on
/// every PC that ran the app) is upgraded by the normal start-up path, and nothing in it is lost or rebuilt.
/// </summary>
[Trait("Category", "Integration")]
public sealed class AccountsMigrationTests : IDisposable
{
    private const string InitialMigration = "20261201050831_Initial";
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "adastra-it-" + Guid.NewGuid().ToString("N"));
    private string DbFile => Path.Combine(_folder, "adastra.db");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private static string Scalar(string file, string sql)
    {
        using var c = new SqliteConnection($"Data Source={file};Pooling=False");
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToString(cmd.ExecuteScalar())!;
    }

    /// <summary>Builds the database exactly as an Initial-era app left it, with rows written by plain SQL (not by today's model).</summary>
    private void CreateInitialEraDatabaseWithRows()
    {
        Directory.CreateDirectory(_folder);
        using (var db = AdAstraDbContext.ForFile(DbFile))
            db.GetService<IMigrator>().Migrate(InitialMigration);

        using var c = new SqliteConnection($"Data Source={DbFile};Pooling=False");
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText =
            "INSERT INTO SchemaInfo (Key, Value) VALUES ('CreatedBy', 'Initial-era test');" +
            "INSERT INTO AppEvents (OccurredUtc, Kind, Message) VALUES ('2026-12-01 05:10:00', 'Startup', 'old row 1');" +
            "INSERT INTO AppEvents (OccurredUtc, Kind, Message) VALUES ('2026-12-02 06:20:00', 'Startup', 'old row 2');";
        cmd.ExecuteNonQuery();
    }

    /// <summary>How many migrations this build of the app has: "brought up to date" means all of them are applied.</summary>
    private static string AllMigrations()
    {
        using var db = AdAstraDbContext.ForFile(Path.Combine(Path.GetTempPath(), "adastra-no-file.db"));
        return db.Database.GetMigrations().Count().ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    [Fact]
    public void An_Initial_era_database_is_upgraded_at_start_up_and_keeps_its_rows()
    {
        CreateInitialEraDatabaseWithRows();
        Assert.Equal("1", Scalar(DbFile, "SELECT COUNT(*) FROM __EFMigrationsHistory"));

        var result = new DatabaseInitializer(DbFile, NullLogger<DatabaseInitializer>.Instance).Initialize();

        Assert.True(result.Success, result.Problem?.What);
        Assert.Equal(AllMigrations(), Scalar(DbFile, "SELECT COUNT(*) FROM __EFMigrationsHistory"));   // every later migration too
        Assert.Equal("Initial-era test", Scalar(DbFile, "SELECT Value FROM SchemaInfo WHERE Key = 'CreatedBy'"));
        Assert.Equal("2", Scalar(DbFile, "SELECT COUNT(*) FROM AppEvents WHERE Message LIKE 'old row %'"));
        Assert.Equal("4", Scalar(DbFile,
            "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name IN ('Users','UserRoles','AuditEvents','SystemSettings')"));
    }

    [Fact]
    public void The_upgrade_from_Initial_only_adds_and_never_drops_or_rebuilds_a_table()
    {
        // SQLite can't alter most columns in place; EF then copies the table to "ef_temp_<name>", drops the old one and
        // renames. That rebuild is where data gets lost, so this migration must not contain one.
        CreateInitialEraDatabaseWithRows();
        using var db = AdAstraDbContext.ForFile(DbFile);

        var script = db.GetService<IMigrator>().GenerateScript(fromMigration: InitialMigration);

        Assert.Contains("CREATE TABLE \"Users\"", script);   // the scan really looked at the new migration
        Assert.DoesNotContain("DROP TABLE", script, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ef_temp_", script, StringComparison.OrdinalIgnoreCase);
    }
}
