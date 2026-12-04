using AdAstra.Application.Academic;
using AdAstra.Application.Accounts;
using AdAstra.Domain;
using AdAstra.Infrastructure.Security;
using Xunit;
using static AdAstra.IntegrationTests.Academic.AcademicTestBed;

namespace AdAstra.IntegrationTests.Academic;

/// <summary>
/// P04-UI-05: the state and rules of the academic-structure screen, tested without a browser against the REAL service and a
/// real SQLite file (the service's own rules have their own tests; here we test what the screen adds: dialogs, text dates,
/// plain-word refusals, the people lists). Placeholder names only.
/// </summary>
[Trait("Category", "Integration")]
public sealed class AcademicStructureViewModelTests : IDisposable
{
    private readonly AcademicTestBed _bed = new();
    private readonly CurrentSession _session = new();

    public void Dispose() => _bed.Dispose();

    private AcademicStructureViewModel NewViewModel() => new(
        _bed.Service,
        new AccountAdministrationService(_bed.Factory, new Guard(_bed.Factory, _bed.Clock), new Pbkdf2PasswordHasher(iterations: 1000), _bed.Clock),
        _session);

    private Actor SignInAsAdministrator()
    {
        var actor = _bed.Admin();
        _session.SignIn(new SignedInUser(actor.UserId, "admin", "Sample admin", actor.Roles, false));
        return actor;
    }

    private async Task<AcademicStructureViewModel> LoadedAsync()
    {
        var vm = NewViewModel();
        await vm.LoadAsync();
        return vm;
    }

    private static void FillYear(AcademicStructureViewModel vm, string name = "2026-2027", string starts = "2026-08-01", string ends = "2027-05-31")
    {
        vm.FormName = name;
        vm.FormStarts = starts;
        vm.FormEnds = ends;
    }

    // ---- reading and who may see it ---------------------------------------------------------------------------------

    [Fact]
    public async Task An_administrator_sees_the_whole_structure_and_starts_on_the_Terms_tab()
    {
        var admin = SignInAsAdministrator();
        await _bed.BuildBasicAsync(admin);

        var vm = await LoadedAsync();

        Assert.False(vm.AccessDenied);
        Assert.Equal(AcademicTab.Terms, vm.Tab);
        Assert.Equal("2026-2027", Assert.Single(vm.Structure.SchoolYears).Name);
        Assert.Equal("CS101", Assert.Single(vm.Structure.Subjects).Code);
        Assert.Equal("BSCS 1-A", Assert.Single(vm.Structure.Sections).Name);
    }

    [Fact]
    public async Task A_teacher_without_the_permission_gets_a_notice_and_no_data()
    {
        var admin = _bed.Admin();
        await _bed.BuildBasicAsync(admin);
        var teacher = _bed.Teacher();
        _session.SignIn(new SignedInUser(teacher.UserId, "teacher", "Sample teacher", teacher.Roles, false));

        var vm = await LoadedAsync();

        Assert.True(vm.AccessDenied);
        Assert.Equal(AcademicStructureViewModel.NotAllowedMessage, vm.Message);
        Assert.Empty(vm.Structure.SchoolYears);
        Assert.Empty(vm.Structure.Sections);
    }

    [Fact]
    public async Task Nobody_signed_in_is_the_same_as_not_allowed()
    {
        var vm = await LoadedAsync();
        Assert.True(vm.AccessDenied);
    }

    [Fact]
    public async Task ShowTab_switches_the_tab_and_closes_nothing_else()
    {
        SignInAsAdministrator();
        var vm = await LoadedAsync();
        vm.ShowTab(AcademicTab.Sections);
        Assert.Equal(AcademicTab.Sections, vm.Tab);
        vm.ShowTab(AcademicTab.Subjects);
        Assert.Equal(AcademicTab.Subjects, vm.Tab);
    }

    // ---- school years ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Adding_a_school_year_closes_the_dialog_refreshes_the_list_and_says_so()
    {
        SignInAsAdministrator();
        var vm = await LoadedAsync();
        vm.OpenNewYear();
        Assert.Equal(AcademicDialog.SchoolYear, vm.Dialog);
        FillYear(vm, "  2026-2027 ");

        Assert.True(await vm.SubmitFormAsync());

        Assert.Equal(AcademicDialog.None, vm.Dialog);
        Assert.Equal("2026-2027", Assert.Single(vm.Structure.SchoolYears).Name);
        Assert.Equal("School year 2026-2027 was added.", vm.Message);
        Assert.False(vm.MessageIsError);
        Assert.Equal(1, _bed.Count(db => db.SchoolYears));
    }

