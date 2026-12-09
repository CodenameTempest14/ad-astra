using AdAstra.Infrastructure.Database;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AdAstra.IntegrationTests.Database;

/// <summary>
/// P05-F13 (F-TCH-11b, s81): the <c>AssessmentRunLimit</c> migration is tested on a database left at the PREVIOUS migration
/// (<c>Assessments</c>) that already holds an assessment: it is upgraded at start-up, the row survives with an unlimited run
/// limit, and the step only adds a column (no table rebuild).
/// </summary>
[Trait("Category", "Integration")]
public sealed class RunLimitMigrationTests : IDisposable
{
    private const string AssessmentsMigration = "20261207054213_Assessments";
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

    private void CreateAssessmentsEraDatabaseWithRows()
    {
        Directory.CreateDirectory(_folder);
        using (var db = AdAstraDbContext.ForFile(DbFile))
            db.GetService<IMigrator>().Migrate(AssessmentsMigration);

        using var c = new SqliteConnection($"Data Source={DbFile};Pooling=False");
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText =
            "INSERT INTO Users (Username, DisplayName, PasswordHash, MustChangePassword, Status, FailedSignIns, CreatedUtc) " +
            "VALUES ('teacher1', 'Sample Teacher', 'PBKDF2-SHA256$1$AAAA$AAAA', 0, 'Active', 0, '2026-12-08 08:00:00');" +
            "INSERT INTO Assessments (OwnerUserId, Title, Instructions, Mode, Status, MaxSubmissions, PenaltyPercent, FeedbackRelease, CreatedUtc, UpdatedUtc) " +
            "VALUES (1, 'Old quiz', '', 'Exam', 'Draft', 3, '10', 'AfterClose', '2026-12-08 08:00:00', '2026-12-08 08:00:00');";
        cmd.ExecuteNonQuery();
    }

    [Fact]
    public void An_Assessments_era_database_is_upgraded_and_its_assessment_gets_an_unlimited_run_limit()
    {
        CreateAssessmentsEraDatabaseWithRows();

        var result = new DatabaseInitializer(DbFile, NullLogger<DatabaseInitializer>.Instance).Initialize();

        Assert.True(result.Success, result.Problem?.What);
        Assert.Equal("Old quiz|3|1", Scalar(DbFile, "SELECT Title || '|' || MaxSubmissions || '|' || (MaxRunsPerQuestion IS NULL) FROM Assessments"));
    }

    [Fact]
    public void The_upgrade_from_Assessments_only_adds_a_column()
    {
        CreateAssessmentsEraDatabaseWithRows();
        using var db = AdAstraDbContext.ForFile(DbFile);

        var script = db.GetService<IMigrator>().GenerateScript(fromMigration: AssessmentsMigration);

        Assert.Contains("ADD \"MaxRunsPerQuestion\" INTEGER NULL", script);
        Assert.DoesNotContain("DROP TABLE", script, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ef_temp_", script, StringComparison.OrdinalIgnoreCase);
    }
}
