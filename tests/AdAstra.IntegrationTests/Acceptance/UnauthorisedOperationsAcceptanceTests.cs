using System.Reflection;
using AdAstra.Application.Academic;
using AdAstra.Application.Accounts;
using AdAstra.Application.Import;
using AdAstra.Application.SystemSettings;
using AdAstra.Domain;
using AdAstra.Infrastructure.Database;
using Xunit;

namespace AdAstra.IntegrationTests.Acceptance;

/// <summary>
/// P04-21 acceptance: <b>unauthorised operations are rejected by the services</b>, not by the screens (CLAUDE.md: the
/// service layer is authoritative; hiding a button is not security). Every guarded service method of Phase 4 is in
/// <see cref="Calls"/> and is called directly, as a UI that hid the button would never stop anyone, by every kind of
/// caller that lacks the permission: nobody signed in, a Student, a Teacher. Each call must throw
/// <see cref="NotAuthorizedException"/>, write exactly one <c>Refused</c> audit row for that caller, and change nothing
/// else (every other table, read with plain SQL, and the backup folder). Reflection keeps the table complete: a new public
/// method that takes an <see cref="Actor"/> fails <see cref="Every_method_that_takes_an_actor_is_in_the_table"/> until it
/// is listed here. Also: a signed-in session is re-checked against the account as it is NOW (s60).
/// </summary>
[Trait("Category", "Integration")]
public sealed class UnauthorisedOperationsAcceptanceTests : IAsyncLifetime
{
    private const string StudentPassword = "Student-2026a";
    private const string NewPassword = "Renewed-2026b";

    private readonly PhaseFourBed _bed = new();
    private Actor _admin = null!, _teacher = null!, _student = null!;
    private long _otherStudent, _year, _term, _subject, _section, _question, _testCase, _assessment, _assessmentQuestion, _labPc;
    private string _backupFile = null!;

    /// <summary>Who may call a method. Everyone else is refused.</summary>
    private enum Allowed { AdministratorsOnly, TeachersAndAdministrators, StudentsOnly, AnyoneSignedIn }

    private sealed record Call(Allowed Allowed, Func<UnauthorisedOperationsAcceptanceTests, Actor?, Task> Invoke);