    [Theory]
    [InlineData("", "2027-05-31")]
    [InlineData("2026-08-01", "")]
    [InlineData("not a date", "2027-05-31")]
    [InlineData("2026-13-45", "2027-05-31")]
    public async Task A_missing_or_unreadable_date_is_asked_for_in_words_and_nothing_is_saved(string starts, string ends)
    {
        SignInAsAdministrator();
        var vm = await LoadedAsync();
        vm.OpenNewYear();
        FillYear(vm, starts: starts, ends: ends);

        Assert.False(await vm.SubmitFormAsync());

        Assert.Equal(AcademicDialog.SchoolYear, vm.Dialog);
        Assert.Contains("date", vm.FormError, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, _bed.Count(db => db.SchoolYears));
    }

    [Fact]
    public async Task A_refusal_by_the_service_stays_inside_the_dialog_in_plain_words()
    {
        SignInAsAdministrator();
        var vm = await LoadedAsync();
        vm.OpenNewYear();
        FillYear(vm, starts: "2027-05-31", ends: "2026-08-01");

        Assert.False(await vm.SubmitFormAsync());

        Assert.Equal(AcademicDialog.SchoolYear, vm.Dialog);
        Assert.Equal(AcademicStructureViewModel.Describe(AcademicError.InvalidDates), vm.FormError);
        Assert.Equal("The end date must be after the start date.", vm.FormError);
        Assert.Null(vm.Message);
    }

    [Fact]
    public async Task The_same_school_year_name_twice_is_refused_whatever_the_letter_case()
    {
        var admin = SignInAsAdministrator();
        await _bed.Service.CreateSchoolYearAsync(admin, "SY One", D(2026, 8, 1), D(2027, 5, 31));
        var vm = await LoadedAsync();
        vm.OpenNewYear();
        FillYear(vm, "sy one");

        Assert.False(await vm.SubmitFormAsync());
        Assert.Equal(AcademicStructureViewModel.Describe(AcademicError.DuplicateName), vm.FormError);
        Assert.Equal(1, _bed.Count(db => db.SchoolYears));
    }

    [Fact]
    public async Task Editing_a_school_year_starts_from_its_values_and_saves_the_change()
    {
        var admin = SignInAsAdministrator();
        var ids = await _bed.BuildBasicAsync(admin);
        var vm = await LoadedAsync();

        vm.OpenEditYear(ids.Year);
        Assert.Equal(AcademicDialog.SchoolYear, vm.Dialog);
        Assert.Equal(ids.Year, vm.EditingId);
        Assert.Equal(("2026-2027", "2026-08-01", "2027-05-31"), (vm.FormName, vm.FormStarts, vm.FormEnds));

        vm.FormName = "SY 2026-2027";
        Assert.True(await vm.SubmitFormAsync());
        Assert.Equal("SY 2026-2027", vm.Structure.SchoolYears[0].Name);
        Assert.Equal("School year SY 2026-2027 was saved.", vm.Message);
    }

    // ---- terms -------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Adding_a_term_needs_a_school_year_chosen()
    {
        var admin = SignInAsAdministrator();
        await _bed.Service.CreateSchoolYearAsync(admin, "2026-2027", D(2026, 8, 1), D(2027, 5, 31));
        var vm = await LoadedAsync();
        vm.OpenNewTerm();
        vm.FormName = "1st Semester";
        vm.FormStarts = "2026-08-01";
        vm.FormEnds = "2026-12-20";

        Assert.False(await vm.SubmitFormAsync());
        Assert.Equal("Choose a school year.", vm.FormError);

        vm.FormYearId = vm.Structure.SchoolYears[0].Id.ToString();
        Assert.True(await vm.SubmitFormAsync());
        Assert.Equal("1st Semester", Assert.Single(vm.Structure.SchoolYears[0].Terms).Name);
        Assert.Equal("Term 1st Semester was added.", vm.Message);
    }

