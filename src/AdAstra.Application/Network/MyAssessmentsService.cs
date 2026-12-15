using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Application.Data;
using AdAstra.Domain;
using Microsoft.EntityFrameworkCore;

namespace AdAstra.Application.Network;

/// <summary>
/// P6 plan step 5 (s94): the assessments a student sees on a lab PC (<c>GET /api/my-assessments</c>, P06-08). The rules:
/// <list type="bullet">
/// <item>Students only (<see cref="Permission.TakeAssessments"/>), checked here even though a network session can only
/// belong to a student: the token says who, the service says whether (D-047).</item>
/// <item>Listed: assessments with status Published, given to a class (<c>AssessmentSections</c>) of an Active term that
/// the student is enrolled in. Drafts, Closed assessments, other classes and archived terms stay out.</item>
/// <item>The window is the student's own: <see cref="AccommodationRules.Effective"/> with THEIR accommodation, so the
/// lab PC and P07's timer get one answer.</item>
/// <item>Upcoming ones are listed (the student sees what is coming; starting one is refused later). One whose own closing
/// time has passed is left out; the closing moment itself counts as ended, as on the teacher dashboard.</item>
/// <item>A student in two classes given the same assessment gets one line: the window that closes last (none = last),
/// then the one that opens first (none = first), then the longer limit (none = longest).</item>
/// <item>Order: open now first (soonest closing first, no closing time last), then upcoming (soonest opening first),
/// then title.</item>
/// <item>A listing writes no audit row; a refused check does (<see cref="Guard"/>).</item>
/// </list>
/// Only <see cref="StudentAssessmentSummary"/> fields leave this method: no question, test or solution (D-049).
/// </summary>
public sealed class MyAssessmentsService(IAppDbContextFactory factory, Guard guard, TimeProvider clock)
{
    public const string Action = "ListMyAssessments";

    public async Task<MyAssessmentsResponse> ListAsync(Actor? actor)
    {
        await guard.RequireAsync(actor, Permission.TakeAssessments, Action);
        var me = actor!.UserId;

        using var db = factory.Create();
        var now = clock.GetUtcNow().UtcDateTime;
        var lines = (await StudentWindows.ForAsync(db, me, now, [AssessmentStatus.Published]))
            .Where(w => !w.Ended)
            .Select(w => new StudentAssessmentSummary(w.AssessmentId, w.Title, w.Mode, w.Window.OpensUtc, w.Window.ClosesUtc, w.Window.TimeLimitMinutes))
            .ToList();

        bool IsOpen(StudentAssessmentSummary a) => a.OpensUtc is null || a.OpensUtc <= now;
        return new MyAssessmentsResponse(lines
            .OrderBy(a => IsOpen(a) ? 0 : 1)
            .ThenBy(a => IsOpen(a) ? a.ClosesUtc ?? DateTime.MaxValue : a.OpensUtc!.Value)
            .ThenBy(a => a.Title, StringComparer.OrdinalIgnoreCase)
            .ThenBy(a => a.AssessmentId)
            .ToList());
    }
}
