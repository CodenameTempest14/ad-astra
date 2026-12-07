using AdAstra.Application.Accounts;
using AdAstra.Domain;
using Xunit;
using static AdAstra.IntegrationTests.Academic.AcademicTestBed;

namespace AdAstra.IntegrationTests.Academic;

/// <summary>P04-F06 rules of <see cref="AdAstra.Application.Academic.MyClassesService"/> against a real SQLite file.</summary>
[Trait("Category", "Integration")]
public sealed class MyClassesServiceTests : IDisposable
{
    private readonly AcademicTestBed _bed = new();

    public void Dispose() => _bed.Dispose();

    [Fact]
    public async Task An_administrator_sees_only_the_sections_they_teach_themselves()
    {
        var admin = _bed.Admin();
        var ids = await _bed.BuildBasicAsync(admin);

        Assert.Empty(await _bed.MyClasses.GetMyClassesAsync(admin));
        await Assert.ThrowsAsync<NotAuthorizedException>(() => _bed.MyClasses.GetRosterAsync(admin, ids.Section));

        await _bed.Service.AssignTeacherAsync(admin, ids.Section, admin.UserId);
        Assert.Equal("BSCS 1-A", Assert.Single(await _bed.MyClasses.GetMyClassesAsync(admin)).Name);
        Assert.Empty(await _bed.MyClasses.GetRosterAsync(admin, ids.Section));
    }

    [Fact]
    public async Task Sections_come_newest_year_first_then_term_subject_and_name_and_an_archived_term_is_included()
    {
        var admin = _bed.Admin();
        var teacher = _bed.Teacher();
        var old = await _bed.Service.CreateSchoolYearAsync(admin, "2025-2026", D(2025, 8, 1), D(2026, 5, 31));
        var oldTerm = await _bed.Service.CreateTermAsync(admin, old.Id!.Value, "2nd Semester", D(2026, 1, 5), D(2026, 5, 20));
        var ids = await _bed.BuildBasicAsync(admin);
        var math = await _bed.Service.CreateSubjectAsync(admin, "MA101", "Calculus");
        var b = await _bed.Service.CreateSectionAsync(admin, ids.Term, ids.Subject, "BSCS 1-B");
        var m = await _bed.Service.CreateSectionAsync(admin, ids.Term, math.Id!.Value, "BSCS 1-A");
        var o = await _bed.Service.CreateSectionAsync(admin, oldTerm.Id!.Value, ids.Subject, "BSCS 1-A");
        foreach (var section in new[] { ids.Section, b.Id!.Value, m.Id!.Value, o.Id!.Value })
            Assert.True((await _bed.Service.AssignTeacherAsync(admin, section, teacher.UserId)).Succeeded);
        Assert.True((await _bed.Service.SetTermStatusAsync(admin, oldTerm.Id!.Value, TermStatus.Archived)).Succeeded);

        var mine = await _bed.MyClasses.GetMyClassesAsync(teacher);

        Assert.Equal(
            ["2026-2027 CS101 BSCS 1-A", "2026-2027 CS101 BSCS 1-B", "2026-2027 MA101 BSCS 1-A", "2025-2026 CS101 BSCS 1-A"],
            mine.Select(s => $"{s.SchoolYearName} {s.SubjectCode} {s.Name}"));
        Assert.Equal(TermStatus.Archived, mine[^1].TermStatus);
    }

    [Fact]
    public async Task A_roster_is_by_name_lists_a_deactivated_student_as_such_and_counts_match_the_section_view()
    {
        var admin = _bed.Admin();
        var ids = await _bed.BuildBasicAsync(admin);
        var teacher = _bed.Teacher();
        await _bed.Service.AssignTeacherAsync(admin, ids.Section, teacher.UserId);
        var zed = _bed.AddUser("zed", UserStatus.Active, Role.Student);
        var amy = _bed.AddUser("amy", UserStatus.Active, Role.Student);
        await _bed.Service.EnrolAsync(admin, ids.Section, zed);
        await _bed.Service.EnrolAsync(admin, ids.Section, amy);
        using (var db = _bed.Factory.Create())
        {
            db.Users.Single(u => u.Id == zed).Status = UserStatus.Deactivated;
            db.SaveChanges();
        }

        var roster = await _bed.MyClasses.GetRosterAsync(teacher, ids.Section);

        Assert.Equal(["amy", "zed"], roster.Select(p => p.Username));
        Assert.Equal(UserStatus.Deactivated, roster[1].Status);
        Assert.Equal(2, Assert.Single(await _bed.MyClasses.GetMyClassesAsync(teacher)).StudentCount);
    }

    [Fact]
    public async Task A_section_that_does_not_exist_is_refused_like_one_that_is_not_yours_with_one_audit_row_each()
    {
        var admin = _bed.Admin();
        var ids = await _bed.BuildBasicAsync(admin);
        var teacher = _bed.Teacher();     // assigned to nothing

        await Assert.ThrowsAsync<NotAuthorizedException>(() => _bed.MyClasses.GetRosterAsync(teacher, ids.Section));
        await Assert.ThrowsAsync<NotAuthorizedException>(() => _bed.MyClasses.GetRosterAsync(teacher, 99999));

        Assert.Equal(2, _bed.Audits("ViewRoster").Count(a => a.Outcome == AuditOutcome.Refused && a.ActorUserId == teacher.UserId));
    }

    [Fact]
    public async Task A_student_is_refused_by_permission_and_the_refusal_names_the_permission()
    {
        var student = _bed.Student();

        var ex = await Assert.ThrowsAsync<NotAuthorizedException>(() => _bed.MyClasses.GetMyClassesAsync(student));

        Assert.Equal(Permission.ViewOwnClasses, ex.Permission);
        Assert.Contains("ViewOwnClasses", Assert.Single(_bed.Audits("ViewMyClasses")).Details);
    }

    [Fact]
    public async Task Reading_my_classes_writes_nothing()
    {
        var admin = _bed.Admin();
        var ids = await _bed.BuildBasicAsync(admin);
        var teacher = _bed.Teacher();
        await _bed.Service.AssignTeacherAsync(admin, ids.Section, teacher.UserId);
        var before = _bed.Count(db => db.AuditEvents);

        await _bed.MyClasses.GetMyClassesAsync(teacher);
        await _bed.MyClasses.GetRosterAsync(teacher, ids.Section);

        Assert.Equal(before, _bed.Count(db => db.AuditEvents));
    }
}
