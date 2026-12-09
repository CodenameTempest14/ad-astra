using AdAstra.Application.Assessments;
using AdAstra.Domain;
using Xunit;

namespace AdAstra.UnitTests.Application;

/// <summary>
/// P05-UI-04: the words of the assessment editor. Every sentence is ONE string (s56/s57 lesson); numbers use the invariant
/// culture; times are stored in UTC and shown in the PC's own time zone.
/// </summary>
[Trait("Category", "Fast")]
public sealed class AssessmentEditorTextTests
{
    private static readonly TimeZoneInfo Manila = TimeZoneInfo.CreateCustomTimeZone("UTC+8", TimeSpan.FromHours(8), "UTC+8", "UTC+8");

    [Theory]
    [InlineData(AssessmentMode.Practice, "Practice")]
    [InlineData(AssessmentMode.Assignment, "Assignment")]
    [InlineData(AssessmentMode.Exam, "Exam")]
    public void Each_mode_has_a_name(AssessmentMode mode, string expected) => Assert.Equal(expected, AssessmentEditorText.Mode(mode));

    [Theory]
    [InlineData(AssessmentMode.Practice, "Practice: unlimited runs and instant feedback, for learning rather than grading.")]
    [InlineData(AssessmentMode.Assignment, "Assignment: students work on it until its due date.")]
    [InlineData(AssessmentMode.Exam, "Exam: timed, with hidden tests that run on Submit.")]
    public void Each_mode_says_what_it_means_in_one_sentence(AssessmentMode mode, string expected) =>
        Assert.Equal(expected, AssessmentEditorText.ModeHint(mode));

    [Theory]
    [InlineData(FeedbackRelease.Immediately, "Immediately")]
    [InlineData(FeedbackRelease.AfterClose, "After it closes")]
    [InlineData(FeedbackRelease.Never, "Never")]
    public void Each_feedback_choice_has_a_name(FeedbackRelease release, string expected) =>
        Assert.Equal(expected, AssessmentEditorText.Feedback(release));

    [Theory]
    [InlineData(FeedbackRelease.Immediately, "Students see each test's result as soon as their submission is marked.")]
    [InlineData(FeedbackRelease.AfterClose, "Students see each test's result once the assessment closes.")]
    [InlineData(FeedbackRelease.Never, "Students see their score only, never each test's result.")]
    public void Each_feedback_choice_says_what_students_see(FeedbackRelease release, string expected) =>
        Assert.Equal(expected, AssessmentEditorText.FeedbackHint(release));

