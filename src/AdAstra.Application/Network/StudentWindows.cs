using AdAstra.Application.Assessments;
using AdAstra.Application.Data;
using AdAstra.Domain;
using Microsoft.EntityFrameworkCore;

namespace AdAstra.Application.Network;

/// <summary>One assessment as one student may take it: the student's own window and whether it has ended.</summary>
internal sealed record StudentWindow(long AssessmentId, string Title, AssessmentMode Mode, AssessmentStatus Status, EffectiveWindow Window, bool Ended)
{
    /// <summary>True before the own opening time. The opening moment itself counts as open.</summary>
    public bool NotOpenYet(DateTime now) => Window.OpensUtc is { } opens && now < opens;
}

/// <summary>
/// The one rule for "which assessments is this student given, and with which window" (s94, moved here in s95 so
/// "my assessments" and start attempt cannot disagree):
/// <list type="bullet">
/// <item>An assessment counts when it is given (<c>AssessmentSections</c>) to a class of an Active term the student is
/// enrolled in, and its status is one of those asked for.</item>
/// <item>Each class window becomes the student's own through <see cref="AccommodationRules.Effective"/> with THEIR
/// accommodation for that assessment.</item>
/// <item>A student in two classes given the same assessment gets one window: the one that closes last (none = last),
/// then opens first (none = first), then the longer limit (none = longest). That order puts every window that has not
/// ended before every one that has, so an ended class window never hides an open one.</item>
/// <item>Ended = the own closing time is reached (the closing moment itself counts as ended).</item>
/// </list>
/// </summary>
internal static class StudentWindows
{
    public static async Task<List<StudentWindow>> ForAsync(
        IAppDbContext db, long studentUserId, DateTime now, IReadOnlyCollection<AssessmentStatus> statuses, long? onlyAssessmentId = null)
    {
        var rows = await (from e in db.Enrolments.AsNoTracking()
                          where e.StudentUserId == studentUserId
                          join s in db.Sections on e.SectionId equals s.Id
                          join t in db.Terms on s.TermId equals t.Id
                          where t.Status == TermStatus.Active
                          join w in db.AssessmentSections on s.Id equals w.SectionId
                          join a in db.Assessments on w.AssessmentId equals a.Id
                          where statuses.Contains(a.Status) && (onlyAssessmentId == null || a.Id == onlyAssessmentId)
                          select new { a.Id, a.Title, a.Mode, a.Status, w.OpensUtc, w.ClosesUtc, w.TimeLimitMinutes }).ToListAsync();

        var ids = rows.Select(w => w.Id).Distinct().ToList();
        var accommodations = await db.Accommodations.AsNoTracking()
            .Where(x => x.StudentUserId == studentUserId && ids.Contains(x.AssessmentId))
            .ToDictionaryAsync(x => x.AssessmentId, x => new AccommodationEntry(x.StudentUserId, x.ExtraMinutes, x.OpensUtc, x.ClosesUtc));

        return rows
            .Select(w => new
            {
                w.Id, w.Title, w.Mode, w.Status,
                Window = AccommodationRules.Effective(new ScheduleEntry(0, w.OpensUtc, w.ClosesUtc, w.TimeLimitMinutes),
                    accommodations.GetValueOrDefault(w.Id)),
            })
            .GroupBy(w => w.Id)
            .Select(g => g
                .OrderByDescending(w => w.Window.ClosesUtc ?? DateTime.MaxValue)
                .ThenBy(w => w.Window.OpensUtc ?? DateTime.MinValue)
                .ThenByDescending(w => w.Window.TimeLimitMinutes ?? int.MaxValue)
                .First())
            .Select(w => new StudentWindow(w.Id, w.Title, w.Mode, w.Status, w.Window,
                Ended: w.Window.ClosesUtc is { } closes && now >= closes))
            .ToList();
    }
}