    [Fact]
    public async Task OpenNewTerm_with_a_year_preselects_it()
    {
        var admin = SignInAsAdministrator();
        var ids = await _bed.BuildBasicAsync(admin);
        var vm = await LoadedAsync();
        vm.OpenNewTerm(ids.Year);
        Assert.Equal(ids.Year.ToString(), vm.FormYearId);
    }

    [Fact]
    public async Task A_term_outside_its_school_year_says_so()
    {
        var admin = SignInAsAdministrator();
        var ids = await _bed.BuildBasicAsync(admin);
        var vm = await LoadedAsync();
        vm.OpenNewTerm(ids.Year);
        vm.FormName = "Too late";
        vm.FormStarts = "2027-06-01";
        vm.FormEnds = "2027-07-01";

        Assert.False(await vm.SubmitFormAsync());
        Assert.Equal("The term's dates must fall inside its school year.", vm.FormError);
    }

    [Fact]
    public async Task Archiving_a_term_marks_it_read_only_and_making_it_active_again_undoes_it()
    {
        var admin = SignInAsAdministrator();
        var ids = await _bed.BuildBasicAsync(admin);
        var vm = await LoadedAsync();

        Assert.True(await vm.ToggleTermStatusAsync(ids.Term));
        Assert.Equal(TermStatus.Archived, vm.Structure.SchoolYears[0].Terms[0].Status);
        Assert.Equal("Term 1st Semester was archived. Its sections are read-only.", vm.Message);

        // read-only: a new section in an archived term is refused with the reason
        vm.ShowTab(AcademicTab.Sections);
        vm.OpenNewSection();
        vm.FormTermId = ids.Term.ToString();
        vm.FormSubjectId = ids.Subject.ToString();
        vm.FormName = "BSCS 1-B";
        Assert.False(await vm.SubmitFormAsync());
        Assert.Equal(AcademicStructureViewModel.Describe(AcademicError.TermArchived), vm.FormError);
        vm.CloseDialog();

        Assert.True(await vm.ToggleTermStatusAsync(ids.Term));
        Assert.Equal(TermStatus.Active, vm.Structure.SchoolYears[0].Terms[0].Status);
        Assert.Equal("Term 1st Semester is active again.", vm.Message);
    }

    // ---- subjects ----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Adding_a_subject_trims_and_lists_it_and_a_repeated_code_is_refused()
    {
        SignInAsAdministrator();
        var vm = await LoadedAsync();
        vm.OpenNewSubject();
        vm.FormCode = " CS101 ";
        vm.FormName = "Introduction to Programming";
        Assert.True(await vm.SubmitFormAsync());
        Assert.Equal("CS101", Assert.Single(vm.Structure.Subjects).Code);
        Assert.Equal("Subject CS101 was added.", vm.Message);

        vm.OpenNewSubject();
        vm.FormCode = "cs101";
        vm.FormName = "Another";
        Assert.False(await vm.SubmitFormAsync());
        Assert.Equal(AcademicStructureViewModel.Describe(AcademicError.DuplicateName), vm.FormError);
    }

    [Fact]
    public async Task A_subject_without_a_code_or_name_is_refused_in_words()
    {
        SignInAsAdministrator();
        var vm = await LoadedAsync();
        vm.OpenNewSubject();
        vm.FormCode = "";
        vm.FormName = "Programming";
        Assert.False(await vm.SubmitFormAsync());
        Assert.Equal(AcademicStructureViewModel.Describe(AcademicError.NameRequired), vm.FormError);
    }

    [Fact]
    public async Task Editing_a_subject_starts_from_its_values()
    {
        var admin = SignInAsAdministrator();
        var ids = await _bed.BuildBasicAsync(admin);
        var vm = await LoadedAsync();
        vm.OpenEditSubject(ids.Subject);
        Assert.Equal(("CS101", "Introduction to Programming"), (vm.FormCode, vm.FormName));
        vm.FormName = "Programming 1";
        Assert.True(await vm.SubmitFormAsync());
        Assert.Equal("Programming 1", vm.Structure.Subjects[0].Name);
    }