    /// <summary>Every guarded method, "Type.Method" → who may call it and a call with valid arguments.</summary>
    private static readonly Dictionary<string, Call> Calls = new()
    {
        // ---- accounts (ManageAccounts)
        ["AccountAdministrationService.ListAsync"] = new(Allowed.AdministratorsOnly, (t, a) => t._bed.Accounts.ListAsync(a, new AccountFilter())),
        ["AccountAdministrationService.CreateAsync"] = new(Allowed.AdministratorsOnly, (t, a) => t._bed.Accounts.CreateAsync(a, "newstudent", "Sample New", [Role.Student])),
        ["AccountAdministrationService.UpdateDisplayNameAsync"] = new(Allowed.AdministratorsOnly, (t, a) => t._bed.Accounts.UpdateDisplayNameAsync(a, t._student.UserId, "Sample Renamed")),
        ["AccountAdministrationService.ResetPasswordAsync"] = new(Allowed.AdministratorsOnly, (t, a) => t._bed.Accounts.ResetPasswordAsync(a, t._student.UserId)),
        ["AccountAdministrationService.ChangeRolesAsync"] = new(Allowed.AdministratorsOnly, (t, a) => t._bed.Accounts.ChangeRolesAsync(a, t._student.UserId, [Role.Teacher, Role.Administrator])),
        ["AccountAdministrationService.DeactivateAsync"] = new(Allowed.AdministratorsOnly, (t, a) => t._bed.Accounts.DeactivateAsync(a, t._student.UserId)),
        ["AccountAdministrationService.ReactivateAsync"] = new(Allowed.AdministratorsOnly, (t, a) => t._bed.Accounts.ReactivateAsync(a, t._student.UserId)),

        // ---- academic structure (ManageAcademicStructure)
        ["AcademicStructureService.GetAsync"] = new(Allowed.AdministratorsOnly, (t, a) => t._bed.Academic.GetAsync(a)),
        ["AcademicStructureService.GetRosterAsync"] = new(Allowed.AdministratorsOnly, (t, a) => t._bed.Academic.GetRosterAsync(a, t._section)),
        ["AcademicStructureService.CreateSchoolYearAsync"] = new(Allowed.AdministratorsOnly, (t, a) => t._bed.Academic.CreateSchoolYearAsync(a, "2027-2028", new(2027, 8, 1), new(2028, 5, 31))),
        ["AcademicStructureService.UpdateSchoolYearAsync"] = new(Allowed.AdministratorsOnly, (t, a) => t._bed.Academic.UpdateSchoolYearAsync(a, t._year, "SY 2026-2027", new(2026, 8, 1), new(2027, 5, 31))),
        ["AcademicStructureService.DeleteSchoolYearAsync"] = new(Allowed.AdministratorsOnly, (t, a) => t._bed.Academic.DeleteSchoolYearAsync(a, t._year)),
        ["AcademicStructureService.CreateTermAsync"] = new(Allowed.AdministratorsOnly, (t, a) => t._bed.Academic.CreateTermAsync(a, t._year, "2nd Semester", new(2027, 1, 5), new(2027, 5, 20))),
        ["AcademicStructureService.UpdateTermAsync"] = new(Allowed.AdministratorsOnly, (t, a) => t._bed.Academic.UpdateTermAsync(a, t._term, "First Semester", new(2026, 8, 1), new(2026, 12, 20))),
        ["AcademicStructureService.SetTermStatusAsync"] = new(Allowed.AdministratorsOnly, (t, a) => t._bed.Academic.SetTermStatusAsync(a, t._term, TermStatus.Archived)),
        ["AcademicStructureService.DeleteTermAsync"] = new(Allowed.AdministratorsOnly, (t, a) => t._bed.Academic.DeleteTermAsync(a, t._term)),
        ["AcademicStructureService.CreateSubjectAsync"] = new(Allowed.AdministratorsOnly, (t, a) => t._bed.Academic.CreateSubjectAsync(a, "CS102", "Data Structures")),
        ["AcademicStructureService.UpdateSubjectAsync"] = new(Allowed.AdministratorsOnly, (t, a) => t._bed.Academic.UpdateSubjectAsync(a, t._subject, "CS101", "Programming 1")),
        ["AcademicStructureService.DeleteSubjectAsync"] = new(Allowed.AdministratorsOnly, (t, a) => t._bed.Academic.DeleteSubjectAsync(a, t._subject)),
        ["AcademicStructureService.CreateSectionAsync"] = new(Allowed.AdministratorsOnly, (t, a) => t._bed.Academic.CreateSectionAsync(a, t._term, t._subject, "BSCS 1-B")),
        ["AcademicStructureService.RenameSectionAsync"] = new(Allowed.AdministratorsOnly, (t, a) => t._bed.Academic.RenameSectionAsync(a, t._section, "BSCS 1-Z")),
        ["AcademicStructureService.DeleteSectionAsync"] = new(Allowed.AdministratorsOnly, (t, a) => t._bed.Academic.DeleteSectionAsync(a, t._section)),
        ["AcademicStructureService.AssignTeacherAsync"] = new(Allowed.AdministratorsOnly, (t, a) => t._bed.Academic.AssignTeacherAsync(a, t._section, t._admin.UserId)),
        ["AcademicStructureService.RemoveTeacherAsync"] = new(Allowed.AdministratorsOnly, (t, a) => t._bed.Academic.RemoveTeacherAsync(a, t._section, t._teacher.UserId)),
        ["AcademicStructureService.EnrolAsync"] = new(Allowed.AdministratorsOnly, (t, a) => t._bed.Academic.EnrolAsync(a, t._section, t._otherStudent)),
        ["AcademicStructureService.UnenrolAsync"] = new(Allowed.AdministratorsOnly, (t, a) => t._bed.Academic.UnenrolAsync(a, t._section, t._student.UserId)),

        // ---- class-list import (ManageAcademicStructure + ImportClassLists)
        ["ClassListImportService.PreviewAsync"] = new(Allowed.AdministratorsOnly, (t, a) => t._bed.Import.PreviewAsync(a, t._section, [new ClassListRow(2, "imported01", "Sample Imported")])),
        ["ClassListImportService.ConfirmAsync"] = new(Allowed.AdministratorsOnly, (t, a) => t._bed.Import.ConfirmAsync(a, t._section, [new ClassListRow(2, "imported01", "Sample Imported")])),

        // ---- system settings (ManageSystemSettings)
        ["SystemSettingsService.GetAsync"] = new(Allowed.AdministratorsOnly, (t, a) => t._bed.Settings.GetAsync(a)),
        ["SystemSettingsService.UpdateAsync"] = new(Allowed.AdministratorsOnly, (t, a) => t._bed.Settings.UpdateAsync(a, new SystemSettingsValues("Sample School", 12))),

        // ---- backup and restore (ManageBackups)
        ["SqliteBackupService.CreateBackupAsync"] = new(Allowed.AdministratorsOnly, (t, a) => t._bed.Backup.CreateBackupAsync(a)),
        ["SqliteBackupService.RestoreAsync"] = new(Allowed.AdministratorsOnly, (t, a) => t._bed.Backup.RestoreAsync(a, t._backupFile)),

        // ---- a teacher's own classes (ViewOwnClasses)
        ["MyClassesService.GetMyClassesAsync"] = new(Allowed.TeachersAndAdministrators, (t, a) => t._bed.MyClasses.GetMyClassesAsync(a)),
        ["MyClassesService.GetRosterAsync"] = new(Allowed.TeachersAndAdministrators, (t, a) => t._bed.MyClasses.GetRosterAsync(a, t._section)),

        // ---- the question bank (ManageQuestions to write, ViewQuestionBank to read; both are Teacher permissions)
        ["QuestionService.GetAsync"] = new(Allowed.TeachersAndAdministrators, (t, a) => t._bed.Questions.GetAsync(a, t._question)),
        ["QuestionService.ListAsync"] = new(Allowed.TeachersAndAdministrators, (t, a) => t._bed.Questions.ListAsync(a, new())),
        ["QuestionService.CreateAsync"] = new(Allowed.TeachersAndAdministrators, (t, a) => t._bed.Questions.CreateAsync(a, SampleQuestion("Another"))),
        ["QuestionService.UpdateAsync"] = new(Allowed.TeachersAndAdministrators, (t, a) => t._bed.Questions.UpdateAsync(a, t._question, SampleQuestion("Renamed"))),
        ["QuestionService.CloneAsync"] = new(Allowed.TeachersAndAdministrators, (t, a) => t._bed.Questions.CloneAsync(a, t._question)),
        ["QuestionService.DeleteAsync"] = new(Allowed.TeachersAndAdministrators, (t, a) => t._bed.Questions.DeleteAsync(a, t._question)),

        // ---- the test cases of a question (same two permissions)
        ["TestCaseService.ListAsync"] = new(Allowed.TeachersAndAdministrators, (t, a) => t._bed.TestCases.ListAsync(a, t._question)),
        ["TestCaseService.StudentViewAsync"] = new(Allowed.TeachersAndAdministrators, (t, a) => t._bed.TestCases.StudentViewAsync(a, t._question)),
        ["TestCaseService.AddAsync"] = new(Allowed.TeachersAndAdministrators, (t, a) => t._bed.TestCases.AddAsync(a, t._question, SampleTest())),
        ["TestCaseService.UpdateAsync"] = new(Allowed.TeachersAndAdministrators, (t, a) => t._bed.TestCases.UpdateAsync(a, t._testCase, SampleTest())),
        ["TestCaseService.DeleteAsync"] = new(Allowed.TeachersAndAdministrators, (t, a) => t._bed.TestCases.DeleteAsync(a, t._testCase)),

        // ---- reference solution (ManageQuestions; owner only, P05-F04/F05)
        ["ReferenceSolutionService.CheckAsync"] = new(Allowed.TeachersAndAdministrators, (t, a) => t._bed.ReferenceSolutions.CheckAsync(a, t._question, CancellationToken.None)),
        ["ReferenceSolutionService.GenerateExpectedOutputsAsync"] = new(Allowed.TeachersAndAdministrators, (t, a) => t._bed.ReferenceSolutions.GenerateExpectedOutputsAsync(a, t._question, true, CancellationToken.None)),

        // ---- assessments (ManageAssessments to read and edit, PublishAssessment to publish; both are Teacher permissions)
        ["AssessmentService.ListAsync"] = new(Allowed.TeachersAndAdministrators, (t, a) => t._bed.Assessments.ListAsync(a)),
        ["AssessmentService.GetAsync"] = new(Allowed.TeachersAndAdministrators, (t, a) => t._bed.Assessments.GetAsync(a, t._assessment)),
        ["AssessmentService.PreviewAsync"] = new(Allowed.TeachersAndAdministrators, (t, a) => t._bed.Assessments.PreviewAsync(a, t._assessment)),
        ["AssessmentService.CreateAsync"] = new(Allowed.TeachersAndAdministrators, (t, a) => t._bed.Assessments.CreateAsync(a, SampleAssessment("Another"))),
        ["AssessmentService.UpdateAsync"] = new(Allowed.TeachersAndAdministrators, (t, a) => t._bed.Assessments.UpdateAsync(a, t._assessment, SampleAssessment("Renamed"))),
        ["AssessmentService.DeleteAsync"] = new(Allowed.TeachersAndAdministrators, (t, a) => t._bed.Assessments.DeleteAsync(a, t._assessment)),
        ["AssessmentService.AddQuestionAsync"] = new(Allowed.TeachersAndAdministrators, (t, a) => t._bed.Assessments.AddQuestionAsync(a, t._assessment, t._question, 2m)),
        ["AssessmentService.SetPointsAsync"] = new(Allowed.TeachersAndAdministrators, (t, a) => t._bed.Assessments.SetPointsAsync(a, t._assessmentQuestion, 3m)),
        ["AssessmentService.RemoveQuestionAsync"] = new(Allowed.TeachersAndAdministrators, (t, a) => t._bed.Assessments.RemoveQuestionAsync(a, t._assessmentQuestion)),
        ["AssessmentService.PublishAsync"] = new(Allowed.TeachersAndAdministrators, (t, a) => t._bed.Assessments.PublishAsync(a, t._assessment)),
        ["AssessmentService.GetScheduleAsync"] = new(Allowed.TeachersAndAdministrators, (t, a) => t._bed.Assessments.GetScheduleAsync(a, t._assessment)),
        ["AssessmentService.SetScheduleAsync"] = new(Allowed.TeachersAndAdministrators, (t, a) => t._bed.Assessments.SetScheduleAsync(a, t._assessment, [new(t._section, null, null, 60)])),
        ["AssessmentService.GetAccommodationsAsync"] = new(Allowed.TeachersAndAdministrators, (t, a) => t._bed.Assessments.GetAccommodationsAsync(a, t._assessment)),
        ["AssessmentService.SetAccommodationsAsync"] = new(Allowed.TeachersAndAdministrators, (t, a) => t._bed.Assessments.SetAccommodationsAsync(a, t._assessment, [])),

        // ---- teacher dashboard (ViewOwnClasses + ManageAssessments, both Teacher permissions; P05-F01)
        ["TeacherDashboardService.GetAsync"] = new(Allowed.TeachersAndAdministrators, (t, a) => t._bed.Dashboard.GetAsync(a)),

        // ---- USB assessment package (ManageAssessments, owner only; P06-16 s113, F-PLT-03)
        ["PackageExportService.ExportAssessmentAsync"] = new(Allowed.TeachersAndAdministrators, (t, a) => t._bed.Packages.ExportAssessmentAsync(a, t._assessment, t._section, "acceptance-pass-1")),

        // ---- lab PCs known to the host (ManageLabPcs; P6 s92, F-ADM-15)
        ["LabPcService.ListAsync"] = new(Allowed.AdministratorsOnly, (t, a) => t._bed.LabPcs.ListAsync(a)),
        ["LabPcService.SetBlockedAsync"] = new(Allowed.AdministratorsOnly, (t, a) => t._bed.LabPcs.SetBlockedAsync(a, t._labPc, true)),

        // ---- a student's own assessments on a lab PC (TakeAssessments, Students only; P6 s94)
        ["MyAssessmentsService.ListAsync"] = new(Allowed.StudentsOnly, (t, a) => t._bed.MyAssessments.ListAsync(a)),
        ["AttemptService.StartAsync"] = new(Allowed.StudentsOnly, (t, a) => t._bed.Attempts.StartAsync(a, 1)),
        ["AttemptService.SaveDraftAsync"] = new(Allowed.StudentsOnly, (t, a) => t._bed.Attempts.SaveDraftAsync(a, new AdAstra.Application.Network.SaveDraftRequest(1, 1, "x"))),
        ["AttemptService.SubmitAsync"] = new(Allowed.StudentsOnly, (t, a) => t._bed.Attempts.SubmitAsync(a, new AdAstra.Application.Network.SubmitRequest(1, 1, "x", Guid.NewGuid()))),
        ["AttemptService.ResultsAsync"] = new(Allowed.StudentsOnly, (t, a) => t._bed.Attempts.ResultsAsync(a, 1)),

        // ---- own password (ChangeOwnPassword; every role has it, nobody signed in does not)
        ["AuthenticationService.ChangePasswordAsync"] = new(Allowed.AnyoneSignedIn, (t, a) => t._bed.Auth.ChangePasswordAsync(a, StudentPassword, NewPassword)),
        ["AuthenticationService.ChooseNewPasswordAsync"] = new(Allowed.AnyoneSignedIn, (t, a) => t._bed.Auth.ChooseNewPasswordAsync(a, NewPassword)),
    };

