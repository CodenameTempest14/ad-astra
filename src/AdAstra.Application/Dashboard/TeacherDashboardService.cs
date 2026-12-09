using AdAstra.Application.Academic;
using AdAstra.Application.Accounts;
using AdAstra.Application.Data;
using AdAstra.Domain;
using Microsoft.EntityFrameworkCore;

namespace AdAstra.Application.Dashboard;

/// <summary>
/// F-TCH-01 teacher dashboard (P05-F01): one read-only snapshot of the actor's own work for the landing page.
/// Needs <see cref="Permission.ViewOwnClasses"/> and <see cref="Permission.ManageAssessments"/>, each checked first by the
/// Guard (a refusal is audited as <see cref="Action"/>). Rules held here:
/// <list type="bullet">
/// <item>classes = the sections the actor teaches in an <b>active</b> term, read through <see cref="MyClassesService"/> so the
/// "own sections only" rule lives in one place; the student count is their sum (a student in two sections counts twice);</item>
/// <item>windows are only those of classes in an <b>active</b> term, like the classes (s87, code review #2: an archived class's
/// window without a closing time stayed Running for ever);</item>
/// <item>counts and windows cover the actor's <b>own</b> assessments only; Closed ones are in neither;</item>
/// <item>a window (one published assessment given to one section) is Running from <c>OpensUtc</c> (null = already open) up to,
/// not including, <c>ClosesUtc</c> (null = no end); Upcoming when it opens later; an ended window is left out;</item>
/// <item>order: Running first, the soonest closing first (no closing time last), then Upcoming, the soonest opening first.</item>
/// </list>
/// Nothing is written except a Guard refusal. Reads are not audited (like every other read, s58).
/// </summary>
public sealed class TeacherDashboardService(IAppDbContextFactory factory, Guard guard, MyClassesService myClasses, TimeProvider clock)
{
    public const string Action = "ViewDashboard";

    public async Task<TeacherDashboard> GetAsync(Actor? actor)
    {
        await guard.RequireAsync(actor, Permission.ViewOwnClasses, Action);
        await guard.RequireAsync(actor, Permission.ManageAssessments, Action);

        var classes = (await myClasses.GetMyClassesAsync(actor)).Where(c => c.TermStatus == TermStatus.Active).ToList();

        using var db = factory.Create();
        var me = actor!.UserId;
        var counts = await db.Assessments.AsNoTracking().Where(a => a.OwnerUserId == me)
            .GroupBy(a => a.Status).Select(g => new { Status = g.Key, Count = g.Count() }).ToListAsync();

        var rows = await (from a in db.Assessments.AsNoTracking()
                          where a.OwnerUserId == me && a.Status == AssessmentStatus.Published
                          join w in db.AssessmentSections on a.Id equals w.AssessmentId
                          join s in db.Sections on w.SectionId equals s.Id
                          join t in db.Terms on s.TermId equals t.Id
                          where t.Status == TermStatus.Active
                          join sub in db.Subjects on s.SubjectId equals sub.Id
                          select new { a.Id, a.Title, a.Mode, w.SectionId, sub.Code, Section = s.Name, w.OpensUtc, w.ClosesUtc }).ToListAsync();

        var now = clock.GetUtcNow().UtcDateTime;
        var windows = rows
            .Where(r => r.ClosesUtc is null || now < r.ClosesUtc)
            .Select(r => new DashboardWindow(r.Id, r.Title, r.Mode, r.SectionId, $"{r.Code} {r.Section}", r.OpensUtc, r.ClosesUtc,
                r.OpensUtc is null || r.OpensUtc <= now ? WindowState.Running : WindowState.Upcoming))
            .OrderBy(w => w.State)
            .ThenBy(w => w.State == WindowState.Running ? w.ClosesUtc ?? DateTime.MaxValue : w.OpensUtc!.Value)
            .ThenBy(w => w.Title, StringComparer.OrdinalIgnoreCase)
            .ThenBy(w => w.SectionLabel, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new TeacherDashboard(
            classes,
            classes.Sum(c => c.StudentCount),
            counts.SingleOrDefault(c => c.Status == AssessmentStatus.Draft)?.Count ?? 0,
            counts.SingleOrDefault(c => c.Status == AssessmentStatus.Published)?.Count ?? 0,
            windows);
    }
}