    [Theory]
    [InlineData(0, "0", "No questions yet")]
    [InlineData(1, "10", "1 question · 10 points")]
    [InlineData(3, "32.5", "3 questions · 32.5 points")]
    [InlineData(2, "1", "2 questions · 1 point")]
    [InlineData(4, "1200", "4 questions · 1,200 points")]
    public void The_summary_counts_questions_and_points(int questions, string points, string expected) =>
        Assert.Equal(expected, AssessmentEditorText.Summary(questions, decimal.Parse(points, System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    public void A_bank_question_is_offered_with_its_language_and_whether_it_is_ready()
    {
        var ready = new QuestionSummary(1, "Sum of two numbers", "python", QuestionDifficulty.Easy, [], false, true, "Me", true, 2, DateTime.UtcNow);
        var not = ready with { Title = "Reverse a string", Language = "cpp", IsReady = false };
        var none = ready with { Title = "Binary search", Language = "csharp", IsReady = false, TestCount = 0 };

        Assert.Equal("Sum of two numbers · Python · ready", AssessmentEditorText.QuestionOption(ready));
        Assert.Equal("Reverse a string · C++ · not ready", AssessmentEditorText.QuestionOption(not));
        Assert.Equal("Binary search · C# · no tests", AssessmentEditorText.QuestionOption(none));
    }

    [Fact]
    public void A_question_row_says_its_language_and_test_count_in_one_line()
    {
        var q = new AssessmentQuestionView(5, 9, 1, 10m, "Sum", "java", true, 3, false);
        Assert.Equal("Java · 3 tests", AssessmentEditorText.QuestionLine(q));
        Assert.Equal("Java · 1 test", AssessmentEditorText.QuestionLine(q with { TestCount = 1 }));
        Assert.Equal("Java · no tests", AssessmentEditorText.QuestionLine(q with { TestCount = 0 }));
    }

    [Fact]
    public void The_publish_checks_name_the_question_by_position_and_title()
    {
        Assert.Equal("Question 1: Sum of two numbers is ready", AssessmentEditorText.Ready(1, "Sum of two numbers"));
        Assert.Equal("Question 2: Reverse a string is not ready", AssessmentEditorText.NotReady(2, "Reverse a string"));
        Assert.Equal("Question 3: Binary search has no tests", AssessmentEditorText.NoTests(3, "Binary search"));
        Assert.Equal("1 question, ready to publish", AssessmentEditorText.AllReady(1));
        Assert.Equal("3 questions, every one ready", AssessmentEditorText.AllReady(3));
    }

    [Fact]
    public void The_settings_line_reads_as_one_sentence()
    {
        Assert.Equal("Exam · up to 3 submissions · 10 % off per extra submission · feedback after it closes",
            AssessmentEditorText.Settings(AssessmentMode.Exam, 3, 10m, FeedbackRelease.AfterClose));
        Assert.Equal("Practice · unlimited submissions · no penalty · feedback immediately",
            AssessmentEditorText.Settings(AssessmentMode.Practice, null, 0m, FeedbackRelease.Immediately));
        Assert.Equal("Assignment · 1 submission · no penalty · no feedback",
            AssessmentEditorText.Settings(AssessmentMode.Assignment, 1, 0m, FeedbackRelease.Never));
        Assert.Equal("Exam · up to 2 submissions · 2.5 % off per extra submission · no feedback",
            AssessmentEditorText.Settings(AssessmentMode.Exam, 2, 2.5m, FeedbackRelease.Never));
    }

    [Fact]
    public void Published_messages_name_the_assessment_and_the_local_time()
    {
        // F-TCH-09 (s80): the questions, tests and settings are frozen at publish (D-044); the classes and times still change.
        Assert.Equal("“Loops quiz” is published. Its questions and settings can no longer change; its classes and times still can.",
            AssessmentEditorText.Published("Loops quiz"));
        Assert.Equal("Published 7 Dec 2026, 17:40. Its questions, tests and settings never change, so every student takes the same ones; its classes and times still can.",
            AssessmentEditorText.PublishedNotice(new DateTime(2026, 12, 7, 9, 40, 0, DateTimeKind.Unspecified), Manila));
    }

    [Fact]
    public void Schedule_words_are_one_string_each()
    {
        Assert.Equal("Schedule saved.", AssessmentEditorText.ScheduleSaved);
        Assert.Equal("The schedule was not saved. Fix the classes marked in red.", AssessmentEditorText.ScheduleFixErrors);
        Assert.Equal("Classes and times are set once the draft has a title and is saved.", AssessmentEditorText.ScheduleSaveFirst);
        Assert.Equal("You have no classes yet", AssessmentEditorText.NoClassesTitle);
        Assert.Equal("An administrator assigns classes to teachers in Academic structure.", AssessmentEditorText.NoClassesSubtitle);
        Assert.Equal("CS101 · BSCS 1-A · 1st Semester", AssessmentEditorText.ClassLine("CS101 · BSCS 1-A", "1st Semester"));
        Assert.Equal("Times are in this PC's time zone (UTC+08:00). Leave a time empty for none.", AssessmentEditorText.ScheduleHint(Manila));
        Assert.Equal("Times are in this PC's time zone (UTC). Leave a time empty for none.", AssessmentEditorText.ScheduleHint(TimeZoneInfo.Utc));
    }

    [Theory]
    [InlineData(AssessmentError.NotFound, "That assessment no longer exists, or it is not yours.")]
    [InlineData(AssessmentError.NotDraft, "This assessment is published, so its questions and settings can no longer change.")]
    [InlineData(AssessmentError.Closed, "This assessment is closed, so its classes and times can no longer change.")]
    [InlineData(AssessmentError.AlreadyAdded, "That question is already in this assessment.")]
    [InlineData(AssessmentError.TooMany, "An assessment can hold at most 100 questions.")]
    [InlineData(AssessmentError.Invalid, "That could not be saved.")]
    public void Each_refusal_has_a_plain_reason(AssessmentError error, string expected) =>
        Assert.Equal(expected, AssessmentEditorText.Describe(error));
}