    /// <summary>
    /// Public methods of these services that take no actor, on purpose. Each one is named with its reason; anything new
    /// here fails <see cref="The_only_service_methods_without_an_actor_are_the_known_ones"/> until someone decides.
    /// </summary>
    private static readonly Dictionary<string, string> KnownUnguarded = new()
    {
        ["AuthenticationService.NeedsFirstAdministratorAsync"] = "start-up gate: asked before anyone can sign in (D-038)",
        ["AuthenticationService.CreateFirstAdministratorAsync"] = "first run: only while the Users table is empty (D-038)",
        ["AuthenticationService.SignInAsync"] = "signing in is how a person becomes an actor",
        ["SystemSettingsService.PublicAsync"] = "school name and password length for pre-sign-in pages (s57 decision 5)",
        ["SystemSettingsService.PasswordMinimumLengthAsync"] = "the same public value, for the password rules",
        ["SystemSettingsService.AssessmentDefaultsAsync"] = "what each mode suggests in the assessment editor; nothing secret, a teacher reads it (P05-F12, s85)",
        ["SqliteBackupService.CreateScheduledBackupAsync"] = "the daily backup: no person asks for it, it only adds a file (s59 decision 5)",
        ["SqliteBackupService.ListBackups"] = "file names and sizes in the backup folder; the screen asking for it is administrator-only (s60 finding)",
    };