    // ---- sections ----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Adding_a_section_asks_for_the_term_and_the_subject_first()
    {
        var admin = SignInAsAdministrator();
        var ids = await _bed.BuildBasicAsync(admin);
        var vm = await LoadedAsync();
        vm.ShowTab(AcademicTab.Sections);
        vm.OpenNewSection();
        vm.FormName = "BSCS 1-B";

        Assert.False(await vm.SubmitFormAsync());
        Assert.Equal("Choose a term.", vm.FormError);
        vm.FormTermId = ids.Term.ToString();
        Assert.False(await vm.SubmitFormAsync());
        Assert.Equal("Choose a subject.", vm.FormError);
        vm.FormSubjectId = ids.Subject.ToString();

        Assert.True(await vm.SubmitFormAsync());
        Assert.Equal(2, vm.Structure.Sections.Count);
        Assert.Equal("Section BSCS 1-B was added.", vm.Message);
    }

    [Fact]
    public async Task Renaming_a_section_keeps_its_term_and_subject()
    {
        var admin = SignInAsAdministrator();
        var ids = await _bed.BuildBasicAsync(admin);
        var vm = await LoadedAsync();
        vm.OpenRenameSection(ids.Section);
        Assert.Equal("BSCS 1-A", vm.FormName);
        vm.FormName = "BSCS 1-Alpha";
        Assert.True(await vm.SubmitFormAsync());
        var section = Assert.Single(vm.Structure.Sections);
        Assert.Equal(("BSCS 1-Alpha", "CS101"), (section.Name, section.SubjectCode));
    }

    // ---- deleting ----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Deleting_an_unused_subject_asks_first_then_removes_it()
    {
        var admin = SignInAsAdministrator();
        var extra = (await _bed.Service.CreateSubjectAsync(admin, "CS999", "Unused")).Id!.Value;
        var vm = await LoadedAsync();

        vm.OpenDelete(AcademicItem.Subject, extra);
        Assert.Equal(AcademicDialog.ConfirmDelete, vm.Dialog);
        Assert.Equal("CS999 Unused", vm.DeleteName);
        Assert.Equal(1, _bed.Count(db => db.Subjects));   // asking changes nothing

        Assert.True(await vm.ConfirmDeleteAsync());
        Assert.Equal(AcademicDialog.None, vm.Dialog);
        Assert.Equal(0, _bed.Count(db => db.Subjects));
        Assert.Equal("Subject CS999 Unused was deleted.", vm.Message);
    }

    [Theory]
    [InlineData(AcademicItem.SchoolYear, "This school year still has terms. Delete its terms first.")]
    [InlineData(AcademicItem.Term, "This term still has sections. Delete its sections first, or archive the term instead.")]
    [InlineData(AcademicItem.Subject, "This subject is used by sections. Delete those sections first.")]
    public async Task A_used_item_is_not_deleted_and_the_dialog_says_why_in_its_own_words(AcademicItem item, string expected)
    {
        var admin = SignInAsAdministrator();
        var ids = await _bed.BuildBasicAsync(admin);
        var vm = await LoadedAsync();
        var id = item switch { AcademicItem.SchoolYear => ids.Year, AcademicItem.Term => ids.Term, _ => ids.Subject };

        vm.OpenDelete(item, id);
        Assert.False(await vm.ConfirmDeleteAsync());

        Assert.Equal(AcademicDialog.ConfirmDelete, vm.Dialog);
        Assert.Equal(expected, vm.FormError);
        Assert.Equal(1, _bed.Count(db => db.SchoolYears));
        Assert.Equal(1, _bed.Count(db => db.Subjects));
    }

    [Fact]
    public async Task Deleting_a_section_says_how_many_people_go_with_it_and_then_does_it()
    {
        var admin = SignInAsAdministrator();
        var ids = await _bed.BuildBasicAsync(admin);
        var teacher = _bed.AddUser("t1", UserStatus.Active, Role.Teacher);
        var s1 = _bed.AddUser("s1", UserStatus.Active, Role.Student);
        var s2 = _bed.AddUser("s2", UserStatus.Active, Role.Student);
        await _bed.Service.AssignTeacherAsync(admin, ids.Section, teacher);
        await _bed.Service.EnrolAsync(admin, ids.Section, s1);
        await _bed.Service.EnrolAsync(admin, ids.Section, s2);
        var vm = await LoadedAsync();

        vm.OpenDelete(AcademicItem.Section, ids.Section);
        Assert.Contains("1 teacher", vm.DeleteDetail);
        Assert.Contains("2 students", vm.DeleteDetail);

        Assert.True(await vm.ConfirmDeleteAsync());
        Assert.Empty(vm.Structure.Sections);
        Assert.Equal(0, _bed.Count(db => db.Enrolments));
    }

