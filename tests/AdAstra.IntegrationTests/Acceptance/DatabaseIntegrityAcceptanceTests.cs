using System.Text.RegularExpressions;
using AdAstra.Application.Accounts;
using AdAstra.Application.Import;
using AdAstra.Domain;
using Microsoft.Data.Sqlite;
using Xunit;

namespace AdAstra.IntegrationTests.Acceptance;

/// <summary>
/// P04-22 acceptance: <b>database integrity tests pass.</b> The single rules (unique names, CHECKs, foreign keys, cascades)
/// are tested one by one in <c>AccountsSchemaTests</c>, <c>AcademicSchemaTests</c> and <c>DataAccessPatternTests</c>. This
/// class adds the whole picture:
/// <list type="number">
/// <item>after every kind of Phase 4 write, deletes, cascades, an import, a backup and a restore included, SQLite's own
/// <c>integrity_check</c> says ok, <c>foreign_key_check</c> finds no orphan, and every backup file is intact too;</item>
/// <item>the catalogue of integrity rules in the file (every foreign key with its delete rule, every unique index, every
/// CHECK) is exactly the designed one (DATABASE.md §2), so a rule cannot be dropped or loosened unnoticed;</item>
/// <item>a service write made of several rows that fails part-way leaves NOTHING behind (the failure is planted with a
/// test-only SQLite trigger, the way a full disk or a crash would interrupt it).</item>
/// </list>
/// Placeholder names only.
/// </summary>
[Trait("Category", "Integration")]
public sealed class DatabaseIntegrityAcceptanceTests : IAsyncLifetime
{
    private readonly PhaseFourBed _bed = new();
    private Actor _admin = null!;
    private long _term, _subject;

    public async ValueTask InitializeAsync()
    {
        _admin = _bed.AddUser("admin1", "Admin-2026a", UserStatus.Active, Role.Teacher, Role.Administrator);
        var year = await _bed.Academic.CreateSchoolYearAsync(_admin, "2026-2027", new(2026, 8, 1), new(2027, 5, 31));
        _term = (await _bed.Academic.CreateTermAsync(_admin, year.Id!.Value, "1st Semester", new(2026, 8, 1), new(2026, 12, 20))).Id!.Value;
        _subject = (await _bed.Academic.CreateSubjectAsync(_admin, "CS101", "Introduction to Programming")).Id!.Value;
    }

    public ValueTask DisposeAsync()
    {
        _bed.Dispose();
        return ValueTask.CompletedTask;
    }

    // ---- plain SQLite checks -----------------------------------------------------------------------------------------

    private static List<string> Rows(string file, string sql)
    {
        using var connection = new SqliteConnection($"Data Source={file};Mode=ReadOnly;Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        var rows = new List<string>();
        while (reader.Read())
            rows.Add(string.Join("|", Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? "" : Convert.ToString(reader.GetValue(i), System.Globalization.CultureInfo.InvariantCulture))));
        return rows;
    }

    private static void AssertIntact(string file)
    {
        Assert.Equal(["ok"], Rows(file, "PRAGMA integrity_check"));
        Assert.Empty(Rows(file, "PRAGMA foreign_key_check"));   // no row points at something that is not there
    }

    private void Execute(string sql)
    {
        using var connection = new SqliteConnection($"Data Source={_bed.DbFile};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private int Count(string table) => int.Parse(Rows(_bed.DbFile, $"SELECT COUNT(*) FROM \"{table}\"")[0], System.Globalization.CultureInfo.InvariantCulture);

    // ---- 1. a whole workload leaves an intact database -------------------------------------------------------------