    private static AdAstra.Application.Assessments.TestCaseInput SampleTest() =>
        new("1 2", "3", false, AdAstra.Application.Execution.ComparisonKind.IgnoreTrailingWhitespace, 0, 0, 1m);

    private static AdAstra.Application.Assessments.AssessmentInput SampleAssessment(string title) =>
        new(title, "Answer every question.", AssessmentMode.Exam, 3, 10m, FeedbackRelease.AfterClose);

    private static AdAstra.Application.Assessments.QuestionInput SampleQuestion(string title) =>
        new(title, "Print the sum.", "", "python", QuestionDifficulty.Easy, "", false, AdAstra.Application.Execution.ScoringMode.PartialCredit, "");

    public async ValueTask InitializeAsync()
    {
        _admin = _bed.AddUser("admin1", "Admin-2026a", UserStatus.Active, Role.Teacher, Role.Administrator);
        _teacher = _bed.AddUser("teacher1", "Teacher-2026a", UserStatus.Active, Role.Teacher);
        _student = _bed.AddUser("student1", StudentPassword, UserStatus.Active, Role.Student);
        _otherStudent = _bed.AddUser("student2", StudentPassword, UserStatus.Active, Role.Student).UserId;

        _year = (await _bed.Academic.CreateSchoolYearAsync(_admin, "2026-2027", new(2026, 8, 1), new(2027, 5, 31))).Id!.Value;
        _term = (await _bed.Academic.CreateTermAsync(_admin, _year, "1st Semester", new(2026, 8, 1), new(2026, 12, 20))).Id!.Value;
        _subject = (await _bed.Academic.CreateSubjectAsync(_admin, "CS101", "Introduction to Programming")).Id!.Value;
        _section = (await _bed.Academic.CreateSectionAsync(_admin, _term, _subject, "BSCS 1-A")).Id!.Value;
        Assert.True((await _bed.Academic.AssignTeacherAsync(_admin, _section, _teacher.UserId)).Succeeded);
        Assert.True((await _bed.Academic.EnrolAsync(_admin, _section, _student.UserId)).Succeeded);

        _question = (await _bed.Questions.CreateAsync(_teacher, SampleQuestion("Sum"))).Id!.Value;
        _testCase = (await _bed.TestCases.AddAsync(_teacher, _question, SampleTest())).Id!.Value;
        _assessment = (await _bed.Assessments.CreateAsync(_teacher, SampleAssessment("Quiz 1"))).Id!.Value;
        var otherQuestion = (await _bed.Questions.CreateAsync(_teacher, SampleQuestion("Product"))).Id!.Value;
        _assessmentQuestion = (await _bed.Assessments.AddQuestionAsync(_teacher, _assessment, otherQuestion, 1m)).Id!.Value;

        using (var db = _bed.Factory.Create())   // a lab PC, as its first network sign-in would register it
        {
            var pc = new LabPc { Name = "LAB-01", RegisteredUtc = PhaseFourBed.T0.UtcDateTime };
            db.LabPcs.Add(pc);
            db.SaveChanges();
            _labPc = pc.Id;
        }

        var backup = await _bed.Backup.CreateBackupAsync(_admin);
        Assert.True(backup.Succeeded, backup.Problem?.What);
        _backupFile = backup.FilePath!;
    }

