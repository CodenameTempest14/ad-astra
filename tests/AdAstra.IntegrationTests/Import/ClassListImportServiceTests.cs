using AdAstra.Application.Accounts;
using AdAstra.Application.Import;
using AdAstra.Domain;
using AdAstra.Infrastructure.Security;
using AdAstra.IntegrationTests.Academic;
using Xunit;
using static AdAstra.IntegrationTests.Academic.AcademicTestBed;

namespace AdAstra.IntegrationTests.Import;

/// <summary>
/// F-ADM-03 (P04-F02): importing a class list into a section. Rules in DATABASE.md §3.4 item 4 ("Decided s54"): preview saves
/// nothing; confirm re-reads the database, skips error rows, creates missing students with an app-made password shown once,
/// only enrols students who already exist, and writes ONE audit row. Real SQLite; placeholder names only.
/// </summary>
[Trait("Category", "Integration")]
public sealed class ClassListImportServiceTests : IDisposable
{
    private readonly AcademicTestBed _bed = new();
    private readonly ClassListImportService _svc;

    public ClassListImportServiceTests() =>
        _svc = new ClassListImportService(_bed.Factory, new Guard(_bed.Factory, _bed.Clock), new Pbkdf2PasswordHasher(iterations: 1000), _bed.Clock);

    public void Dispose() => _bed.Dispose();

    private static ClassListRow Row(int line, string number, string name) => new(line, number, name);

    private static IReadOnlyList<ClassListRow> Rows(params (string Number, string Name)[] items) =>
        items.Select((x, i) => Row(i + 2, x.Number, x.Name)).ToList();

    private (int Users, int Enrolments, int Audits) Counts() =>
        (_bed.Count(db => db.Users), _bed.Count(db => db.Enrolments), _bed.Count(db => db.AuditEvents));

    // ---- preview -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Preview_says_what_each_row_would_do_and_saves_nothing()
    {
        var admin = _bed.Admin();
        var ids = await _bed.BuildBasicAsync(admin);
        _bed.AddUser("2026002", UserStatus.Active, Role.Student);
        var already = _bed.AddUser("2026003", UserStatus.Active, Role.Student);
        Assert.True((await _bed.Service.EnrolAsync(admin, ids.Section, already)).Succeeded);
        var before = Counts();

        var result = await _svc.PreviewAsync(admin, ids.Section, Rows(("2026001", "Sample One"), ("2026002", "Sample Two"), ("2026003", "Sample Three")));

        Assert.Null(result.Error);
        Assert.Equal(
            [ImportRowOutcome.CreateAndEnrol, ImportRowOutcome.EnrolExisting, ImportRowOutcome.AlreadyEnrolled],
            result.Preview!.Rows.Select(r => r.Outcome));
        Assert.Equal((1, 1, 1), (result.Preview.ToCreate, result.Preview.ToEnrolExisting, result.Preview.AlreadyEnrolled));
        Assert.Equal(before, Counts());
    }

    [Fact]
    public async Task Preview_flags_each_kind_of_bad_row_with_its_own_reason()
    {
        var admin = _bed.Admin();
        var ids = await _bed.BuildBasicAsync(admin);
        _bed.AddUser("t.someone", UserStatus.Active, Role.Teacher);
        _bed.AddUser("2026009", UserStatus.Deactivated, Role.Student);

        var result = await _svc.PreviewAsync(admin, ids.Section, new List<ClassListRow>
        {
            Row(2, "", "No Number"),
            Row(3, "bad number", "Has A Space"),
            Row(4, "2026001", "Sample One"),
            Row(5, "2026001", "Same Again"),
            Row(6, "2026001".ToUpperInvariant() + "X", "Sample X"),
            Row(7, "T.SOMEONE", "A Teacher"),
            Row(8, "2026009", "Gone Student"),
            Row(9, "2026010", ""),
        });

        Assert.Equal(
            [ImportRowError.MissingNumber, ImportRowError.InvalidUsername, null, ImportRowError.DuplicateInFile, null,
             ImportRowError.ExistingNotAStudent, ImportRowError.ExistingDeactivated, ImportRowError.MissingName],
            result.Preview!.Rows.Select(r => r.Error));
        Assert.Equal(6, result.Preview.Rows.Count(r => r.Outcome == ImportRowOutcome.Error));
    }

    [Fact]
    public async Task A_missing_name_is_only_a_problem_when_an_account_has_to_be_made()
    {
        var admin = _bed.Admin();
        var ids = await _bed.BuildBasicAsync(admin);
        _bed.AddUser("2026002", UserStatus.Active, Role.Student);

        var result = await _svc.PreviewAsync(admin, ids.Section, Rows(("2026002", ""), ("2026003", "")));

        Assert.Equal([ImportRowOutcome.EnrolExisting, ImportRowOutcome.Error], result.Preview!.Rows.Select(r => r.Outcome));
    }