    [Fact]
    public async Task After_every_kind_of_write_the_database_and_every_backup_are_intact_with_no_orphans()
    {
        var teacher = await _bed.Accounts.CreateAsync(_admin, "teacher1", "Sample Teacher", [Role.Teacher]);
        var student = await _bed.Accounts.CreateAsync(_admin, "student1", "Sample Student", [Role.Student]);
        var a = (await _bed.Academic.CreateSectionAsync(_admin, _term, _subject, "BSCS 1-A")).Id!.Value;
        var b = (await _bed.Academic.CreateSectionAsync(_admin, _term, _subject, "BSCS 1-B")).Id!.Value;
        await _bed.Academic.AssignTeacherAsync(_admin, a, teacher.UserId!.Value);
        await _bed.Academic.AssignTeacherAsync(_admin, b, teacher.UserId!.Value);
        await _bed.Academic.EnrolAsync(_admin, a, student.UserId!.Value);
        var import = await _bed.Import.ConfirmAsync(_admin, b, [new ClassListRow(2, "imported01", "Sample One"), new ClassListRow(3, "imported02", "Sample Two"), new ClassListRow(4, "student1", "Sample Student")]);
        Assert.Equal((2, 3), (import.Created, import.Enrolled));
        var backup = await _bed.Backup.CreateBackupAsync(_admin);

        await _bed.Accounts.ResetPasswordAsync(_admin, student.UserId!.Value);
        await _bed.Accounts.ChangeRolesAsync(_admin, teacher.UserId!.Value, [Role.Teacher, Role.Administrator]);
        await _bed.Accounts.DeactivateAsync(_admin, student.UserId!.Value);
        await _bed.Academic.UnenrolAsync(_admin, a, student.UserId!.Value);
        await _bed.Academic.RemoveTeacherAsync(_admin, a, teacher.UserId!.Value);
        Assert.True((await _bed.Academic.DeleteSectionAsync(_admin, b)).Succeeded);   // cascades its 3 enrolments and 1 teacher row
        await _bed.Academic.SetTermStatusAsync(_admin, _term, TermStatus.Archived);
        var scheduled = await _bed.Backup.CreateScheduledBackupAsync();
        AssertIntact(_bed.DbFile);

        Assert.True((await _bed.Backup.RestoreAsync(_admin, backup.FilePath!)).Succeeded);
        AssertIntact(_bed.DbFile);
        Assert.Equal(4, Count("Enrolments"));   // the restored state: student1 in A, and section B with its 3 students, are back

        var files = _bed.Backup.ListBackups();
        Assert.Equal(3, files.Count);   // manual, scheduled, and the safety copy made by the restore
        Assert.Contains(files, f => f.Path == scheduled.FilePath);
        foreach (var file in files) AssertIntact(file.Path);
    }

    // ---- 2. the integrity rules in the file are the designed ones --------------------------------------------------

    private List<string> Tables() => Rows(_bed.DbFile, "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' AND name <> '__EFMigrationsHistory' ORDER BY name");