    [Fact]
    public async Task Deleting_something_that_is_already_gone_closes_the_dialog_and_refreshes()
    {
        var admin = SignInAsAdministrator();
        var extra = (await _bed.Service.CreateSubjectAsync(admin, "CS999", "Unused")).Id!.Value;
        var vm = await LoadedAsync();
        vm.OpenDelete(AcademicItem.Subject, extra);
        await _bed.Service.DeleteSubjectAsync(admin, extra);   // someone else deleted it

        Assert.False(await vm.ConfirmDeleteAsync());
        Assert.Equal(AcademicDialog.None, vm.Dialog);
        Assert.Empty(vm.Structure.Subjects);
        Assert.Equal(AcademicStructureViewModel.Describe(AcademicError.NotFound), vm.Message);
        Assert.True(vm.MessageIsError);
    }

    // ---- teachers and students of a section ---------------------------------------------------------------------------

    [Fact]
    public async Task The_people_dialog_offers_only_active_teachers_and_students_not_already_in_the_section()
    {
        var admin = SignInAsAdministrator();
        var ids = await _bed.BuildBasicAsync(admin);
        var teacher = _bed.AddUser("t1", UserStatus.Active, Role.Teacher);
        var teacherOff = _bed.AddUser("t2", UserStatus.Deactivated, Role.Teacher);
        var student = _bed.AddUser("s1", UserStatus.Active, Role.Student);
        var studentIn = _bed.AddUser("s2", UserStatus.Active, Role.Student);
        var studentOff = _bed.AddUser("s3", UserStatus.Deactivated, Role.Student);
        await _bed.Service.EnrolAsync(admin, ids.Section, studentIn);
        var vm = await LoadedAsync();

        await vm.OpenPeopleAsync(ids.Section);

        Assert.Equal(AcademicDialog.People, vm.Dialog);
        Assert.Equal("BSCS 1-A", vm.PeopleSection!.Name);
        Assert.Contains(vm.TeacherChoices, a => a.Id == teacher);
        Assert.DoesNotContain(vm.TeacherChoices, a => a.Id == teacherOff);
        Assert.DoesNotContain(vm.TeacherChoices, a => a.Id == student);
        Assert.Equal([student], vm.StudentChoices.Select(a => a.Id));
        Assert.DoesNotContain(vm.StudentChoices, a => a.Id == studentOff);
        Assert.Equal([studentIn], vm.Roster.Select(p => p.UserId));
    }

    [Fact]
    public async Task Assigning_and_removing_a_teacher_changes_the_section_and_the_choices()
    {
        var admin = SignInAsAdministrator();
        var ids = await _bed.BuildBasicAsync(admin);
        var teacher = _bed.AddUser("t1", UserStatus.Active, Role.Teacher);
        var vm = await LoadedAsync();
        await vm.OpenPeopleAsync(ids.Section);

        Assert.False(await vm.AssignTeacherAsync());   // nobody picked yet
        Assert.Equal("Choose a teacher.", vm.FormError);

        vm.PickedTeacher = teacher.ToString();
        Assert.True(await vm.AssignTeacherAsync());
        Assert.Equal(teacher, Assert.Single(vm.PeopleSection!.Teachers).UserId);
        Assert.DoesNotContain(vm.TeacherChoices, a => a.Id == teacher);
        Assert.Equal("", vm.PickedTeacher);
        Assert.Equal(AcademicDialog.People, vm.Dialog);   // stays open for the next person

        Assert.True(await vm.RemoveTeacherAsync(teacher));
        Assert.Empty(vm.PeopleSection!.Teachers);
        Assert.Contains(vm.TeacherChoices, a => a.Id == teacher);
        Assert.Single(_bed.Audits("TeacherRemoved"));
    }

