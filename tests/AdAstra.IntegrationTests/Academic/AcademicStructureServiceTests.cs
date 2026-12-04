using AdAstra.Application.Academic;
using AdAstra.Domain;
using Xunit;
using static AdAstra.IntegrationTests.Academic.AcademicTestBed;

namespace AdAstra.IntegrationTests.Academic;

/// <summary>
/// The rules of <see cref="AcademicStructureService"/> that span rows, so the database can't hold them alone
/// (DATABASE.md §2.1 "keys and delete rules", s52). Real SQLite; one test per rule; placeholder names only.
/// </summary>
[Trait("Category", "Integration")]
public sealed class AcademicStructureServiceTests : IDisposable
{
    private readonly AcademicTestBed _bed = new();
    private AcademicStructureService Svc => _bed.Service;

    public void Dispose() => _bed.Dispose();

    private static void Refused(AcademicError expected, AcademicResult result) => Assert.Equal(expected, result.Error);

    // ---- names and dates ---------------------------------------------------------------------------------------

    [Fact]
    public async Task Names_and_codes_are_trimmed_and_empty_ones_are_refused()
    {
        var admin = _bed.Admin();
        Refused(AcademicError.NameRequired, await Svc.CreateSchoolYearAsync(admin, "   ", D(2026, 8, 1), D(2027, 5, 31)));
        Refused(AcademicError.NameRequired, await Svc.CreateSubjectAsync(admin, "", "Programming"));
        Refused(AcademicError.NameRequired, await Svc.CreateSubjectAsync(admin, "CS101", " "));

        var year = await Svc.CreateSchoolYearAsync(admin, "  2026-2027 ", D(2026, 8, 1), D(2027, 5, 31));
        var view = await Svc.GetAsync(admin);
        Assert.Equal("2026-2027", Assert.Single(view.SchoolYears).Name);

        Refused(AcademicError.NameRequired, await Svc.CreateTermAsync(admin, year.Id!.Value, "", D(2026, 8, 1), D(2026, 12, 20)));
        Assert.Equal(0, _bed.Count(db => db.Terms));
    }

    [Fact]
    public async Task Dates_that_end_before_they_start_are_refused()
    {
        var admin = _bed.Admin();
        Refused(AcademicError.InvalidDates, await Svc.CreateSchoolYearAsync(admin, "2026-2027", D(2027, 5, 31), D(2026, 8, 1)));
        var year = await Svc.CreateSchoolYearAsync(admin, "2026-2027", D(2026, 8, 1), D(2027, 5, 31));
        Refused(AcademicError.InvalidDates, await Svc.CreateTermAsync(admin, year.Id!.Value, "1st Semester", D(2026, 9, 1), D(2026, 9, 1)));
    }

    [Fact]
    public async Task A_term_must_lie_inside_its_school_year()
    {
        var admin = _bed.Admin();
        var year = (await Svc.CreateSchoolYearAsync(admin, "2026-2027", D(2026, 8, 1), D(2027, 5, 31))).Id!.Value;

        Refused(AcademicError.TermOutsideSchoolYear, await Svc.CreateTermAsync(admin, year, "Early", D(2026, 7, 31), D(2026, 12, 20)));
        Refused(AcademicError.TermOutsideSchoolYear, await Svc.CreateTermAsync(admin, year, "Late", D(2027, 1, 5), D(2027, 6, 1)));
        Assert.True((await Svc.CreateTermAsync(admin, year, "Whole year", D(2026, 8, 1), D(2027, 5, 31))).Succeeded);   // edges count as inside
    }

