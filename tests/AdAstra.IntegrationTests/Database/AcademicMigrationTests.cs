using AdAstra.Infrastructure.Database;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AdAstra.IntegrationTests.Database;

/// <summary>
/// The academic-structure migration (F-ADM-04, s52) gets the same treatment as <see cref="AccountsMigrationTests"/>
/// (DATABASE.md §1): a database left at <c>Accounts</c>, what s39–s51 builds created, holding accounts, roles and
/// audit rows, is upgraded by the normal start-up path, and nothing in it is lost or rebuilt.
/// </summary>
[Trait("Category", "Integration")]
public sealed class AcademicMigrationTests : IDisposable
{
    private const string AccountsMigration = "20261203111334_Accounts";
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

    /// <summary>The database exactly as an Accounts-era app left it, with rows written by plain SQL (not by today's model).</summary>
    private void CreateAccountsEraDatabaseWithRows()
    {
        Directory.CreateDirectory(_folder);
        using (var db = AdAstraDbContext.ForFile(DbFile))
            db.GetService<IMigrator>().Migrate(AccountsMigration);

        using var c = new SqliteConnection($"Data Source={DbFile};Pooling=False");
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText =
            "INSERT INTO Users (Username, DisplayName, PasswordHash, MustChangePassword, Status, FailedSignIns, CreatedUtc) " +
            "VALUES ('admin1', 'Sample Admin', 'PBKDF2-SHA256$1$AAAA$AAAA', 0, 'Active', 0, '2026-12-03 08:00:00');" +
            "INSERT INTO Users (Username, DisplayName, PasswordHash, MustChangePassword, Status, FailedSignIns, CreatedUtc) " +
            "VALUES ('2026-0001', 'Sample Student', 'PBKDF2-SHA256$1$AAAA$AAAA', 1, 'Active', 2, '2026-12-03 09:00:00');" +
            "INSERT INTO UserRoles (UserId, Role) VALUES (1, 'Teacher'), (1, 'Administrator'), (2, 'Student');" +
            "INSERT INTO AuditEvents (OccurredUtc, ActorUserId, Action, Outcome) VALUES ('2026-12-03 08:00:00', 1, 'AccountCreated', 'Succeeded');" +
            "INSERT INTO SystemSettings (Key, Value) VALUES ('Accounts.PasswordMinimumLength', '10');";
        cmd.ExecuteNonQuery();
    }

    /// <summary>How many migrations this build of the app has: "upgraded" means all of them are applied.</summary>
    private static string AllMigrations()
    {
        using var db = AdAstraDbContext.ForFile(Path.Combine(Path.GetTempPath(), "adastra-no-file.db"));
        return db.Database.GetMigrations().Count().ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    [Fact]
    public void An_Accounts_era_database_is_upgraded_at_start_up_and_keeps_its_accounts()
    {
        CreateAccountsEraDatabaseWithRows();
        Assert.Equal("2", Scalar(DbFile, "SELECT COUNT(*) FROM __EFMigrationsHistory"));

        var result = new DatabaseInitializer(DbFile, NullLogger<DatabaseInitializer>.Instance).Initialize();

        Assert.True(result.Success, result.Problem?.What);
        Assert.Equal(AllMigrations(), Scalar(DbFile, "SELECT COUNT(*) FROM __EFMigrationsHistory"));   // this and every later migration
        Assert.Equal("2", Scalar(DbFile, "SELECT COUNT(*) FROM Users"));
        Assert.Equal("Administrator,Teacher", Scalar(DbFile, "SELECT group_concat(Role) FROM (SELECT Role FROM UserRoles WHERE UserId = 1 ORDER BY Role)"));
        Assert.Equal("2", Scalar(DbFile, "SELECT FailedSignIns FROM Users WHERE Username = '2026-0001'"));
        Assert.Equal("1", Scalar(DbFile, "SELECT COUNT(*) FROM AuditEvents"));
        Assert.Equal("10", Scalar(DbFile, "SELECT Value FROM SystemSettings"));
        Assert.Equal("6", Scalar(DbFile,
            "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name IN ('SchoolYears','Terms','Subjects','Sections','SectionTeachers','Enrolments')"));
        Assert.Equal("0", Scalar(DbFile, "SELECT COUNT(*) FROM pragma_foreign_key_check"));
    }

    [Fact]
    public void The_upgrade_from_Accounts_only_adds_and_never_drops_or_rebuilds_a_table()
    {
        CreateAccountsEraDatabaseWithRows();
        using var db = AdAstraDbContext.ForFile(DbFile);

        var script = db.GetService<IMigrator>().GenerateScript(fromMigration: AccountsMigration);

        Assert.Contains("CREATE TABLE \"Sections\"", script);   // the scan really looked at the new migration
        Assert.DoesNotContain("DROP TABLE", script, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ef_temp_", script, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ALTER TABLE \"Users\"", script, StringComparison.OrdinalIgnoreCase);
    }
}