    [Fact]
    public async Task A_duplicate_is_matched_ignoring_letter_case_and_the_first_one_wins()
    {
        var admin = _bed.Admin();
        var ids = await _bed.BuildBasicAsync(admin);

        var result = await _svc.PreviewAsync(admin, ids.Section, Rows(("Stu.A", "Sample A"), ("stu.a", "Sample A Again")));

        Assert.Equal([ImportRowOutcome.CreateAndEnrol, ImportRowOutcome.Error], result.Preview!.Rows.Select(r => r.Outcome));
        Assert.Equal(ImportRowError.DuplicateInFile, result.Preview.Rows[1].Error);
    }

    [Fact]
    public async Task An_archived_term_an_unknown_section_and_an_empty_list_are_refused()
    {
        var admin = _bed.Admin();
        var ids = await _bed.BuildBasicAsync(admin);

        Assert.Equal(ImportError.NothingToImport, (await _svc.PreviewAsync(admin, ids.Section, [])).Error);
        Assert.Equal(ImportError.SectionNotFound, (await _svc.PreviewAsync(admin, 9999, Rows(("2026001", "Sample One")))).Error);

        Assert.True((await _bed.Service.SetTermStatusAsync(admin, ids.Term, TermStatus.Archived)).Succeeded);
        Assert.Equal(ImportError.TermArchived, (await _svc.PreviewAsync(admin, ids.Section, Rows(("2026001", "Sample One")))).Error);
        var before = Counts();
        Assert.Equal(ImportError.TermArchived, (await _svc.ConfirmAsync(admin, ids.Section, Rows(("2026001", "Sample One")))).Error);
        Assert.Equal(before, Counts());
    }

    // ---- confirm -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Confirm_makes_active_students_with_a_password_to_change_and_enrols_them()
    {
        var admin = _bed.Admin();
        var ids = await _bed.BuildBasicAsync(admin);

        var result = await _svc.ConfirmAsync(admin, ids.Section, Rows(("2026001", "Sample One"), ("2026002", "  Sample   Two ")));

        Assert.Null(result.Error);
        Assert.Equal((2, 2, 0), (result.Created, result.Enrolled, result.Skipped.Count));
        Assert.Equal(["2026001", "2026002"], result.Issued.Select(i => i.Username));
        Assert.All(result.Issued, i => Assert.False(string.IsNullOrWhiteSpace(i.TemporaryPassword)));
        Assert.NotEqual(result.Issued[0].TemporaryPassword, result.Issued[1].TemporaryPassword);

        using var db = _bed.Factory.Create();
        var user = db.Users.Single(u => u.Username == "2026001");
        Assert.Equal(UserStatus.Active, user.Status);
        Assert.True(user.MustChangePassword);
        Assert.Equal([Role.Student], db.UserRoles.Where(r => r.UserId == user.Id).Select(r => r.Role).ToList());
        Assert.NotEqual(result.Issued[0].TemporaryPassword, user.PasswordHash);
        Assert.True(new Pbkdf2PasswordHasher(iterations: 1000).Verify(result.Issued[0].TemporaryPassword, user.PasswordHash) != PasswordVerification.Failed);
        Assert.Equal(2, db.Enrolments.Count(e => e.SectionId == ids.Section));
    }

    [Fact]
    public async Task An_existing_student_is_only_enrolled_nothing_else_about_them_changes()
    {
        var admin = _bed.Admin();
        var ids = await _bed.BuildBasicAsync(admin);
        var existing = _bed.AddUser("2026002", UserStatus.Active, Role.Student);
        string hashBefore;
        using (var db = _bed.Factory.Create()) hashBefore = db.Users.Single(u => u.Id == existing).PasswordHash;

        var result = await _svc.ConfirmAsync(admin, ids.Section, Rows(("2026002", "A Different Name")));

        Assert.Equal((0, 1), (result.Created, result.Enrolled));
        Assert.Empty(result.Issued);
        using var check = _bed.Factory.Create();
        var user = check.Users.Single(u => u.Id == existing);
        Assert.Equal(hashBefore, user.PasswordHash);
        Assert.Equal("Sample 2026002", user.DisplayName);
        Assert.Single(check.Enrolments.Where(e => e.SectionId == ids.Section && e.StudentUserId == existing));
    }

    [Fact]
    public async Task A_student_already_in_the_section_is_not_enrolled_twice_and_is_not_counted_as_new()
    {
        var admin = _bed.Admin();
        var ids = await _bed.BuildBasicAsync(admin);
        var already = _bed.AddUser("2026003", UserStatus.Active, Role.Student);
        await _bed.Service.EnrolAsync(admin, ids.Section, already);

        var result = await _svc.ConfirmAsync(admin, ids.Section, Rows(("2026003", "Sample Three"), ("2026004", "Sample Four")));

        Assert.Equal((1, 1), (result.Created, result.Enrolled));
        Assert.Equal(2, _bed.Count(db => db.Enrolments.Where(e => e.SectionId == ids.Section)));
    }