    [Fact]
    public void Every_foreign_key_and_its_delete_rule_is_the_designed_one()
    {
        var keys = Tables()
            .SelectMany(t => Rows(_bed.DbFile, $"SELECT \"table\", \"from\", \"to\", on_delete FROM pragma_foreign_key_list('{t}')").Select(r => $"{t}.{r}"))
            .Order(StringComparer.Ordinal);

        // People and the school structure are never deleted by a cascade. Only a section's own link rows go with it (s52),
        // an assessment's own parts (s65), and an attempt's drafts, submissions and their results (s91, DATABASE.md §2.3).
        Assert.Equal(
        [
            "Accommodations.Assessments|AssessmentId|Id|CASCADE",
            "Accommodations.Users|StudentUserId|Id|RESTRICT",
            "AssessmentQuestions.Assessments|AssessmentId|Id|CASCADE",
            "AssessmentQuestions.Questions|QuestionId|Id|RESTRICT",
            "AssessmentSections.Assessments|AssessmentId|Id|CASCADE",
            "AssessmentSections.Sections|SectionId|Id|RESTRICT",
            "AssessmentTestCases.AssessmentQuestions|AssessmentQuestionId|Id|CASCADE",
            "Assessments.Users|OwnerUserId|Id|RESTRICT",
            "Attempts.Assessments|AssessmentId|Id|RESTRICT",
            "Attempts.Users|StudentUserId|Id|RESTRICT",
            "AuditEvents.Users|ActorUserId|Id|RESTRICT",
            "ClientSessions.LabPcs|LabPcId|Id|RESTRICT",
            "ClientSessions.Users|UserId|Id|RESTRICT",
            "Drafts.AssessmentQuestions|AssessmentQuestionId|Id|RESTRICT",
            "Drafts.Attempts|AttemptId|Id|CASCADE",
            "Enrolments.Sections|SectionId|Id|CASCADE",
            "Enrolments.Users|StudentUserId|Id|RESTRICT",
            "Questions.Users|OwnerUserId|Id|RESTRICT",
            "SectionTeachers.Sections|SectionId|Id|CASCADE",
            "SectionTeachers.Users|TeacherUserId|Id|RESTRICT",
            "Sections.Subjects|SubjectId|Id|RESTRICT",
            "Sections.Terms|TermId|Id|RESTRICT",
            "SubmissionResults.AssessmentTestCases|AssessmentTestCaseId|Id|RESTRICT",
            "SubmissionResults.Submissions|SubmissionId|Id|CASCADE",
            "Submissions.AssessmentQuestions|AssessmentQuestionId|Id|RESTRICT",
            "Submissions.Attempts|AttemptId|Id|CASCADE",
            "Terms.SchoolYears|SchoolYearId|Id|RESTRICT",
            "TestCases.Questions|QuestionId|Id|CASCADE",
            "UserRoles.Users|UserId|Id|RESTRICT",
        ], keys);
    }

    [Fact]
    public void Every_unique_rule_and_every_check_is_in_the_file()
    {
        var unique = Rows(_bed.DbFile, "SELECT name FROM sqlite_master WHERE type = 'index' AND sql LIKE 'CREATE UNIQUE INDEX%' ORDER BY name");
        Assert.Equal(["IX_Accommodations_AssessmentId_StudentUserId", "IX_AssessmentQuestions_AssessmentId_Position", "IX_AssessmentQuestions_AssessmentId_QuestionId", "IX_AssessmentTestCases_AssessmentQuestionId_Position", "IX_Attempts_AssessmentId_StudentUserId", "IX_ClientSessions_TokenHash", "IX_LabPcs_Name", "IX_SchoolYears_Name", "IX_Sections_TermId_SubjectId_Name", "IX_Subjects_Code", "IX_SubmissionResults_SubmissionId_AssessmentTestCaseId", "IX_Submissions_AttemptId_AssessmentQuestionId_Number", "IX_Submissions_AttemptId_IdempotencyKey", "IX_Terms_SchoolYearId_Name", "IX_TestCases_QuestionId_Position", "IX_Users_Username"], unique.Order(StringComparer.Ordinal));

        var checks = Rows(_bed.DbFile, "SELECT sql FROM sqlite_master WHERE type = 'table'")
            .SelectMany(sql => Regex.Matches(sql, "CONSTRAINT \"(CK_[A-Za-z_]+)\" CHECK").Select(m => m.Groups[1].Value))
            .Order(StringComparer.Ordinal);
        Assert.Equal(["CK_Accommodations_ExtraMinutes", "CK_Accommodations_Window", "CK_AssessmentQuestions_Points", "CK_AssessmentSections_TimeLimit", "CK_AssessmentSections_Window", "CK_AssessmentTestCases_ComparisonKind", "CK_AssessmentTestCases_Weight", "CK_Assessments_FeedbackRelease", "CK_Assessments_MaxSubmissions", "CK_Assessments_Mode", "CK_Assessments_Penalty", "CK_Assessments_Status", "CK_Attempts_Deadline", "CK_Attempts_Finished", "CK_Attempts_Status", "CK_AuditEvents_Outcome", "CK_ClientSessions_Expiry", "CK_ClientSessions_TokenHash", "CK_Questions_Difficulty", "CK_Questions_ScoringMode", "CK_SchoolYears_Dates", "CK_SubmissionResults_Outcome", "CK_SubmissionResults_Verdict", "CK_Submissions_Graded", "CK_Submissions_Number", "CK_Submissions_Score", "CK_Submissions_Status", "CK_Terms_Dates", "CK_Terms_Status", "CK_TestCases_ComparisonKind", "CK_TestCases_Weight", "CK_UserRoles_Role", "CK_Users_Status"], checks);

        // Every connection the app opens enforces the foreign keys above (SQLite's default is OFF).
        using var db = _bed.Factory.Create();
        var connection = (SqliteConnection)Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions.GetDbConnection(db.Database);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA foreign_keys";
        Assert.Equal(1L, command.ExecuteScalar());
    }