    [Fact]
    public async Task A_school_year_cannot_be_shortened_so_that_one_of_its_terms_falls_outside()
    {
        var admin = _bed.Admin();
        var ids = await _bed.BuildBasicAsync(admin);   // term 2026-08-01 .. 2026-12-20

        Refused(AcademicError.TermOutsideSchoolYear, await Svc.UpdateSchoolYearAsync(admin, ids.Year, "2026-2027", D(2026, 9, 1), D(2027, 5, 31)));
        Assert.True((await Svc.UpdateSchoolYearAsync(admin, ids.Year, "SY 2026-2027", D(2026, 7, 1), D(2027, 5, 31))).Succeeded);

        var view = await Svc.GetAsync(admin);
        Assert.Equal(("SY 2026-2027", D(2026, 7, 1)), (view.SchoolYears[0].Name, view.SchoolYears[0].StartsOn));
    }

    [Fact]
    public async Task A_term_edit_follows_the_same_date_rules()
    {
        var admin = _bed.Admin();
        var ids = await _bed.BuildBasicAsync(admin);
        Refused(AcademicError.TermOutsideSchoolYear, await Svc.UpdateTermAsync(admin, ids.Term, "1st Semester", D(2026, 8, 1), D(2027, 6, 30)));
        Refused(AcademicError.InvalidDates, await Svc.UpdateTermAsync(admin, ids.Term, "1st Semester", D(2026, 12, 1), D(2026, 11, 1)));
        Assert.True((await Svc.UpdateTermAsync(admin, ids.Term, "First Semester", D(2026, 8, 10), D(2026, 12, 18))).Succeeded);
    }

    // ---- duplicates ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Duplicates_are_refused_with_a_clear_error_whatever_the_letter_case()
    {
        var admin = _bed.Admin();
        var ids = await _bed.BuildBasicAsync(admin);

        Refused(AcademicError.DuplicateName, await Svc.CreateSchoolYearAsync(admin, "2026-2027", D(2027, 8, 1), D(2028, 5, 31)));
        Refused(AcademicError.DuplicateName, await Svc.CreateTermAsync(admin, ids.Year, "1ST SEMESTER", D(2027, 1, 5), D(2027, 5, 20)));
        Refused(AcademicError.DuplicateName, await Svc.CreateSubjectAsync(admin, "cs101", "Another"));
        Refused(AcademicError.DuplicateName, await Svc.CreateSectionAsync(admin, ids.Term, ids.Subject, "bscs 1-a"));

        var other = (await Svc.CreateSubjectAsync(admin, "CS102", "Data Structures")).Id!.Value;
        Refused(AcademicError.DuplicateName, await Svc.UpdateSubjectAsync(admin, other, "CS101", "Data Structures"));
        Assert.True((await Svc.UpdateSubjectAsync(admin, ids.Subject, "cs101", "Intro to Programming")).Succeeded);   // its own code, new case: fine
    }

    // ---- deletes ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_school_year_term_or_subject_that_is_still_used_is_not_deleted()
    {
        var admin = _bed.Admin();
        var ids = await _bed.BuildBasicAsync(admin);

        Refused(AcademicError.NotEmpty, await Svc.DeleteSchoolYearAsync(admin, ids.Year));
        Refused(AcademicError.NotEmpty, await Svc.DeleteTermAsync(admin, ids.Term));
        Refused(AcademicError.NotEmpty, await Svc.DeleteSubjectAsync(admin, ids.Subject));
        Assert.Equal(1, _bed.Count(db => db.Terms));
    }

    [Fact]
    public async Task Empty_items_are_deleted_and_each_delete_is_audited()
    {
        var admin = _bed.Admin();
        var ids = await _bed.BuildBasicAsync(admin);

        Assert.True((await Svc.DeleteSectionAsync(admin, ids.Section)).Succeeded);
        Assert.True((await Svc.DeleteSubjectAsync(admin, ids.Subject)).Succeeded);
        Assert.True((await Svc.DeleteTermAsync(admin, ids.Term)).Succeeded);
        Assert.True((await Svc.DeleteSchoolYearAsync(admin, ids.Year)).Succeeded);

        Assert.Equal(0, _bed.Count(db => db.SchoolYears));
        Assert.Equal(["SchoolYear", "Section", "Subject", "Term"], AuditTargets("Deleted"));
    }

