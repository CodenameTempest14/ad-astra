using System.Globalization;
using AdAstra.Domain;

namespace AdAstra.Application.Assessments;

/// <summary>
/// The words of the teacher's assessment list (P05-UI-03), kept out of the Razor file so they are tested without a browser.
/// Every sentence comes back as ONE string (s56/s57 lesson: text split over several nodes is drawn differently by Chromium
/// and WebView2). Numbers and dates use the invariant culture, so the screen reads the same on every PC; times are stored in
/// UTC and shown in the PC's own time zone.
/// </summary>
public static class AssessmentListText
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public const string NoneTitle = "No assessments yet";
    public const string NoneSubtitle = "Create your first assessment to see it here. Drafts and published assessments both appear in this list.";
    public const string NoMatchTitle = "No assessments match";
    public const string NoMatchSubtitle = "Try a different search, or clear the filters.";
    public const string DeleteTitle = "Delete this draft?";
    public const string DeleteBody = "The draft and its list of questions are removed. The questions themselves stay in your question bank.";

    /// <summary>"6 assessments", or "2 of 6 assessments" while a filter hides some.</summary>
    public static string Count(int shown, int total) =>
        shown == total
            ? string.Create(Invariant, $"{total:N0} assessment{(total == 1 ? "" : "s")}")
            : string.Create(Invariant, $"{shown:N0} of {total:N0} assessments");

    /// <summary>The name people know a toolchain id by: "C", "C++", "Java", "Python", "C#".</summary>
    public static string Language(string id) => id switch
    {
        "c" => "C",
        "cpp" => "C++",
        "java" => "Java",
        "python" => "Python",
        "csharp" => "C#",
        _ => id,
    };

    /// <summary>"Java, Python", or "None yet" for an assessment with no questions.</summary>
    public static string Languages(IReadOnlyList<string> ids) =>
        ids.Count == 0 ? "None yet" : string.Join(", ", ids.Select(Language));

    public static string Status(AssessmentStatus status) => status.ToString();

    public static string Mode(AssessmentMode mode) => mode.ToString();

    /// <summary>"10", "7.5", "1,000".</summary>
    public static string Points(decimal points) => points.ToString("#,0.##", Invariant);

    /// <summary>"7 Dec 2026, 17:00" in <paramref name="zone"/>. SQLite gives the time back without a kind: it was written as
    /// UTC, so it is read as UTC.</summary>
    public static string Updated(DateTime utc, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone).ToString("d MMM yyyy, HH:mm", Invariant);

    /// <summary>"Draft · Exam · 3 questions": the line under the title in the delete dialog.</summary>
    public static string About(AssessmentSummary a) =>
        $"{Status(a.Status)} · {Mode(a.Mode)} · " + a.QuestionCount switch
        {
            0 => "No questions",
            1 => "1 question",
            var n => string.Create(Invariant, $"{n:N0} questions"),
        };

    public static string Deleted(string title) => $"“{title}” was deleted.";

    /// <summary>The plain-word reason a delete was refused.</summary>
    public static string Describe(AssessmentError error) => error switch
    {
        AssessmentError.NotFound => "That assessment no longer exists. The list has been refreshed.",
        AssessmentError.NotDraft => "Only a draft can be deleted. A published assessment is kept for its students' work.",
        _ => "That could not be done.",
    };
}