    // ---- 3. a write that fails part-way leaves nothing behind ------------------------------------------------------

    /// <summary>A trigger that makes SQLite abort the write, as a full disk or a crash would. Test-only, never in the app.</summary>
    private void PlantFailure(string name, string when) =>
        Execute($"CREATE TRIGGER \"{name}\" BEFORE INSERT ON {when} BEGIN SELECT RAISE(ABORT, 'planted failure'); END;");

    [Fact]
    public async Task An_import_that_fails_at_its_last_write_creates_no_account_and_enrols_nobody()
    {
        var section = (await _bed.Academic.CreateSectionAsync(_admin, _term, _subject, "BSCS 1-A")).Id!.Value;
        var before = _bed.Snapshot();
        var audits = _bed.Audit().Count;
        PlantFailure("fail_enrolment", "Enrolments");   // the accounts are saved one by one first, the enrolments last

        await Assert.ThrowsAnyAsync<Exception>(() => _bed.Import.ConfirmAsync(_admin, section,
            [new ClassListRow(2, "imported01", "Sample One"), new ClassListRow(3, "imported02", "Sample Two")]));

        Execute("DROP TRIGGER fail_enrolment");
        Assert.Equal(before, _bed.Snapshot());   // no half-made student accounts
        Assert.Equal(audits, _bed.Audit().Count);
        AssertIntact(_bed.DbFile);
    }

    [Fact]
    public async Task A_new_section_whose_audit_row_fails_is_not_kept()
    {
        var before = _bed.Snapshot();
        PlantFailure("fail_audit", "AuditEvents WHEN NEW.Action = 'SectionCreated'");

        await Assert.ThrowsAnyAsync<Exception>(() => _bed.Academic.CreateSectionAsync(_admin, _term, _subject, "BSCS 1-A"));

        Execute("DROP TRIGGER fail_audit");
        Assert.Equal(before, _bed.Snapshot());   // no section without its audit row
    }

    [Fact]
    public async Task A_section_delete_whose_audit_row_fails_keeps_the_section_and_its_people()
    {
        var teacher = _bed.AddUser("teacher1", "Teacher-2026a", UserStatus.Active, Role.Teacher);
        var student = _bed.AddUser("student1", "Student-2026a", UserStatus.Active, Role.Student);
        var section = (await _bed.Academic.CreateSectionAsync(_admin, _term, _subject, "BSCS 1-A")).Id!.Value;
        await _bed.Academic.AssignTeacherAsync(_admin, section, teacher.UserId);
        await _bed.Academic.EnrolAsync(_admin, section, student.UserId);
        var before = _bed.Snapshot();
        PlantFailure("fail_audit", "AuditEvents WHEN NEW.Action = 'SectionDeleted'");

        await Assert.ThrowsAnyAsync<Exception>(() => _bed.Academic.DeleteSectionAsync(_admin, section));

        Execute("DROP TRIGGER fail_audit");
        Assert.Equal(before, _bed.Snapshot());   // the cascade was undone with it
        Assert.Equal((1, 1), (Count("SectionTeachers"), Count("Enrolments")));
    }
}
