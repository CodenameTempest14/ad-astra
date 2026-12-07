using System.Globalization;
using AdAstra.Domain;

namespace AdAstra.Application.Assessments;

/// <summary>
/// The words of the assessment editor (P05-UI-04), kept out of the Razor file so they are tested without a browser. Every
/// sentence comes back as ONE string (s56/s57 lesson: text split over several nodes is drawn differently by Chromium and
/// WebView2). Numbers and dates use the invariant culture; times are stored in UTC and shown in the PC's own time zone.
/// </summary>
public static class AssessmentEditorText
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public const string Created = "Draft saved. You can now add questions from your bank.";
    public const string Saved = "Changes saved.";
    public const string FixErrors = "Nothing was saved. Fix the fields marked in red.";
    public const string ChooseQuestion = "Choose a question from your bank first.";
    public const string NoQuestions = "Add at least one question";
    public const string UnsavedChanges = "Save your changes first";
    public const string TitleHint = "Students see this title. Up to 200 characters.";
    public const string InstructionsHint = "Shown to students before they start. Optional.";
    public const string SubmissionsHint = "From 1 to 100. Leave it empty for unlimited.";
    public const string PenaltyHint = "Taken off the score for each submission after the first. 0 means no penalty.";
    public const string SaveFirstTitle = "Save the draft first";
    public const string SaveFirstSubtitle = "Questions are added from your bank once the draft has a title and is saved.";
    public const string NoQuestionsTitle = "No questions yet";
    public const string NoQuestionsSubtitle = "Pick a question from your bank below and give it points.";
    public const string EmptyBank = "Your bank has no other questions. Write questions in the question bank first.";
    public const string FrozenNote = "Publishing saves a frozen copy of the questions and tests. Later edits to a question in the bank do not change this assessment.";
    public const string BlockedIntro = "This assessment cannot be published yet.";
    public const string ReadyIntro = "Publishing makes this assessment final. Check it once more:";
    public const string NotFoundTitle = "Assessment not found";
    public const string NotFoundSubtitle = "It may have been deleted, or it belongs to another teacher.";

    public static string Published(string title) => $"“{title}” is published. It can no longer change.";

    /// <summary>"Published 7 Dec 2026, 17:40. …" in <paramref name="zone"/>; SQLite gives the time back without a kind, so it is read as UTC.</summary>
    public static string PublishedNotice(DateTime utc, TimeZoneInfo zone) =>
        "Published " + TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone).ToString("d MMM yyyy, HH:mm", Invariant)
        + ". A published assessment never changes, so its students all take the same questions and tests.";

    public static string Mode(AssessmentMode mode) => mode.ToString();

    /// <summary>F-TCH-08 in one sentence per mode.</summary>
    public static string ModeHint(AssessmentMode mode) => mode switch
    {
        AssessmentMode.Practice => "Practice: unlimited runs and instant feedback, for learning rather than grading.",
        AssessmentMode.Assignment => "Assignment: students work on it until its due date.",
        AssessmentMode.Exam => "Exam: timed, with hidden tests that run on Submit.",
        _ => "",
    };

    public static string Feedback(FeedbackRelease release) => release switch
    {
        FeedbackRelease.Immediately => "Immediately",
        FeedbackRelease.AfterClose => "After it closes",
        FeedbackRelease.Never => "Never",
        _ => release.ToString(),
    };

    /// <summary>F-TCH-13: what students see, and when.</summary>
    public static string FeedbackHint(FeedbackRelease release) => release switch
    {
        FeedbackRelease.Immediately => "Students see each test's result as soon as their submission is marked.",
        FeedbackRelease.AfterClose => "Students see each test's result once the assessment closes.",
        FeedbackRelease.Never => "Students see their score only, never each test's result.",
        _ => "",
    };

    /// <summary>"3 questions · 32.5 points", or "No questions yet".</summary>
    public static string Summary(int questions, decimal points) =>
        questions == 0 ? "No questions yet" : $"{Count(questions, "question")} · {Points(points)} point{(points == 1m ? "" : "s")}";

    /// <summary>An option of the add-question list: "Sum of two numbers · Python · ready".</summary>
    public static string QuestionOption(QuestionSummary q) =>
        $"{q.Title} · {AssessmentListText.Language(q.Language)} · {(q.TestCount == 0 ? "no tests" : q.IsReady ? "ready" : "not ready")}";

    /// <summary>The line under a question's title in the list: "Java · 3 tests".</summary>
    public static string QuestionLine(AssessmentQuestionView q) =>
        $"{AssessmentListText.Language(q.Language)} · {(q.TestCount == 0 ? "no tests" : Count(q.TestCount, "test"))}";

    public static string Ready(int position, string title) => $"Question {position.ToString(Invariant)}: {title} is ready";
    public static string NotReady(int position, string title) => $"Question {position.ToString(Invariant)}: {title} is not ready";
    public static string NoTests(int position, string title) => $"Question {position.ToString(Invariant)}: {title} has no tests";
    public const string NotReadyDetail = "Run its reference solution against its tests in the question editor.";
    public const string NoTestsDetail = "Add at least one test case in the question editor.";
    public const string UnsavedDetail = "Publishing uses what is saved; save or discard the changes on this page.";
    public const string AllReadyDetail = "Each reference solution passes all of its tests.";

    public static string AllReady(int count) => count == 1 ? "1 question, ready to publish" : $"{count.ToString(Invariant)} questions, every one ready";

    /// <summary>The settings line of the publish dialog: "Exam · up to 3 submissions · 10 % off per extra submission · feedback after it closes".</summary>
    public static string Settings(AssessmentMode mode, int? maxSubmissions, decimal penalty, FeedbackRelease release)
    {
        var submissions = maxSubmissions switch
        {
            null => "unlimited submissions",
            1 => "1 submission",
            var n => $"up to {n.Value.ToString(Invariant)} submissions",
        };
        var off = penalty == 0m ? "no penalty" : $"{Points(penalty)} % off per extra submission";
        var feedback = release switch
        {
            FeedbackRelease.Immediately => "feedback immediately",
            FeedbackRelease.AfterClose => "feedback after it closes",
            _ => "no feedback",
        };
        return $"{Mode(mode)} · {submissions} · {off} · {feedback}";
    }

    /// <summary>The plain-word reason a change was refused.</summary>
    public static string Describe(AssessmentError error) => error switch
    {
        AssessmentError.NotFound => "That assessment no longer exists, or it is not yours.",
        AssessmentError.NotDraft => "This assessment is published, so it can no longer change.",
        AssessmentError.AlreadyAdded => "That question is already in this assessment.",
        AssessmentError.TooMany => $"An assessment can hold at most {AssessmentRules.MaxQuestions.ToString(Invariant)} questions.",
        _ => "That could not be saved.",
    };

    private static string Points(decimal points) => points.ToString("#,0.##", Invariant);

    private static string Count(int n, string noun) => n == 1 ? $"1 {noun}" : $"{n.ToString("N0", Invariant)} {noun}s";
}
