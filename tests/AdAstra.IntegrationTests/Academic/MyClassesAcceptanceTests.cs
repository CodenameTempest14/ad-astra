using AdAstra.Application.Academic;
using AdAstra.Application.Accounts;
using AdAstra.Domain;
using Xunit;
using static AdAstra.IntegrationTests.Academic.AcademicTestBed;

namespace AdAstra.IntegrationTests.Academic;

/// <summary>
/// P04-F06 acceptance test for F-TCH-02 "My classes and rosters (read from the administrator's structure)" (FEATURES.md),
/// written before the feature (service only in P4, D-040). A teacher sees exactly the sections they are assigned to and
/// the students in them, still there after a restart; they are refused another teacher's roster; a student and nobody
/// are refused everything. Placeholder names only.
/// </summary>
[Trait("Category", "Integration")]
public sealed class MyClassesAcceptanceTests : IDisposable
{
    private readonly AcademicTestBed _bed = new();

    public void Dispose() => _bed.Dispose();

    [Fact]
    public async Task A_teacher_sees_only_their_own_sections_and_rosters_and_it_survives_a_restart()
    {
        var admin = _bed.Admin();
        var ids = await _bed.BuildBasicAsync(admin);                       // BSCS 1-A, 1st Semester
        var other = await _bed.Service.CreateSectionAsync(admin, ids.Term, ids.Subject, "BSCS 1-B");
        var teacher = _bed.Teacher();
        var colleague = _bed.Teacher();
        var s1 = _bed.AddUser("2026-0001", UserStatus.Active, Role.Student);
        var s2 = _bed.AddUser("2026-0002", UserStatus.Active, Role.Student);
        var s3 = _bed.AddUser("2026-0003", UserStatus.Active, Role.Student);

        Assert.True((await _bed.Service.AssignTeacherAsync(admin, ids.Section, teacher.UserId)).Succeeded);
        Assert.True((await _bed.Service.AssignTeacherAsync(admin, other.Id!.Value, colleague.UserId)).Succeeded);
        Assert.True((await _bed.Service.EnrolAsync(admin, ids.Section, s2)).Succeeded);
        Assert.True((await _bed.Service.EnrolAsync(admin, ids.Section, s1)).Succeeded);
        Assert.True((await _bed.Service.EnrolAsync(admin, other.Id!.Value, s3)).Succeeded);

        // Restart: a new service on the same file.
        var after = _bed.FreshMyClasses();

        var mine = await after.GetMyClassesAsync(teacher);
        var section = Assert.Single(mine);
        Assert.Equal(("BSCS 1-A", "CS101", "1st Semester", "2026-2027", 2), (section.Name, section.SubjectCode, section.TermName, section.SchoolYearName, section.StudentCount));

        var roster = await after.GetRosterAsync(teacher, ids.Section);
        Assert.Equal(["2026-0001", "2026-0002"], roster.Select(p => p.Username));

        var theirs = Assert.Single(await after.GetMyClassesAsync(colleague));
        Assert.Equal("BSCS 1-B", theirs.Name);

        // A teacher is refused a roster of a section they are not assigned to, and the refusal is audited.
        await Assert.ThrowsAsync<NotAuthorizedException>(() => after.GetRosterAsync(teacher, other.Id!.Value));
        Assert.Single(_bed.Audits("ViewRoster"), a => a.Outcome == AuditOutcome.Refused && a.ActorUserId == teacher.UserId);

        // Reading changes nothing: no success audit rows were added by the reads.
        Assert.DoesNotContain(_bed.Audits("ViewMyClasses"), a => a.Outcome == AuditOutcome.Succeeded);
    }

    [Fact]
    public async Task A_student_and_nobody_are_refused_and_a_teacher_with_no_sections_sees_an_empty_list()
    {
        var admin = _bed.Admin();
        var ids = await _bed.BuildBasicAsync(admin);

        foreach (var actor in new[] { _bed.Student(), null })
        {
            await Assert.ThrowsAsync<NotAuthorizedException>(() => _bed.MyClasses.GetMyClassesAsync(actor));
            await Assert.ThrowsAsync<NotAuthorizedException>(() => _bed.MyClasses.GetRosterAsync(actor, ids.Section));
        }

        Assert.Empty(await _bed.MyClasses.GetMyClassesAsync(_bed.Teacher()));
        Assert.Equal(4, _bed.Count(db => db.AuditEvents.Where(a => a.Outcome == AuditOutcome.Refused)));
    }
}
