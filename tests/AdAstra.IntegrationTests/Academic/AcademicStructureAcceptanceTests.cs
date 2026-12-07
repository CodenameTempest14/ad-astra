using AdAstra.Application.Academic;
using AdAstra.Application.Accounts;
using AdAstra.Domain;
using Xunit;
using static AdAstra.IntegrationTests.Academic.AcademicTestBed;

namespace AdAstra.IntegrationTests.Academic;

/// <summary>
/// P04-F03 acceptance test for F-ADM-04 "Academic structure: school years/terms, subjects, sections/classes,
/// enrolment; assign teachers to classes" (FEATURES.md), written before the feature. One administrator builds a
/// whole term the way a school starts it; everything is still there after a restart; a teacher and a student are
/// refused the same calls, whatever a screen would show.
/// </summary>
[Trait("Category", "Integration")]
public sealed class AcademicStructureAcceptanceTests : IDisposable
{
    private readonly AcademicTestBed _bed = new();

    public void Dispose() => _bed.Dispose();

    [Fact]
    public async Task An_administrator_builds_a_term_assigns_a_teacher_enrols_students_and_it_survives_a_restart()
    {
        var admin = _bed.Admin();
        var teacherId = _bed.AddUser("t.reyes", UserStatus.Active, Role.Teacher);
        var studentA = _bed.AddUser("2026-0001", UserStatus.Active, Role.Student);
        var studentB = _bed.AddUser("2026-0002", UserStatus.Active, Role.Student);
        var svc = _bed.Service;

        var year = await svc.CreateSchoolYearAsync(admin, "2026-2027", D(2026, 8, 1), D(2027, 5, 31));
        var term = await svc.CreateTermAsync(admin, year.Id!.Value, "1st Semester", D(2026, 8, 1), D(2026, 12, 20));
        var subject = await svc.CreateSubjectAsync(admin, "CS101", "Introduction to Programming");
        var section = await svc.CreateSectionAsync(admin, term.Id!.Value, subject.Id!.Value, "BSCS 1-A");
        Assert.All(new[] { year, term, subject, section }, r => Assert.True(r.Succeeded, r.Error?.ToString()));

        Assert.True((await svc.AssignTeacherAsync(admin, section.Id!.Value, teacherId)).Succeeded);
        Assert.True((await svc.EnrolAsync(admin, section.Id!.Value, studentA)).Succeeded);
        Assert.True((await svc.EnrolAsync(admin, section.Id!.Value, studentB)).Succeeded);

        // Restart: a new service and factory on the same file.
        var after = _bed.FreshService();
        var view = await after.GetAsync(admin);

        var y = Assert.Single(view.SchoolYears);
        Assert.Equal("2026-2027", y.Name);
        var t = Assert.Single(y.Terms);
        Assert.Equal(("1st Semester", TermStatus.Active, 1), (t.Name, t.Status, t.SectionCount));
        var s = Assert.Single(view.Subjects);
        Assert.Equal(("CS101", "Introduction to Programming", 1), (s.Code, s.Name, s.SectionCount));
        var c = Assert.Single(view.Sections);
        Assert.Equal(("BSCS 1-A", "CS101", "1st Semester", 2), (c.Name, c.SubjectCode, c.TermName, c.StudentCount));
        Assert.Equal("t.reyes", Assert.Single(c.Teachers).Username);

        var roster = await after.GetRosterAsync(admin, section.Id!.Value);
        Assert.Equal(["2026-0001", "2026-0002"], roster.Select(p => p.Username).Order());

        // Every change left one audit row (year, term, subject, section, assign, 2 enrolments).
        Assert.Equal(7, _bed.Count(db => db.AuditEvents.Where(a => a.Outcome == AuditOutcome.Succeeded && a.ActorUserId == admin.UserId)));
    }

    [Fact]
    public async Task A_teacher_and_a_student_are_refused_every_change_and_nothing_is_written()
    {
        var admin = _bed.Admin();
        var ids = await _bed.BuildBasicAsync(admin);
        var someone = _bed.AddUser("2026-0003", UserStatus.Active, Role.Student);
        var before = _bed.Count(db => db.Sections);

        foreach (var actor in new[] { _bed.Teacher(), _bed.Student(), null })
        {
            var svc = _bed.Service;
            await Assert.ThrowsAsync<NotAuthorizedException>(() => svc.GetAsync(actor));
            await Assert.ThrowsAsync<NotAuthorizedException>(() => svc.CreateSchoolYearAsync(actor, "2027-2028", D(2027, 8, 1), D(2028, 5, 31)));
            await Assert.ThrowsAsync<NotAuthorizedException>(() => svc.CreateSectionAsync(actor, ids.Term, ids.Subject, "BSCS 1-B"));
            await Assert.ThrowsAsync<NotAuthorizedException>(() => svc.DeleteSectionAsync(actor, ids.Section));
            await Assert.ThrowsAsync<NotAuthorizedException>(() => svc.EnrolAsync(actor, ids.Section, someone));
            await Assert.ThrowsAsync<NotAuthorizedException>(() => svc.AssignTeacherAsync(actor, ids.Section, actor?.UserId ?? someone));
        }

        Assert.Equal(before, _bed.Count(db => db.Sections));
        Assert.Equal(1, _bed.Count(db => db.SchoolYears));
        Assert.Equal(0, _bed.Count(db => db.Enrolments));
        Assert.Equal(0, _bed.Count(db => db.SectionTeachers));
        Assert.Equal(18, _bed.Count(db => db.AuditEvents.Where(a => a.Outcome == AuditOutcome.Refused)));
    }
}
