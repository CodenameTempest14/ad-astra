using AdAstra.Infrastructure.Database;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AdAstra.IntegrationTests.Database;

/// <summary>
/// The assessment-builder migration (P05-01) gets the same treatment as <see cref="AcademicMigrationTests"/> (DATABASE.md §1):
/// a database left at <c>AcademicStructure</c>, holding accounts, a section and audit rows, is upgraded by the normal
/// start-up path, and nothing in it is lost or rebuilt.
/// </summary>
[Trait("Category", "Integration")]
public sealed class AssessmentsMigrationTests : IDisposable
{
    private const string AcademicMigration = "20261204071808_AcademicStructure";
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

    private void CreateAcademicEraDatabaseWithRows()
    {
        Directory.CreateDirectory(_folder);
        using (var db = AdAstraDbContext.ForFile(DbFile))
            db.GetService<IMigrator>().Migrate(AcademicMigration);

        using var c = new SqliteConnection($"Data Source={DbFile};Pooling=False");
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText =
            "INSERT INTO Users (Username, DisplayName, PasswordHash, MustChangePassword, Status, FailedSignIns, CreatedUtc) " +
            "VALUES ('teacher1', 'Sample Teacher', 'PBKDF2-SHA256$1$AAAA$AAAA', 0, 'Active', 0, '2026-12-04 08:00:00');" +
            "INSERT INTO UserRoles (UserId, Role) VALUES (1, 'Teacher');" +
            "INSERT INTO SchoolYears (Name, StartsOn, EndsOn) VALUES ('2026-2027', '2026-06-01', '2027-03-31');" +
            "INSERT INTO Terms (SchoolYearId, Name, StartsOn, EndsOn, Status) VALUES (1, '1st Semester', '2026-06-01', '2026-10-31', 'Active');" +
            "INSERT INTO Subjects (Code, Name) VALUES ('CS101', 'Introduction to Programming');" +
            "INSERT INTO Sections (TermId, SubjectId, Name) VALUES (1, 1, 'BSCS 1-A');" +
            "INSERT INTO SectionTeachers (SectionId, TeacherUserId) VALUES (1, 1);" +
            "INSERT INTO AuditEvents (OccurredUtc, ActorUserId, Action, Outcome) VALUES ('2026-12-04 08:00:00', 1, 'AccountCreated', 'Succeeded');";
        cmd.ExecuteNonQuery();
    }