    public ValueTask DisposeAsync()
    {
        _bed.Dispose();
        return ValueTask.CompletedTask;
    }

    private Actor? Caller(string who) => who switch
    {
        "nobody" => null,
        "Student" => _student,
        "Teacher" => _teacher,
        _ => throw new ArgumentOutOfRangeException(nameof(who), who, null),
    };

    private static IEnumerable<string> RefusedCallers(Allowed allowed) => allowed switch
    {
        Allowed.AdministratorsOnly => ["nobody", "Student", "Teacher"],
        Allowed.TeachersAndAdministrators => ["nobody", "Student"],
        Allowed.StudentsOnly => ["nobody", "Teacher"],
        _ => ["nobody"],
    };

    public static TheoryData<string, string> RefusedCases()
    {
        var data = new TheoryData<string, string>();
        foreach (var (method, call) in Calls.OrderBy(c => c.Key, StringComparer.Ordinal))
            foreach (var who in RefusedCallers(call.Allowed)) data.Add(method, who);
        return data;
    }

    [Theory]
    [MemberData(nameof(RefusedCases))]
    public async Task A_caller_without_the_permission_is_refused_audited_and_changes_nothing(string method, string who)
    {
        var caller = Caller(who);
        var before = _bed.Snapshot();
        var auditBefore = _bed.Audit().Count;

        await Assert.ThrowsAsync<NotAuthorizedException>(() => Calls[method].Invoke(this, caller));

        var newRows = _bed.Audit().Skip(auditBefore).ToList();
        var row = Assert.Single(newRows);
        Assert.Equal(AuditOutcome.Refused, row.Outcome);
        Assert.Equal(caller?.UserId, row.ActorUserId);
        Assert.Equal(before, _bed.Snapshot());
    }

