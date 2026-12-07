using AdAstra.Application.Accounts;
using AdAstra.Application.Data;
using AdAstra.Domain;
using Microsoft.EntityFrameworkCore;

namespace AdAstra.Application.Academic;

/// <summary>
/// F-TCH-02 "my classes and rosters" (P04-F06, service only until P5, D-040): what a teacher sees of the structure the
/// administrator built. Needs <see cref="Permission.ViewOwnClasses"/> (checked first, so a refusal by role is audited),
/// and then only ever the sections the actor is assigned to: another teacher's roster is refused (and audited), even
/// though the permission is held. Read-only: nothing is written except a refusal. An Administrator sees only the
/// sections they teach themselves; the whole structure stays with <see cref="AcademicStructureService"/>.
/// </summary>
public sealed class MyClassesService(IAppDbContextFactory factory, Guard guard, TimeProvider clock)
{
    private const Permission Needed = Permission.ViewOwnClasses;

    /// <summary>
    /// The sections the actor teaches, newest school year first, then term start, subject code, section name.
    /// Sections of an archived term are included (their term status says so); an empty list when there are none.
    /// </summary>
    public async Task<IReadOnlyList<SectionView>> GetMyClassesAsync(Actor? actor)
    {
        await guard.RequireAsync(actor, Needed, "ViewMyClasses");

        using var db = factory.Create();
        var mine = await (from st in db.SectionTeachers
                          where st.TeacherUserId == actor!.UserId
                          join s in db.Sections on st.SectionId equals s.Id
                          join t in db.Terms on s.TermId equals t.Id
                          join y in db.SchoolYears on t.SchoolYearId equals y.Id
                          join sub in db.Subjects on s.SubjectId equals sub.Id
                          select new { Section = s, Term = t, Year = y, Subject = sub }).ToListAsync();
        if (mine.Count == 0) return [];

        var ids = mine.Select(m => m.Section.Id).ToList();
        var studentCounts = await db.Enrolments.Where(e => ids.Contains(e.SectionId))
            .GroupBy(e => e.SectionId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count);
        var teachers = await (from st in db.SectionTeachers
                              where ids.Contains(st.SectionId)
                              join u in db.Users on st.TeacherUserId equals u.Id
                              select new { st.SectionId, Person = new PersonView(u.Id, u.Username, u.DisplayName, u.Status) }).ToListAsync();

        return mine
            .OrderByDescending(m => m.Year.StartsOn)
            .ThenBy(m => m.Term.StartsOn)
            .ThenBy(m => m.Subject.Code, StringComparer.OrdinalIgnoreCase)
            .ThenBy(m => m.Section.Name, StringComparer.OrdinalIgnoreCase)
            .Select(m => new SectionView(m.Section.Id, m.Term.Id, m.Term.Name, m.Year.Name, m.Term.Status,
                m.Subject.Id, m.Subject.Code, m.Subject.Name, m.Section.Name,
                teachers.Where(t => t.SectionId == m.Section.Id).Select(t => t.Person).OrderBy(p => p.DisplayName, StringComparer.OrdinalIgnoreCase).ToList(),
                studentCounts.GetValueOrDefault(m.Section.Id)))
            .ToList();
    }

    /// <summary>
    /// The students in one of the actor's own sections, by name (a deactivated student is listed with that status).
    /// A section the actor is not assigned to, or one that does not exist, is refused the same way: a
    /// <see cref="NotAuthorizedException"/> and one Refused audit row, so a teacher can't tell which ids exist.
    /// </summary>
    public async Task<IReadOnlyList<PersonView>> GetRosterAsync(Actor? actor, long sectionId)
    {
        await guard.RequireAsync(actor, Needed, "ViewRoster");

        using var db = factory.Create();
        if (!await db.SectionTeachers.AnyAsync(st => st.SectionId == sectionId && st.TeacherUserId == actor!.UserId))
        {
            db.AuditEvents.Add(new AuditEvent
            {
                OccurredUtc = clock.GetUtcNow().UtcDateTime,
                ActorUserId = actor!.UserId,
                Action = "ViewRoster",
                Outcome = AuditOutcome.Refused,
                Details = "not assigned to the section",
            });
            await db.SaveChangesAsync();
            throw new NotAuthorizedException(Needed);
        }

        var people = await (from e in db.Enrolments
                            join u in db.Users on e.StudentUserId equals u.Id
                            where e.SectionId == sectionId
                            select new PersonView(u.Id, u.Username, u.DisplayName, u.Status)).ToListAsync();
        return people.OrderBy(p => p.DisplayName, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Username, StringComparer.OrdinalIgnoreCase).ToList();
    }
}