    private static string AllMigrations()
    {
        using var db = AdAstraDbContext.ForFile(Path.Combine(Path.GetTempPath(), "adastra-no-file.db"));
        return db.Database.GetMigrations().Count().ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    [Fact]
    public void An_AcademicStructure_era_database_is_upgraded_at_start_up_and_keeps_its_rows()
    {
        CreateAcademicEraDatabaseWithRows();
        Assert.Equal("3", Scalar(DbFile, "SELECT COUNT(*) FROM __EFMigrationsHistory"));

        var result = new DatabaseInitializer(DbFile, NullLogger<DatabaseInitializer>.Instance).Initialize();

        Assert.True(result.Success, result.Problem?.What);
        Assert.Equal(AllMigrations(), Scalar(DbFile, "SELECT COUNT(*) FROM __EFMigrationsHistory"));
        Assert.Equal("1", Scalar(DbFile, "SELECT COUNT(*) FROM Users"));
        Assert.Equal("BSCS 1-A", Scalar(DbFile, "SELECT Name FROM Sections"));
        Assert.Equal("1", Scalar(DbFile, "SELECT COUNT(*) FROM SectionTeachers"));
        Assert.Equal("1", Scalar(DbFile, "SELECT COUNT(*) FROM AuditEvents"));
        Assert.Equal("6", Scalar(DbFile,
            "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name IN ('Questions','TestCases','Assessments','AssessmentQuestions','AssessmentSections','Accommodations')"));
        Assert.Equal("0", Scalar(DbFile, "SELECT COUNT(*) FROM pragma_foreign_key_check"));
    }

    [Fact]
    public void The_upgrade_from_AcademicStructure_only_adds_and_never_drops_or_rebuilds_a_table()
    {
        CreateAcademicEraDatabaseWithRows();
        using var db = AdAstraDbContext.ForFile(DbFile);

        var script = db.GetService<IMigrator>().GenerateScript(fromMigration: AcademicMigration);

        Assert.Contains("CREATE TABLE \"Questions\"", script);
        Assert.DoesNotContain("DROP TABLE", script, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ef_temp_", script, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ALTER TABLE \"Users\"", script, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void The_tables_that_hold_the_frozen_copy_of_a_published_question_exist()
    {
        // D-044 (1): publishing stores a copy. The copy columns live on AssessmentQuestions, the frozen tests on their own table.
        // Schema only: the freeze behaviour itself is built and tested in P05-04.
        CreateAcademicEraDatabaseWithRows();
        Assert.True(new DatabaseInitializer(DbFile, NullLogger<DatabaseInitializer>.Instance).Initialize().Success);

        Assert.Equal("1", Scalar(DbFile, "SELECT COUNT(*) FROM pragma_table_info('AssessmentQuestions') WHERE name = 'FrozenStatement'"));
        Assert.Equal("1", Scalar(DbFile, "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name = 'AssessmentTestCases'"));
    }

    /// <summary>
    /// s68 finding: EF Core stores a <c>decimal</c> as TEXT ("25.0"), so a CHECK written as <c>"PenaltyPercent" &lt;= 100</c>
    /// compared text with text: 5 % and 25 % were refused and a weight of 0 was let in. The CHECKs now compare numbers.
    /// The values below are written exactly as EF writes them.
    /// </summary>
    [Theory]
    [InlineData("Assessments", "PenaltyPercent", "0.0", true)]
    [InlineData("Assessments", "PenaltyPercent", "5.0", true)]
    [InlineData("Assessments", "PenaltyPercent", "25.5", true)]
    [InlineData("Assessments", "PenaltyPercent", "100.0", true)]
    [InlineData("Assessments", "PenaltyPercent", "100.5", false)]
    [InlineData("Assessments", "PenaltyPercent", "-1.0", false)]
    [InlineData("AssessmentQuestions", "Points", "0.0", false)]
    [InlineData("AssessmentQuestions", "Points", "0.5", true)]
    [InlineData("AssessmentQuestions", "Points", "250.0", true)]
    [InlineData("TestCases", "Weight", "0.0", false)]
    [InlineData("TestCases", "Weight", "7.5", true)]
    [InlineData("AssessmentTestCases", "Weight", "0.0", false)]
    [InlineData("AssessmentTestCases", "Weight", "7.5", true)]
    public void A_decimal_CHECK_compares_numbers_not_text(string table, string column, string stored, bool accepted)
    {
        CreateAcademicEraDatabaseWithRows();
        Assert.True(new DatabaseInitializer(DbFile, NullLogger<DatabaseInitializer>.Instance).Initialize().Success);
        const string seed =
            "INSERT INTO Questions (OwnerUserId, Title, Statement, StarterCode, Language, Difficulty, Tags, IsShared, ScoringMode, ReferenceSolution, IsReady, CreatedUtc, UpdatedUtc) " +
            "VALUES (1, 'Sum', '', '', 'python', 'Easy', '', 0, 'PartialCredit', '', 0, '2026-12-07 08:00:00', '2026-12-07 08:00:00');" +
            "INSERT INTO Assessments (OwnerUserId, Title, Instructions, Mode, Status, PenaltyPercent, FeedbackRelease, CreatedUtc, UpdatedUtc) " +
            "VALUES (1, 'Quiz', '', 'Exam', 'Draft', '0.0', 'Immediately', '2026-12-07 08:00:00', '2026-12-07 08:00:00');" +
            "INSERT INTO AssessmentQuestions (AssessmentId, QuestionId, Position, Points) VALUES (1, 1, 1, '1.0');";
        Scalar(DbFile, seed);

        var write = table switch
        {
            "Assessments" or "AssessmentQuestions" => $"UPDATE \"{table}\" SET \"{column}\" = '{stored}'",
            "TestCases" => $"INSERT INTO TestCases (QuestionId, Position, Input, ExpectedOutput, IsHidden, ComparisonKind, AbsoluteTolerance, RelativeTolerance, Weight) VALUES (1, 1, '', '', 0, 'Exact', 0, 0, '{stored}')",
            _ => $"INSERT INTO AssessmentTestCases (AssessmentQuestionId, Position, Input, ExpectedOutput, IsHidden, ComparisonKind, AbsoluteTolerance, RelativeTolerance, Weight) VALUES (1, 1, '', '', 0, 'Exact', 0, 0, '{stored}')",
        };

        var error = Record.Exception(() => Scalar(DbFile, write));

        if (accepted) Assert.Null(error);
        else Assert.Contains("CHECK constraint failed", Assert.IsType<SqliteException>(error).Message);
    }
}