    public static TheoryData<string> AllMethods()
    {
        var data = new TheoryData<string>();
        foreach (var method in Calls.Keys.Order(StringComparer.Ordinal)) data.Add(method);
        return data;
    }

    /// <summary>
    /// The control: the same calls by someone who IS allowed are not refused. This shows the refusals above come from
    /// the permission and not from the arguments.
    /// </summary>
    [Theory]
    [MemberData(nameof(AllMethods))]
    public async Task A_caller_with_the_permission_is_not_refused(string method)
    {
        var call = Calls[method];
        var caller = call.Allowed switch
        {
            Allowed.AdministratorsOnly => _admin,
            Allowed.TeachersAndAdministrators => _teacher,   // the teacher is assigned to the section
            _ => _student,
        };
        if (method == "AuthenticationService.ChooseNewPasswordAsync")
        {
            using var db = _bed.Factory.Create();   // the forced-change route exists only after a reset
            db.Users.Single(u => u.Id == _student.UserId).MustChangePassword = true;
            db.SaveChanges();
        }

        await call.Invoke(this, caller);

        Assert.DoesNotContain(_bed.Audit(), a => a.Outcome == AuditOutcome.Refused);
    }

    [Fact]
    public async Task A_teacher_asking_for_the_roster_of_a_section_they_do_not_teach_is_refused_and_audited()
    {
        var other = (await _bed.Academic.CreateSectionAsync(_admin, _term, _subject, "BSCS 1-C")).Id!.Value;
        var before = _bed.Snapshot();

        await Assert.ThrowsAsync<NotAuthorizedException>(() => _bed.MyClasses.GetRosterAsync(_teacher, other));

        Assert.Equal((AuditOutcome.Refused, (long?)_teacher.UserId), (_bed.Audit()[^1].Outcome, _bed.Audit()[^1].ActorUserId));
        Assert.Equal(before, _bed.Snapshot());
    }

