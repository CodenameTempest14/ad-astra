using System.Globalization;

namespace AdAstra.Application.Assessments;

/// <summary>
/// The words of the question bank (P05-UI-07), kept out of the Razor file so they are tested without a browser. Every sentence
/// comes back as ONE string (s56/s57 lesson: text split over several nodes is drawn differently by Chromium and WebView2).
/// Numbers use the invariant culture, so the screen reads the same on every PC. Readiness words are the question editor's
/// (<see cref="QuestionEditorText.Readiness"/>), so the two screens never disagree.
/// </summary>
public static class QuestionBankText
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public const string NotAllowed = "You are not allowed to open the question bank.";
    public const string NoneTitle = "No questions yet";
    public const string NoneSubtitle = "Write your first question. Questions other teachers share appear here too, ready to clone.";
    public const string NoMatchTitle = "No questions match";
    public const string NoMatchSubtitle = "Try a different search, or clear the filters.";
    public const string DeleteTitle = "Delete this question?";
    public const string DeleteBody = "The question and its test cases are removed. Copies other teachers made are not affected.";
    public const string CloneHint = "Make a private copy you can edit";

    /// <summary>"7 questions", or "2 of 7 questions" while a filter hides some.</summary>
    public static string Count(int shown, int total) =>
        shown == total
            ? string.Create(Invariant, $"{total:N0} question{(total == 1 ? "" : "s")}")
            : string.Create(Invariant, $"{shown:N0} of {total:N0} questions");

    public static string Scope(QuestionScope scope) => scope switch
    {
        QuestionScope.Mine => "My questions",
        QuestionScope.Shared => "Shared with me",
        _ => "All questions",
    };

    /// <summary>"Yours · private", "Yours · shared" or "Shared by Ana Reyes".</summary>
    public static string Owner(QuestionSummary q) =>
        q.IsMine ? (q.IsShared ? "Yours · shared" : "Yours · private") : $"Shared by {q.OwnerName}";

    /// <summary>"Python · Easy": the line under a card's title.</summary>
    public static string About(QuestionSummary q) =>
        $"{AssessmentListText.Language(q.Language)} · {QuestionEditorText.Difficulty(q.Difficulty)}";

    public static string Tests(int count) => count switch
    {
        0 => "No tests",
        1 => "1 test",
        _ => string.Create(Invariant, $"{count:N0} tests"),
    };

    /// <summary>"+2": the tags a card has no room for.</summary>
    public static string MoreTags(int hidden) => string.Create(Invariant, $"+{hidden}");

    public static string Cloned(string copyTitle) => $"Copy made: “{copyTitle}”. It is private until you share it.";

    public static string Deleted(string title) => $"“{title}” was deleted.";

    /// <summary>The plain-word reason a clone or delete was refused.</summary>
    public static string Describe(QuestionError error) => error switch
    {
        QuestionError.NotFound => "That question no longer exists, or it is no longer shared. The list has been refreshed.",
        QuestionError.InUse => "An assessment uses this question, so it can't be deleted. Remove it from the assessment first, or clone it to make a changed copy.",
        _ => "That could not be done.",
    };
}