    [Fact]
    public async Task Error_rows_are_skipped_and_the_valid_rows_still_import()
    {
        var admin = _bed.Admin();
        var ids = await _bed.BuildBasicAsync(admin);
        _bed.AddUser("t.someone", UserStatus.Active, Role.Teacher);

        var result = await _svc.ConfirmAsync(admin, ids.Section, new List<ClassListRow>
        {
            Row(2, "2026001", "Sample One"), Row(3, "t.someone", "A Teacher"), Row(4, "", "No Number"), Row(5, "2026002", "Sample Two"),
        });

        Assert.Equal((2, 2), (result.Created, result.Enrolled));
        Assert.Equal([3, 4], result.Skipped.Select(s => s.Row.Line));
        Assert.Equal([ImportRowError.ExistingNotAStudent, ImportRowError.MissingNumber], result.Skipped.Select(s => s.Error));
        Assert.Equal(2, _bed.Count(db => db.Enrolments));   // the teacher was not enrolled
    }

    [Fact]
    public async Task Confirm_reads_the_database_again_so_a_student_made_since_the_preview_is_enrolled_not_duplicated()
    {
        var admin = _bed.Admin();
        var ids = await _bed.BuildBasicAsync(admin);
        var rows = Rows(("2026001", "Sample One"));
        var preview = await _svc.PreviewAsync(admin, ids.Section, rows);
        Assert.Equal(ImportRowOutcome.CreateAndEnrol, preview.Preview!.Rows[0].Outcome);

        _bed.AddUser("2026001", UserStatus.Active, Role.Student);   // someone made the account after the preview
        var result = await _svc.ConfirmAsync(admin, ids.Section, rows);

        Assert.Equal((0, 1), (result.Created, result.Enrolled));
        Assert.Empty(result.Issued);
        Assert.Equal(1, _bed.Count(db => db.Users.Where(u => u.Username == "2026001")));
    }

    [Fact]
    public async Task One_audit_row_for_the_whole_import_and_no_password_in_it()
    {
        var admin = _bed.Admin();
        var ids = await _bed.BuildBasicAsync(admin);
        _bed.AddUser("2026002", UserStatus.Active, Role.Student);
        var auditsBefore = _bed.Count(db => db.AuditEvents);

        var result = await _svc.ConfirmAsync(admin, ids.Section, Rows(("2026001", "Sample One"), ("2026002", "Sample Two"), ("", "Nobody")));

        Assert.Equal(auditsBefore + 1, _bed.Count(db => db.AuditEvents));
        var audit = Assert.Single(_bed.Audits("Imported"));
        Assert.Equal(admin.UserId, audit.ActorUserId);
        Assert.Equal("Section", audit.TargetType);
        Assert.Equal(ids.Section.ToString(), audit.TargetId);
        Assert.Equal(AuditOutcome.Succeeded, audit.Outcome);
        Assert.Equal("1 created, 2 enrolled, 1 skipped", audit.Details);
        Assert.DoesNotContain(result.Issued[0].TemporaryPassword, audit.Details);
    }

    [Fact]
    public async Task When_no_row_can_be_imported_nothing_is_saved_and_no_audit_row_is_written()
    {
        var admin = _bed.Admin();
        var ids = await _bed.BuildBasicAsync(admin);
        var before = Counts();

        var result = await _svc.ConfirmAsync(admin, ids.Section, Rows(("", "No Number"), ("bad number", "Space")));

        Assert.Equal(ImportError.NothingToImport, result.Error);
        Assert.Equal(before, Counts());
        Assert.Empty(_bed.Audits("Imported"));
    }

    // ---- who may -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Only_an_administrator_may_preview_or_import_and_a_refusal_changes_nothing()
    {
        var admin = _bed.Admin();
        var ids = await _bed.BuildBasicAsync(admin);
        var rows = Rows(("2026001", "Sample One"));

        foreach (var actor in new Actor?[] { _bed.Teacher(), _bed.Student(), null })
        {
            var before = Counts();
            await Assert.ThrowsAsync<NotAuthorizedException>(() => _svc.PreviewAsync(actor, ids.Section, rows));
            await Assert.ThrowsAsync<NotAuthorizedException>(() => _svc.ConfirmAsync(actor, ids.Section, rows));
            Assert.Equal(before.Users, Counts().Users);
            Assert.Equal(before.Enrolments, Counts().Enrolments);
        }
        Assert.Empty(_bed.Audits("Imported"));
    }
}