    // ---- completeness: the table above cannot silently fall behind the code ----------------------------------------

    private static readonly Assembly[] ServiceAssemblies = [typeof(Guard).Assembly, typeof(SqliteBackupService).Assembly];

    private static IEnumerable<MethodInfo> PublicMethods(Type type) =>
        type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly).Where(m => !m.IsSpecialName);

    private static bool TakesActor(MethodInfo m) => m.GetParameters().Any(p => p.ParameterType == typeof(Actor));

    private static List<Type> GuardedServices() =>
        ServiceAssemblies.SelectMany(a => a.GetExportedTypes())
            .Where(t => t.IsClass && t != typeof(Guard) && t.Name.EndsWith("Service", StringComparison.Ordinal) && PublicMethods(t).Any(TakesActor))
            .ToList();

    [Fact]
    public void Every_method_that_takes_an_actor_is_in_the_table()
    {
        var inCode = ServiceAssemblies.SelectMany(a => a.GetExportedTypes())
            .Where(t => t.IsClass && t != typeof(Guard) && t != typeof(Actor))   // Actor's own record members (Equals) are not operations
            .SelectMany(t => PublicMethods(t).Where(TakesActor).Select(m => $"{t.Name}.{m.Name}"))
            .ToHashSet();

        Assert.Equal(Calls.Keys.Order(StringComparer.Ordinal), inCode.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void The_only_service_methods_without_an_actor_are_the_known_ones()
    {
        var unguarded = GuardedServices()
            .SelectMany(t => PublicMethods(t).Where(m => !TakesActor(m)).Select(m => $"{t.Name}.{m.Name}"))
            .ToHashSet();

        Assert.Equal(KnownUnguarded.Keys.Order(StringComparer.Ordinal), unguarded.Order(StringComparer.Ordinal));
    }

    // ---- a session is checked against the account as it is NOW (s60) ------------------------------------------------

    private async Task AssertRefusedAndUnchangedAsync(Actor actor, bool accountExists = true)
    {
        var before = _bed.Snapshot();

        await Assert.ThrowsAsync<NotAuthorizedException>(() => _bed.Accounts.DeactivateAsync(actor, _otherStudent));

        // An id with no account cannot be stored as the actor (foreign key); the row then names nobody.
        Assert.Equal((AuditOutcome.Refused, accountExists ? actor.UserId : (long?)null), (_bed.Audit()[^1].Outcome, _bed.Audit()[^1].ActorUserId));
        Assert.Equal(before, _bed.Snapshot());
    }

    [Fact]
    public async Task An_administrator_deactivated_while_signed_in_can_no_longer_act()
    {
        var second = _bed.AddUser("admin2", "Admin-2026b", UserStatus.Active, Role.Teacher, Role.Administrator);
        Assert.True((await _bed.Accounts.DeactivateAsync(_admin, second.UserId)).Succeeded);

        await AssertRefusedAndUnchangedAsync(second);   // `second` still carries the roles it signed in with
    }

    [Fact]
    public async Task An_administrator_whose_role_was_removed_while_signed_in_can_no_longer_act()
    {
        var second = _bed.AddUser("admin2", "Admin-2026b", UserStatus.Active, Role.Teacher, Role.Administrator);
        Assert.True((await _bed.Accounts.ChangeRolesAsync(_admin, second.UserId, [Role.Teacher])).Succeeded);

        await AssertRefusedAndUnchangedAsync(second);
    }

    [Fact]
    public async Task An_actor_claiming_a_role_its_account_does_not_have_is_refused()
    {
        await AssertRefusedAndUnchangedAsync(new Actor(_student.UserId, new HashSet<Role> { Role.Teacher, Role.Administrator }));
    }

    [Fact]
    public async Task An_actor_for_an_account_that_does_not_exist_is_refused()
    {
        await AssertRefusedAndUnchangedAsync(new Actor(999_999, new HashSet<Role> { Role.Teacher, Role.Administrator }), accountExists: false);
    }

    [Fact]
    public async Task A_deactivated_student_cannot_change_their_password_through_an_open_session()
    {
        Assert.True((await _bed.Accounts.DeactivateAsync(_admin, _student.UserId)).Succeeded);
        var before = _bed.Snapshot();

        await Assert.ThrowsAsync<NotAuthorizedException>(() => _bed.Auth.ChangePasswordAsync(_student, StudentPassword, NewPassword));

        Assert.Equal(before, _bed.Snapshot());
    }
}
