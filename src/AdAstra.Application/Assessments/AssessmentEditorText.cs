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
    public const string RunsHint = "From 1 to 500 on each question. Leave it empty for unlimited.";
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
    public const string ScheduleSaved = "Schedule saved.";
    public const string ScheduleFixErrors = "The schedule was not saved. Fix the classes marked in red.";
    public const string UnreadableTime = "Enter a date and a time, or leave it empty.";
    public const string ScheduleSaveFirst = "Classes and times are set once the draft has a title and is saved.";
    public const string NoClassesTitle = "You have no classes yet";
    public const string NoClassesSubtitle = "An administrator assigns classes to teachers in Academic structure.";

    public const string AccommodationsSaved = "Accommodations saved.";
    public const string AccommodationsFixErrors = "The accommodations were not saved. Fix the students marked in red.";
    public const string ChooseStudent = "Choose a student first.";
    public const string AccommodationsSaveFirst = "Students are given extra time once the draft has a title and is saved.";
    public const string NoStudentsTitle = "No students to choose from";
    public const string NoStudentsSubtitle = "Give the assessment to a class on the Classes and schedule tab first; its students appear here.";
    public const string NotInClass = "No longer in class";

    /// <summary>A student on the Accommodations tab: "Ana Reyes · s-ana".</summary>
    public static string StudentLine(string displayName, string username) => $"{displayName} · {username}";

    /// <summary>The Accommodations tab's hint: what each field does, and the PC's offset (one sentence string).</summary>
    public static string AccommodationsHint(TimeZoneInfo zone) =>
        $"Extra minutes lengthen the time limit and move the closing time. An own time replaces the class's. Times are in this PC's time zone ({Offset(zone)}).";

    /// <summary>A class on the Classes and schedule tab: "CS101 · BSCS 1-A · 1st Semester".</summary>
    public static string ClassLine(string name, string term) => $"{name} · {term}";

    /// <summary>The tab's hint, naming the PC's offset so a teacher on a PC set to another zone notices.</summary>
    public static string ScheduleHint(TimeZoneInfo zone) => $"Times are in this PC's time zone ({Offset(zone)}). Leave a time empty for none.";

    /// <summary>"UTC", "UTC+08:00", "UTC-05:00".</summary>
    private static string Offset(TimeZoneInfo zone)
    {
        var offset = zone.BaseUtcOffset;
        return offset == TimeSpan.Zero ? "UTC" : $"UTC{(offset < TimeSpan.Zero ? "-" : "+")}{offset.Duration():hh\\:mm}";
    }

    public static string Published(string title) => $"“{title}” is published. Its questions and settings can no longer change; its classes and times still can.";

    /// <summary>"Published 7 Dec 2026, 17:40. …" in <paramref name="zone"/>; SQLite gives the time back without a kind, so it is read as UTC.</summary>
    public static string PublishedNotice(DateTime utc, TimeZoneInfo zone) =>
        "Published " + TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone).ToString("d MMM yyyy, HH:mm", Invariant)
        + ". Its questions, tests and settings never change, so every student takes the same ones; its classes and times still can.";

    public static string Mode(AssessmentMode mode) => mode.ToString();

    /// <summary>F-TCH-08 in one sentence per mode.</summary>
    public static string ModeHint(AssessmentMode mode) => mode switch
    {
        AssessmentMode.Practice => "Practice: unlimited runs and instant feedback, for learning rather than grading.",
        AssessmentMode.Assignment => "Assignment: students work on it until its due date.",
        AssessmentMode.Exam => "Exam: timed, with hidden tests that run on Submit.",
        _ => "",
    };

    public static string SubmissionsPhrase(decimal? max) => max is { } m ? $"{m:0} submissions" : "unlimited submissions";

    public static string PenaltyPhrase(decimal percent) => percent == 0m ? "no penalty" : $"{percent:0.##} % penalty per extra submission";

    public static string FeedbackPhrase(FeedbackRelease release) => "feedback " + Feedback(release).ToLowerInvariant();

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
        AssessmentError.NotDraft => "This assessment is published, so its questions and settings can no longer change.",
        AssessmentError.AlreadyAdded => "That question is already in this assessment.",
        AssessmentError.TooMany => $"An assessment can hold at most {AssessmentRules.MaxQuestions.ToString(Invariant)} questions.",
        AssessmentError.Closed => "This assessment is closed, so its classes and times can no longer change.",
        _ => "That could not be saved.",
    };

    private static string Points(decimal points) => points.ToString("#,0.##", Invariant);

    private static string Count(int n, string noun) => n == 1 ? $"1 {noun}" : $"{n.ToString("N0", Invariant)} {noun}s";
}