    private string[] AuditTargets(string actionSuffix)
    {
        using var db = _bed.Factory.Create();
        return db.AuditEvents.Where(a => a.Action.EndsWith(actionSuffix)).Select(a => a.TargetType!).ToList().Order().ToArray();
    }

    [Fact]
    public async Task Deleting_a_section_takes_its_enrolments_and_teachers_with_it_and_says_how_many()
    {
        var admin = _bed.Admin();
        var ids = await _bed.BuildBasicAsync(admin);
        await Svc.AssignTeacherAsync(admin, ids.Section, _bed.AddUser("t.reyes", UserStatus.Active, Role.Teacher));
        await Svc.EnrolAsync(admin, ids.Section, _bed.AddUser("2026-0001", UserStatus.Active, Role.Student));
        await Svc.EnrolAsync(admin, ids.Section, _bed.AddUser("2026-0002", UserStatus.Active, Role.Student));

        Assert.True((await Svc.DeleteSectionAsync(admin, ids.Section)).Succeeded);

        Assert.Equal(0, _bed.Count(db => db.Enrolments));
        Assert.Equal(0, _bed.Count(db => db.SectionTeachers));
        var audit = Assert.Single(_bed.Audits("SectionDeleted"));
        Assert.Equal("BSCS 1-A; 2 students, 1 teachers removed", audit.Details);
    }

