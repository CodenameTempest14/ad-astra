using AdAstra.Domain;
using AdAstra.Infrastructure.Database;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AdAstra.IntegrationTests.Database;

/// <summary>
/// P6 plan step 3 (s91): the classroom-network tables (D-047, D-048; DATABASE.md §2.3). The migration is tested on a
/// database left at the PREVIOUS migration (<c>AssessmentRunLimit</c>) that already holds a published assessment, like
/// every migration before it. Then the rules the DATABASE itself must hold, so that no service bug and no race between
/// two requests can break them: one attempt per student and assessment, a re-sent submission key refused in its own
/// attempt, numbered submissions, one result per frozen test, one draft per question, unique token hashes, the status
/// words, times in order, and what a delete takes with it.
/// </summary>
[Trait("Category", "Integration")]
public sealed class NetworkMigrationTests : IDisposable
{
    private const string RunLimitMigration = "20261209010212_AssessmentRunLimit";
    private const string ClassroomNetworkMigration = "20261215015733_ClassroomNetwork";
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "adastra-it-" + Guid.NewGuid().ToString("N"));
    private string DbFile => Path.Combine(_folder, "adastra.db");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    /// <summary>Runs SQL with foreign keys ON (the app's own connection string) and returns the first value.</summary>
    private string Sql(string sql)
    {
        using var c = new SqliteConnection(AdAstraDbContext.ConnectionString(DbFile));
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToString(cmd.ExecuteScalar()) ?? "";
    }

    private SqliteException Refused(string sql) => Assert.IsType<SqliteException>(Record.Exception(() => Sql(sql)));

    private const string Day = "'2026-12-15 08:00:00'";

    /// <summary>
    /// A database at <c>AssessmentRunLimit</c> with a teacher (1), a student (2), a question (1), a published assessment (1)
    /// with one frozen question (1) and one hidden frozen test (1), given to a class the student is in.
    /// </summary>
    private void CreateRunLimitEraDatabaseWithRows()
    {
        Directory.CreateDirectory(_folder);
        using (var db = AdAstraDbContext.ForFile(DbFile))
            db.GetService<IMigrator>().Migrate(RunLimitMigration);

        Sql(
            "INSERT INTO Users (Username, DisplayName, PasswordHash, MustChangePassword, Status, FailedSignIns, CreatedUtc) VALUES " +
            $"('teacher1', 'Sample Teacher', 'PBKDF2-SHA256$1$AAAA$AAAA', 0, 'Active', 0, {Day})," +
            $"('2026-0001', 'Sample Student', 'PBKDF2-SHA256$1$AAAA$AAAA', 0, 'Active', 0, {Day});" +
            "INSERT INTO UserRoles (UserId, Role) VALUES (1, 'Teacher'), (2, 'Student');" +
            "INSERT INTO SchoolYears (Name, StartsOn, EndsOn) VALUES ('2026-2027', '2026-06-01', '2027-03-31');" +
            "INSERT INTO Terms (SchoolYearId, Name, StartsOn, EndsOn, Status) VALUES (1, '2nd Semester', '2026-11-01', '2027-03-31', 'Active');" +
            "INSERT INTO Subjects (Code, Name) VALUES ('CS101', 'Introduction to Programming');" +
            "INSERT INTO Sections (TermId, SubjectId, Name) VALUES (1, 1, 'BSCS 1-A');" +
            $"INSERT INTO Enrolments (SectionId, StudentUserId, EnrolledUtc) VALUES (1, 2, {Day});" +
            "INSERT INTO Questions (OwnerUserId, Title, Statement, StarterCode, Language, Difficulty, Tags, IsShared, ScoringMode, ReferenceSolution, IsReady, CreatedUtc, UpdatedUtc) " +
            $"VALUES (1, 'Sum', 'Add two numbers', '', 'python', 'Easy', '', 0, 'PartialCredit', 'print(3)', 1, {Day}, {Day});" +
            "INSERT INTO Assessments (OwnerUserId, Title, Instructions, Mode, Status, MaxSubmissions, MaxRunsPerQuestion, PenaltyPercent, FeedbackRelease, CreatedUtc, UpdatedUtc, PublishedUtc) " +
            $"VALUES (1, 'Quiz 1', '', 'Exam', 'Published', 3, NULL, '10.0', 'AfterClose', {Day}, {Day}, {Day});" +
            "INSERT INTO AssessmentQuestions (AssessmentId, QuestionId, Position, Points, FrozenTitle, FrozenStatement, FrozenStarterCode, FrozenLanguage, FrozenScoringMode) " +
            "VALUES (1, 1, 1, '10.0', 'Sum', 'Add two numbers', '', 'python', 'PartialCredit');" +
            "INSERT INTO AssessmentTestCases (AssessmentQuestionId, Position, Input, ExpectedOutput, IsHidden, ComparisonKind, AbsoluteTolerance, RelativeTolerance, Weight) " +
            "VALUES (1, 1, '1 2', '3', 1, 'Exact', 0, 0, '1.0');" +
            "INSERT INTO AssessmentSections (AssessmentId, SectionId, OpensUtc, ClosesUtc, TimeLimitMinutes) VALUES (1, 1, NULL, NULL, 60);");
    }

    /// <summary>The era database, upgraded by the normal start-up path.</summary>
    private void UpgradedDatabase()
    {
        CreateRunLimitEraDatabaseWithRows();
        var result = new DatabaseInitializer(DbFile, NullLogger<DatabaseInitializer>.Instance).Initialize();
        Assert.True(result.Success, result.Problem?.What);
    }

    // Rows the rule tests build on: lab PC 1, an attempt (1) of student 2 at assessment 1, and its first submission (1).
    private const string LabPc = $"INSERT INTO LabPcs (Name, RegisteredUtc, IsBlocked) VALUES ('LAB1-PC01', {Day}, 0);";
    private const string Attempt = $"INSERT INTO Attempts (AssessmentId, StudentUserId, StartedUtc, DeadlineUtc, Status) VALUES (1, 2, {Day}, '2026-12-15 09:00:00', 'InProgress');";

    private static string Submission(long attempt, int number, string key) =>
        $"INSERT INTO Submissions (AttemptId, AssessmentQuestionId, Number, Code, IdempotencyKey, ReceivedUtc, Status) VALUES ({attempt}, 1, {number}, 'print(3)', '{key}', {Day}, 'Queued');";

    private static string Session(string hash) =>
        $"INSERT INTO ClientSessions (UserId, LabPcId, TokenHash, CreatedUtc, LastUsedUtc, ExpiresUtc) VALUES (2, 1, '{hash}', {Day}, {Day}, '2026-12-15 10:00:00');";

    private static readonly string HashA = new('a', 64);
    private static readonly string HashB = new('b', 64);

    // ---- the migration itself ---------------------------------------------------------------------------------------

    [Fact]
    public void A_RunLimit_era_database_is_upgraded_at_start_up_and_keeps_its_rows()
    {
        UpgradedDatabase();

        Assert.Equal("2", Sql("SELECT COUNT(*) FROM Users"));
        Assert.Equal("Quiz 1|Published", Sql("SELECT Title || '|' || Status FROM Assessments"));
        Assert.Equal("1", Sql("SELECT COUNT(*) FROM AssessmentTestCases WHERE IsHidden = 1"));
        Assert.Equal("6", Sql(
            "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name IN ('LabPcs','ClientSessions','Attempts','Drafts','Submissions','SubmissionResults')"));
        Assert.Equal("ok", Sql("PRAGMA integrity_check"));
        Assert.Equal("0", Sql("SELECT COUNT(*) FROM pragma_foreign_key_check"));
    }

    [Fact]
    public void The_upgrade_from_RunLimit_only_adds_tables()
    {
        CreateRunLimitEraDatabaseWithRows();
        using var db = AdAstraDbContext.ForFile(DbFile);

        var script = db.GetService<IMigrator>().GenerateScript(fromMigration: RunLimitMigration, toMigration: ClassroomNetworkMigration);

        Assert.Contains("CREATE TABLE \"Submissions\"", script);
        Assert.DoesNotContain("DROP TABLE", script, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ef_temp_", script, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ALTER TABLE", script, StringComparison.OrdinalIgnoreCase);
    }

    // ---- s103: the draft key added to attempts (AttemptDraftKey) --------------------------------------------------------

    [Fact]
    public void Attempts_made_before_the_draft_key_each_get_their_own_random_key_on_upgrade()
    {
        CreateRunLimitEraDatabaseWithRows();
        using (var db = AdAstraDbContext.ForFile(DbFile))
            db.GetService<IMigrator>().Migrate(ClassroomNetworkMigration);
        Sql($"INSERT INTO Users (Username, DisplayName, PasswordHash, MustChangePassword, Status, FailedSignIns, CreatedUtc) VALUES ('2026-0002', 'Sample Student 2', 'PBKDF2-SHA256$1$AAAA$AAAA', 0, 'Active', 0, {Day});" +
            "INSERT INTO UserRoles (UserId, Role) VALUES (3, 'Student');" +
            Attempt +
            $"INSERT INTO Attempts (AssessmentId, StudentUserId, StartedUtc, DeadlineUtc, Status) VALUES (1, 3, {Day}, NULL, 'InProgress');");

        var result = new DatabaseInitializer(DbFile, NullLogger<DatabaseInitializer>.Instance).Initialize();

        Assert.True(result.Success, result.Problem?.What);
        Assert.Equal("2", Sql("SELECT COUNT(*) FROM Attempts WHERE length(DraftKey) = 32"));
        Assert.Equal("2", Sql("SELECT COUNT(DISTINCT DraftKey) FROM Attempts"));
        Assert.Equal("ok", Sql("PRAGMA integrity_check"));
    }

    [Fact]
    public void The_draft_key_upgrade_only_adds_a_column_and_fills_it()
    {
        CreateRunLimitEraDatabaseWithRows();
        using var db = AdAstraDbContext.ForFile(DbFile);

        var script = db.GetService<IMigrator>().GenerateScript(fromMigration: ClassroomNetworkMigration);

        Assert.Contains("ALTER TABLE \"Attempts\" ADD \"DraftKey\"", script);
        Assert.Contains("randomblob(32)", script, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("DROP TABLE", script, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ef_temp_", script, StringComparison.OrdinalIgnoreCase);
    }

    // ---- attempts: one per student and assessment, a host-recorded start, times in order -------------------------------

    [Fact]
    public void A_student_has_one_attempt_per_assessment_so_two_racing_starts_make_one_row()
    {
        UpgradedDatabase();
        Sql(Attempt);

        Assert.Contains("UNIQUE constraint failed", Refused(Attempt).Message);
    }

    [Theory]
    [InlineData("InProgress", "NULL", true)]
    [InlineData("Finished", "'2026-12-15 08:30:00'", true)]
    [InlineData("TimedOut", "'2026-12-15 09:00:00'", true)]
    [InlineData("Paused", "'2026-12-15 08:30:00'", false)]      // not a status (with a finish time, so only the status list can refuse it: s91 M13)
    [InlineData("InProgress", "'2026-12-15 08:30:00'", false)]  // still going, yet finished?
    [InlineData("Finished", "NULL", false)]                     // finished, but when?
    [InlineData("Finished", "'2026-12-15 07:59:59'", false)]    // finished before it started
    public void An_attempt_status_and_its_finish_time_agree(string status, string finishedUtc, bool accepted)
    {
        UpgradedDatabase();

        var error = Record.Exception(() => Sql(
            $"INSERT INTO Attempts (AssessmentId, StudentUserId, StartedUtc, Status, FinishedUtc) VALUES (1, 2, {Day}, '{status}', {finishedUtc});"));

        if (accepted) Assert.Null(error);
        else Assert.Contains("CHECK constraint failed", Assert.IsType<SqliteException>(error).Message);
    }

    [Theory]
    [InlineData("NULL", true)]                     // no time limit and no closing time
    [InlineData("'2026-12-15 09:00:00'", true)]
    [InlineData("'2026-12-15 08:00:00'", false)]   // a deadline at the start leaves no time
    [InlineData("'2026-12-15 07:00:00'", false)]
    public void A_deadline_comes_after_the_start(string deadlineUtc, bool accepted)
    {
        UpgradedDatabase();

        var error = Record.Exception(() => Sql(
            $"INSERT INTO Attempts (AssessmentId, StudentUserId, StartedUtc, DeadlineUtc, Status) VALUES (1, 2, {Day}, {deadlineUtc}, 'InProgress');"));

        if (accepted) Assert.Null(error);
        else Assert.Contains("CHECK constraint failed", Assert.IsType<SqliteException>(error).Message);
    }

    // ---- submissions: the duplicate rule (P06-11) and the numbering ---------------------------------------------------

    [Fact]
    public void A_resent_submission_key_is_refused_in_the_same_attempt()
    {
        UpgradedDatabase();
        Sql(Attempt + Submission(1, 1, "K-1"));

        Assert.Contains("UNIQUE constraint failed", Refused(Submission(1, 2, "K-1")).Message);
        Assert.Equal("1", Sql("SELECT COUNT(*) FROM Submissions"));
    }

    [Fact]
    public void The_same_key_in_another_students_attempt_is_a_different_submission()
    {
        // The key is scoped to the attempt: a student who sends someone else's key learns nothing and blocks nothing.
        UpgradedDatabase();
        Sql(
            "INSERT INTO Users (Username, DisplayName, PasswordHash, MustChangePassword, Status, FailedSignIns, CreatedUtc) " +
            $"VALUES ('2026-0002', 'Other Student', 'PBKDF2-SHA256$1$AAAA$AAAA', 0, 'Active', 0, {Day});" +
            Attempt +
            $"INSERT INTO Attempts (AssessmentId, StudentUserId, StartedUtc, Status) VALUES (1, 3, {Day}, 'InProgress');" +
            Submission(1, 1, "K-1"));

        Sql(Submission(2, 1, "K-1"));

        Assert.Equal("2", Sql("SELECT COUNT(*) FROM Submissions WHERE IdempotencyKey = 'K-1'"));
    }

    [Fact]
    public void Two_submissions_of_one_question_cannot_share_a_number()
    {
        UpgradedDatabase();
        Sql(Attempt + Submission(1, 1, "K-1"));

        Assert.Contains("UNIQUE constraint failed", Refused(Submission(1, 1, "K-2")).Message);
    }

    [Theory]
    [InlineData("Queued", "NULL", "NULL", true)]
    [InlineData("Grading", "NULL", "NULL", true)]
    [InlineData("Graded", "'2026-12-15 08:01:00'", "'7.5'", true)]
    [InlineData("Graded", "'2026-12-15 08:01:00'", "'0.0'", true)]
    [InlineData("Graded", "'2026-12-15 08:01:00'", "'10.0'", true)]     // decimal stored as text: '10.0' >= 0 must compare as a number
    [InlineData("Done", "NULL", "NULL", false)]                          // not a status
    [InlineData("Graded", "NULL", "'7.5'", false)]                       // graded, but when?
    [InlineData("Queued", "'2026-12-15 08:01:00'", "NULL", false)]       // waiting, yet graded?
    [InlineData("Graded", "'2026-12-15 08:01:00'", "'-1.0'", false)]     // a score below zero
    [InlineData("Queued", "NULL", "'5.0'", false)]                       // a score before grading
    [InlineData("Graded", "'2026-12-15 08:01:00'", "NULL", false)]       // graded without a score
    public void A_submission_status_its_grading_time_and_score_agree(string status, string gradedUtc, string score, bool accepted)
    {
        UpgradedDatabase();
        Sql(Attempt);

        var error = Record.Exception(() => Sql(
            "INSERT INTO Submissions (AttemptId, AssessmentQuestionId, Number, Code, IdempotencyKey, ReceivedUtc, Status, GradedUtc, Score) " +
            $"VALUES (1, 1, 1, '', 'K', {Day}, '{status}', {gradedUtc}, {score});"));

        if (accepted) Assert.Null(error);
        else Assert.Contains("CHECK constraint failed", Assert.IsType<SqliteException>(error).Message);
    }

    [Fact]
    public void A_submission_number_starts_at_one()
    {
        UpgradedDatabase();
        Sql(Attempt);

        Assert.Contains("CHECK constraint failed", Refused(Submission(1, 0, "K-0")).Message);
    }

    // ---- results and drafts ------------------------------------------------------------------------------------------

    [Fact]
    public void A_submission_has_one_result_per_frozen_test()
    {
        UpgradedDatabase();
        Sql(Attempt + Submission(1, 1, "K-1"));
        const string result = "INSERT INTO SubmissionResults (SubmissionId, AssessmentTestCaseId, Outcome, Verdict) VALUES (1, 1, 'Success', 'Passed');";
        Sql(result);

        Assert.Contains("UNIQUE constraint failed", Refused(result).Message);
    }

    [Theory]
    [InlineData("Success", "Passed", true)]
    [InlineData("RuntimeError", "Failed", true)]
    [InlineData("InternalError", "NotGraded", true)]
    [InlineData("Crashed", "Failed", false)]   // not an ExecutionOutcome
    [InlineData("Success", "Maybe", false)]    // not a TestVerdict
    public void A_result_holds_only_the_engines_words(string outcome, string verdict, bool accepted)
    {
        UpgradedDatabase();
        Sql(Attempt + Submission(1, 1, "K-1"));

        var error = Record.Exception(() => Sql(
            $"INSERT INTO SubmissionResults (SubmissionId, AssessmentTestCaseId, Outcome, Verdict) VALUES (1, 1, '{outcome}', '{verdict}');"));

        if (accepted) Assert.Null(error);
        else Assert.Contains("CHECK constraint failed", Assert.IsType<SqliteException>(error).Message);
    }

    [Fact]
    public void An_attempt_keeps_one_draft_per_question()
    {
        UpgradedDatabase();
        Sql(Attempt);
        Sql($"INSERT INTO Drafts (AttemptId, AssessmentQuestionId, Code, SavedUtc) VALUES (1, 1, 'print(1)', {Day});");

        // A later autosave with new code is still the same draft: the service overwrites the row, never adds one (s91 M06).
        var later = Refused("INSERT INTO Drafts (AttemptId, AssessmentQuestionId, Code, SavedUtc) VALUES (1, 1, 'print(2)', '2026-12-15 08:05:00');");

        Assert.Contains("UNIQUE constraint failed", later.Message);
    }

    // ---- lab PCs and sessions ----------------------------------------------------------------------------------------

    [Fact]
    public void Two_sessions_cannot_share_a_token_hash()
    {
        UpgradedDatabase();
        Sql(LabPc + Session(HashA));

        Assert.Contains("UNIQUE constraint failed", Refused(Session(HashA)).Message);
        Sql(Session(HashB));
    }

    [Theory]
    [InlineData(63)]
    [InlineData(65)]
    [InlineData(0)]
    public void A_token_hash_is_a_SHA256_in_hex(int length)
    {
        UpgradedDatabase();
        Sql(LabPc);

        Assert.Contains("CHECK constraint failed", Refused(Session(new string('c', length))).Message);
    }

    [Fact]
    public void A_session_expires_after_it_was_made()
    {
        UpgradedDatabase();
        Sql(LabPc);

        var refused = Refused(
            $"INSERT INTO ClientSessions (UserId, LabPcId, TokenHash, CreatedUtc, LastUsedUtc, ExpiresUtc) VALUES (2, 1, '{HashA}', {Day}, {Day}, {Day});");

        Assert.Contains("CHECK constraint failed", refused.Message);
    }

    [Fact]
    public void Lab_PC_names_are_unique_whatever_the_letter_case()
    {
        UpgradedDatabase();
        Sql(LabPc);

        Assert.Contains("UNIQUE constraint failed", Refused($"INSERT INTO LabPcs (Name, RegisteredUtc, IsBlocked) VALUES ('lab1-pc01', {Day}, 0);").Message);
    }

    // ---- what a delete takes with it ----------------------------------------------------------------------------------

    [Fact]
    public void Deleting_an_attempt_takes_its_drafts_submissions_and_results_with_it()
    {
        // Only a deliberate term delete (D-016, F-ADM-17) removes attempts; their parts must not be left behind.
        UpgradedDatabase();
        Sql(Attempt + Submission(1, 1, "K-1") +
            "INSERT INTO SubmissionResults (SubmissionId, AssessmentTestCaseId, Outcome, Verdict) VALUES (1, 1, 'Success', 'Passed');" +
            $"INSERT INTO Drafts (AttemptId, AssessmentQuestionId, Code, SavedUtc) VALUES (1, 1, 'print(1)', {Day});");

        Sql("DELETE FROM Attempts");

        Assert.Equal("0|0|0", Sql(
            "SELECT (SELECT COUNT(*) FROM Submissions) || '|' || (SELECT COUNT(*) FROM SubmissionResults) || '|' || (SELECT COUNT(*) FROM Drafts)"));
    }

    /// <summary>
    /// Each case seeds only the row under test, and the student's enrolment and role are removed first (both RESTRICT the
    /// student's delete already), so the refusal can only come from the new key: turned into CASCADE, its case goes red.
    /// </summary>
    [Theory]
    [InlineData("attempt", "DELETE FROM Assessments")]                 // an assessment a student has taken
    [InlineData("attempt", "DELETE FROM Users WHERE Id = 2")]          // a student with an attempt (deactivated, never deleted)
    [InlineData("session", "DELETE FROM Users WHERE Id = 2")]          // a student with a session
    [InlineData("session", "DELETE FROM LabPcs")]                      // a lab PC a session was opened on
    [InlineData("submission", "DELETE FROM AssessmentQuestions")]      // the frozen question a submission answers
    [InlineData("draft", "DELETE FROM AssessmentQuestions")]           // the frozen question a draft belongs to
    [InlineData("result", "DELETE FROM AssessmentTestCases")]          // the frozen test a result was graded by
    public void Student_work_and_sessions_block_the_delete_of_what_they_point_at(string seed, string delete)
    {
        UpgradedDatabase();
        Sql("DELETE FROM Enrolments; DELETE FROM UserRoles WHERE UserId = 2;" + seed switch
        {
            "attempt" => Attempt,
            "session" => LabPc + Session(HashA),
            "submission" => Attempt + Submission(1, 1, "K-1"),
            "draft" => Attempt + $"INSERT INTO Drafts (AttemptId, AssessmentQuestionId, Code, SavedUtc) VALUES (1, 1, '', {Day});",
            _ => Attempt + Submission(1, 1, "K-1") +
                 "INSERT INTO SubmissionResults (SubmissionId, AssessmentTestCaseId, Outcome, Verdict) VALUES (1, 1, 'Success', 'Passed');",
        });

        Assert.Contains("FOREIGN KEY constraint failed", Refused(delete).Message);
    }

    // ---- through EF, as the services will use it ----------------------------------------------------------------------

    [Fact]
    public async Task EF_finds_a_submission_by_attempt_and_key_and_reads_times_back_as_UTC()
    {
        UpgradedDatabase();
        var key = Guid.NewGuid();
        var started = new DateTime(2026, 12, 15, 8, 0, 0, DateTimeKind.Utc);
        var ct = TestContext.Current.CancellationToken;

        await using (var db = AdAstraDbContext.ForFile(DbFile))
        {
            var attempt = new Attempt { AssessmentId = 1, StudentUserId = 2, StartedUtc = started, DeadlineUtc = started.AddHours(1) };
            db.Attempts.Add(attempt);
            await db.SaveChangesAsync(ct);
            db.Submissions.Add(new Submission { AttemptId = attempt.Id, AssessmentQuestionId = 1, Number = 1, Code = "print(3)", IdempotencyKey = key, ReceivedUtc = started });
            await db.SaveChangesAsync(ct);
        }

        await using (var db = AdAstraDbContext.ForFile(DbFile))
        {
            var found = await db.Submissions.SingleAsync(s => s.AttemptId == 1 && s.IdempotencyKey == key, ct);
            var attempt = await db.Attempts.SingleAsync(ct);

            Assert.Equal(SubmissionStatus.Queued, found.Status);
            Assert.Equal(AttemptStatus.InProgress, attempt.Status);
            Assert.Equal(DateTimeKind.Utc, attempt.StartedUtc.Kind);
            Assert.Equal(started, attempt.StartedUtc);
        }
    }
}