    [Fact]
    public async Task Enrolling_and_unenrolling_a_student_changes_the_roster_and_the_count()
    {
        var admin = SignInAsAdministrator();
        var ids = await _bed.BuildBasicAsync(admin);
        var student = _bed.AddUser("s1", UserStatus.Active, Role.Student);
        var vm = await LoadedAsync();
        await vm.OpenPeopleAsync(ids.Section);

        Assert.False(await vm.EnrolAsync());
        Assert.Equal("Choose a student.", vm.FormError);

        vm.PickedStudent = student.ToString();
        Assert.True(await vm.EnrolAsync());
        Assert.Equal([student], vm.Roster.Select(p => p.UserId));
        Assert.Equal(1, vm.PeopleSection!.StudentCount);
        Assert.Null(vm.FormError);

        Assert.True(await vm.UnenrolAsync(student));
        Assert.Empty(vm.Roster);
        Assert.Equal(0, vm.PeopleSection!.StudentCount);
    }

    [Fact]
    public async Task An_archived_term_keeps_its_people_lists_read_only_and_says_why_on_a_change()
    {
        var admin = SignInAsAdministrator();
        var ids = await _bed.BuildBasicAsync(admin);
        var student = _bed.AddUser("s1", UserStatus.Active, Role.Student);
        await _bed.Service.EnrolAsync(admin, ids.Section, student);
        await _bed.Service.SetTermStatusAsync(admin, ids.Term, TermStatus.Archived);
        var vm = await LoadedAsync();
        await vm.OpenPeopleAsync(ids.Section);

        Assert.True(vm.PeopleReadOnly);
        Assert.Equal([student], vm.Roster.Select(p => p.UserId));   // still readable

        Assert.False(await vm.UnenrolAsync(student));
        Assert.Equal(AcademicStructureViewModel.Describe(AcademicError.TermArchived), vm.FormError);
        Assert.Equal(1, _bed.Count(db => db.Enrolments));
    }

    [Fact]
    public async Task A_deactivated_teacher_who_is_already_assigned_stays_listed_and_can_be_removed()
    {
        var admin = SignInAsAdministrator();
        var ids = await _bed.BuildBasicAsync(admin);
        var teacher = _bed.AddUser("t1", UserStatus.Active, Role.Teacher);
        await _bed.Service.AssignTeacherAsync(admin, ids.Section, teacher);
        using (var db = _bed.Factory.Create())
        {
            db.Users.Single(u => u.Id == teacher).Status = UserStatus.Deactivated;
            db.SaveChanges();
        }
        var vm = await LoadedAsync();
        await vm.OpenPeopleAsync(ids.Section);

        var person = Assert.Single(vm.PeopleSection!.Teachers);
        Assert.Equal(UserStatus.Deactivated, person.Status);
        Assert.True(await vm.RemoveTeacherAsync(teacher));
    }

    // ---- dialogs, sign-out, wording ------------------------------------------------------------------------------------

    [Fact]
    public async Task Closing_a_dialog_forgets_the_form_and_its_error()
    {
        SignInAsAdministrator();
        var vm = await LoadedAsync();
        vm.OpenNewSubject();
        vm.FormCode = "X";
        vm.FormName = "";
        await vm.SubmitFormAsync();
        Assert.NotNull(vm.FormError);

        vm.CloseDialog();

        Assert.Equal(AcademicDialog.None, vm.Dialog);
        Assert.Null(vm.FormError);
        Assert.Equal("", vm.FormCode);
        Assert.Null(vm.EditingId);
        vm.OpenNewSubject();
        Assert.Equal("", vm.FormCode);   // a reopened dialog starts empty
    }

    [Fact]
    public async Task If_the_person_is_signed_out_meanwhile_a_change_is_refused_by_the_service_not_just_the_screen()
    {
        SignInAsAdministrator();
        var vm = await LoadedAsync();
        vm.OpenNewSubject();
        vm.FormCode = "CS101";
        vm.FormName = "Programming";
        _session.SignOut();

        Assert.False(await vm.SubmitFormAsync());

        Assert.Equal(AcademicStructureViewModel.NotAllowedMessage, vm.FormError);
        Assert.Equal(0, _bed.Count(db => db.Subjects));
    }

    [Fact]
    public void Every_refusal_has_its_own_plain_sentence()
    {
        var all = Enum.GetValues<AcademicError>();
        var sentences = all.Select(e => AcademicStructureViewModel.Describe(e)).ToList();
        Assert.All(sentences, s => Assert.False(string.IsNullOrWhiteSpace(s)));
        Assert.Equal(all.Length, sentences.Distinct().Count());
        Assert.DoesNotContain(sentences, s => s.Contains("Exception", StringComparison.OrdinalIgnoreCase));
    }
}