    [Fact]
    public async Task Unknown_ids_are_refused_as_not_found()
    {
        var admin = _bed.Admin();
        var student = _bed.AddUser("2026-0001", UserStatus.Active, Role.Student);
        Refused(AcademicError.NotFound, await Svc.CreateTermAsync(admin, 404, "1st Semester", D(2026, 8, 1), D(2026, 12, 20)));
        Refused(AcademicError.NotFound, await Svc.CreateSectionAsync(admin, 404, 404, "BSCS 1-A"));
        Refused(AcademicError.NotFound, await Svc.DeleteSectionAsync(admin, 404));
        Refused(AcademicError.NotFound, await Svc.EnrolAsync(admin, 404, student));
        Refused(AcademicError.NotFound, await Svc.UnenrolAsync(admin, 404, student));
        Refused(AcademicError.NotFound, await Svc.SetTermStatusAsync(admin, 404, TermStatus.Archived));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Svc.GetRosterAsync(admin, 404));
    }

    // ---- archived terms --------------------------------------------------------------------------------------------

    [Fact]
    public async Task An_archived_term_is_read_only_until_it_is_made_active_again()
    {
        var admin = _bed.Admin();
        var ids = await _bed.BuildBasicAsync(admin);
        var teacher = _bed.AddUser("t.reyes", UserStatus.Active, Role.Teacher);
        var student = _bed.AddUser("2026-0001", UserStatus.Active, Role.Student);
        await Svc.EnrolAsync(admin, ids.Section, student);

        Assert.True((await Svc.SetTermStatusAsync(admin, ids.Term, TermStatus.Archived)).Succeeded);

        Refused(AcademicError.TermArchived, await Svc.CreateSectionAsync(admin, ids.Term, ids.Subject, "BSCS 1-B"));
        Refused(AcademicError.TermArchived, await Svc.RenameSectionAsync(admin, ids.Section, "BSCS 1-Z"));
        Refused(AcademicError.TermArchived, await Svc.DeleteSectionAsync(admin, ids.Section));
        Refused(AcademicError.TermArchived, await Svc.AssignTeacherAsync(admin, ids.Section, teacher));
        Refused(AcademicError.TermArchived, await Svc.EnrolAsync(admin, ids.Section, _bed.AddUser("2026-0002", UserStatus.Active, Role.Student)));
        Refused(AcademicError.TermArchived, await Svc.UnenrolAsync(admin, ids.Section, student));
        Assert.Equal(1, _bed.Count(db => db.Enrolments));
        Assert.Equal(TermStatus.Archived, (await Svc.GetAsync(admin)).Sections.Single().TermStatus);

        Assert.True((await Svc.SetTermStatusAsync(admin, ids.Term, TermStatus.Active)).Succeeded);
        Assert.True((await Svc.AssignTeacherAsync(admin, ids.Section, teacher)).Succeeded);
        Assert.Equal(["TermArchived", "TermReactivated"], _bed.Audits("TermArchived").Concat(_bed.Audits("TermReactivated")).Select(a => a.Action));
    }

    // ---- who may be assigned or enrolled ---------------------------------------------------------------------------

    [Fact]
    public async Task Only_an_active_teacher_is_assigned_to_a_section()
    {
        var admin = _bed.Admin();
        var ids = await _bed.BuildBasicAsync(admin);

        Refused(AcademicError.NotAnActiveTeacher, await Svc.AssignTeacherAsync(admin, ids.Section, _bed.AddUser("2026-0001", UserStatus.Active, Role.Student)));
        Refused(AcademicError.NotAnActiveTeacher, await Svc.AssignTeacherAsync(admin, ids.Section, _bed.AddUser("t.gone", UserStatus.Deactivated, Role.Teacher)));
        Refused(AcademicError.NotAnActiveTeacher, await Svc.AssignTeacherAsync(admin, ids.Section, 404));
        Assert.True((await Svc.AssignTeacherAsync(admin, ids.Section, admin.UserId)).Succeeded);   // Teacher + Administrator
        Assert.Equal(1, _bed.Count(db => db.SectionTeachers));
    }

    [Fact]
    public async Task Only_an_active_student_is_enrolled()
    {
        var admin = _bed.Admin();
        var ids = await _bed.BuildBasicAsync(admin);

        Refused(AcademicError.NotAnActiveStudent, await Svc.EnrolAsync(admin, ids.Section, _bed.AddUser("t.reyes", UserStatus.Active, Role.Teacher)));
        Refused(AcademicError.NotAnActiveStudent, await Svc.EnrolAsync(admin, ids.Section, _bed.AddUser("2026-0009", UserStatus.Deactivated, Role.Student)));
        Refused(AcademicError.NotAnActiveStudent, await Svc.EnrolAsync(admin, ids.Section, admin.UserId));
        Assert.Equal(0, _bed.Count(db => db.Enrolments));
    }

    [Fact]
    public async Task Enrolling_or_assigning_someone_twice_changes_nothing_and_is_not_an_error()
    {
        var admin = _bed.Admin();
        var ids = await _bed.BuildBasicAsync(admin);
        var student = _bed.AddUser("2026-0001", UserStatus.Active, Role.Student);
        var teacher = _bed.AddUser("t.reyes", UserStatus.Active, Role.Teacher);

        Assert.True((await Svc.EnrolAsync(admin, ids.Section, student)).Succeeded);
        _bed.Clock.Advance(TimeSpan.FromHours(1));
        Assert.True((await Svc.EnrolAsync(admin, ids.Section, student)).Succeeded);
        Assert.True((await Svc.AssignTeacherAsync(admin, ids.Section, teacher)).Succeeded);
        Assert.True((await Svc.AssignTeacherAsync(admin, ids.Section, teacher)).Succeeded);

        using var db = _bed.Factory.Create();
        Assert.Equal(T0.UtcDateTime, db.Enrolments.Single().EnrolledUtc);   // the first enrolment's time is kept
        Assert.Equal(1, db.SectionTeachers.Count());
        Assert.Single(_bed.Audits("StudentEnrolled"));
        Assert.Single(_bed.Audits("TeacherAssigned"));
    }

    [Fact]
    public async Task Removing_a_teacher_or_unenrolling_a_student_deletes_only_that_row()
    {
        var admin = _bed.Admin();
        var ids = await _bed.BuildBasicAsync(admin);
        var a = _bed.AddUser("2026-0001", UserStatus.Active, Role.Student);
        var b = _bed.AddUser("2026-0002", UserStatus.Active, Role.Student);
        var teacher = _bed.AddUser("t.reyes", UserStatus.Active, Role.Teacher);
        await Svc.EnrolAsync(admin, ids.Section, a);
        await Svc.EnrolAsync(admin, ids.Section, b);
        await Svc.AssignTeacherAsync(admin, ids.Section, teacher);

        Assert.True((await Svc.UnenrolAsync(admin, ids.Section, a)).Succeeded);
        Assert.True((await Svc.RemoveTeacherAsync(admin, ids.Section, teacher)).Succeeded);
        Refused(AcademicError.NotFound, await Svc.UnenrolAsync(admin, ids.Section, a));   // already gone

        var roster = await Svc.GetRosterAsync(admin, ids.Section);
        Assert.Equal("2026-0002", Assert.Single(roster).Username);
        Assert.Equal(0, _bed.Count(db => db.SectionTeachers));
        Assert.Equal(3, _bed.Count(db => db.Users.Where(u => u.Id == a || u.Id == b || u.Id == teacher)));
    }

    [Fact]
    public async Task A_deactivated_student_keeps_the_enrolment_and_the_roster_shows_the_status()
    {
        var admin = _bed.Admin();
        var ids = await _bed.BuildBasicAsync(admin);
        var student = _bed.AddUser("2026-0001", UserStatus.Active, Role.Student);
        await Svc.EnrolAsync(admin, ids.Section, student);

        using (var db = _bed.Factory.Create())
        {
            db.Users.Single(u => u.Id == student).Status = UserStatus.Deactivated;
            db.SaveChanges();
        }

        var person = Assert.Single(await Svc.GetRosterAsync(admin, ids.Section));
        Assert.Equal(UserStatus.Deactivated, person.Status);
    }

    // ---- reading ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_structure_lists_newest_school_year_first_terms_by_date_and_subjects_by_code()
    {
        var admin = _bed.Admin();
        var older = (await Svc.CreateSchoolYearAsync(admin, "2025-2026", D(2025, 8, 1), D(2026, 5, 31))).Id!.Value;
        var newer = (await Svc.CreateSchoolYearAsync(admin, "2026-2027", D(2026, 8, 1), D(2027, 5, 31))).Id!.Value;
        await Svc.CreateTermAsync(admin, newer, "2nd Semester", D(2027, 1, 5), D(2027, 5, 20));
        await Svc.CreateTermAsync(admin, newer, "1st Semester", D(2026, 8, 1), D(2026, 12, 20));
        await Svc.CreateSubjectAsync(admin, "IT200", "Web Systems");
        await Svc.CreateSubjectAsync(admin, "CS101", "Introduction to Programming");

        var view = await Svc.GetAsync(admin);

        Assert.Equal([newer, older], view.SchoolYears.Select(y => y.Id));
        Assert.Equal(["1st Semester", "2nd Semester"], view.SchoolYears[0].Terms.Select(t => t.Name));
        Assert.Equal(["CS101", "IT200"], view.Subjects.Select(s => s.Code));
    }

    [Fact]
    public async Task Every_change_writes_an_audit_row_with_the_target_and_no_audit_row_for_a_refusal_by_rule()
    {
        var admin = _bed.Admin();
        var ids = await _bed.BuildBasicAsync(admin);
        var before = _bed.Count(db => db.AuditEvents);

        Refused(AcademicError.DuplicateName, await Svc.CreateSubjectAsync(admin, "CS101", "Copy"));
        Assert.Equal(before, _bed.Count(db => db.AuditEvents));

        var created = Assert.Single(_bed.Audits("SectionCreated"));
        Assert.Equal(("Section", ids.Section.ToString(), admin.UserId), (created.TargetType, created.TargetId, created.ActorUserId));
        Assert.Equal("BSCS 1-A", created.Details);
    }
}
