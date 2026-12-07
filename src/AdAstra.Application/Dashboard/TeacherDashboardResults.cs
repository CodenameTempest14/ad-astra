using AdAstra.Application.Academic;
using AdAstra.Domain;

namespace AdAstra.Application.Dashboard;

/// <summary>
/// What the teacher dashboard shows (F-TCH-01), read in one call. Only the actor's own data: the sections they teach in an
/// active term, their own assessments, and the windows of those assessments that are open now or open later.
/// "Submissions needing review" is not here: there are no submissions before the student workspace (P07).
/// </summary>
public sealed record TeacherDashboard(
    IReadOnlyList<SectionView> Classes,
    int StudentCount,
    int DraftCount,
    int PublishedCount,
    IReadOnlyList<DashboardWindow> Windows)
{
    public static readonly TeacherDashboard Empty = new([], 0, 0, 0, []);
}

/// <summary>Whether a published assessment's window for one section is open now or opens later. Ended windows are not listed.</summary>
public enum WindowState
{
    Running,
    Upcoming,
}

/// <summary>
/// One published assessment as given to one section. <see cref="OpensUtc"/> null = open from publishing; <see cref="ClosesUtc"/>
/// null = no closing time. <see cref="SectionLabel"/> is the subject code and section name as one string ("CS101 BSCS 1-A").
/// </summary>
public sealed record DashboardWindow(
    long AssessmentId,
    string Title,
    AssessmentMode Mode,
    long SectionId,
    string SectionLabel,
    DateTime? OpensUtc,
    DateTime? ClosesUtc,
    WindowState State);
