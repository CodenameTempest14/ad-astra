using AdAstra.Application.Assessments;
using AdAstra.Domain;
using Xunit;

namespace AdAstra.UnitTests.Application;

/// <summary>
/// P05-UI-03: the words of the teacher's assessment list. Every sentence is built as ONE string (s56/s57 lesson: separate text
/// nodes are drawn differently by Chromium and WebView2). Numbers use the invariant culture; times are stored in UTC and shown
/// in the PC's own time zone.
/// </summary>
[Trait("Category", "Fast")]
public sealed class AssessmentListTextTests
{
    private static readonly TimeZoneInfo Manila = TimeZoneInfo.CreateCustomTimeZone("UTC+8", TimeSpan.FromHours(8), "UTC+8", "UTC+8");

    [Theory]
    [InlineData(0, 0, "0 assessments")]
    [InlineData(1, 1, "1 assessment")]
    [InlineData(6, 6, "6 assessments")]
    [InlineData(2, 6, "2 of 6 assessments")]
    [InlineData(0, 6, "0 of 6 assessments")]
    [InlineData(1200, 1200, "1,200 assessments")]
    public void The_count_says_how_many_and_how_many_are_hidden_by_a_filter(int shown, int total, string expected) =>
        Assert.Equal(expected, AssessmentListText.Count(shown, total));

    [Theory]
    [InlineData("c", "C")]
    [InlineData("cpp", "C++")]
    [InlineData("java", "Java")]
    [InlineData("python", "Python")]
    [InlineData("csharp", "C#")]
    [InlineData("cobol", "cobol")]   // an id the app doesn't know is shown as it is, never hidden
    public void Each_language_has_the_name_people_know(string id, string expected) =>
        Assert.Equal(expected, AssessmentListText.Language(id));

    [Fact]
    public void Languages_are_listed_in_the_order_given_or_none_yet()
    {
        Assert.Equal("Java, Python, C#", AssessmentListText.Languages(["java", "python", "csharp"]));
        Assert.Equal("C++", AssessmentListText.Languages(["cpp"]));
        Assert.Equal("None yet", AssessmentListText.Languages([]));
    }

    [Fact]
    public void Statuses_and_modes_have_plain_names()
    {
        Assert.Equal(["Draft", "Published", "Closed"], Enum.GetValues<AssessmentStatus>().Select(AssessmentListText.Status));
        Assert.Equal(["Practice", "Assignment", "Exam"], Enum.GetValues<AssessmentMode>().Select(AssessmentListText.Mode));
    }

    [Theory]
    [InlineData("10", "10")]
    [InlineData("7.5", "7.5")]
    [InlineData("0.25", "0.25")]
    [InlineData("1000", "1,000")]
    [InlineData("0", "0")]
    public void Points_drop_trailing_zeros_and_group_thousands(string points, string expected) =>
        Assert.Equal(expected, AssessmentListText.Points(decimal.Parse(points, System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    public void The_update_time_is_shown_in_the_pc_time_zone_with_english_month_names()
    {
        var utc = new DateTime(2026, 12, 7, 9, 30, 0, DateTimeKind.Utc);
        Assert.Equal("7 Dec 2026, 17:30", AssessmentListText.Updated(utc, Manila));
        Assert.Equal("7 Dec 2026, 09:30", AssessmentListText.Updated(utc, TimeZoneInfo.Utc));
        // SQLite gives the time back without a kind: it was written as UTC, so it is read as UTC.
        Assert.Equal("7 Dec 2026, 17:30", AssessmentListText.Updated(DateTime.SpecifyKind(utc, DateTimeKind.Unspecified), Manila));
    }

    [Fact]
    public void The_delete_words_name_the_draft_and_say_what_stays()
    {
        Assert.Equal("“Loops lab” was deleted.", AssessmentListText.Deleted("Loops lab"));
        Assert.Equal("Delete this draft?", AssessmentListText.DeleteTitle);
        Assert.Contains("question bank", AssessmentListText.DeleteBody);
    }

    [Theory]
    [InlineData(0, "Draft · Exam · No questions")]
    [InlineData(1, "Draft · Exam · 1 question")]
    [InlineData(3, "Draft · Exam · 3 questions")]
    public void The_dialog_describes_the_draft_in_one_line(int questions, string expected) =>
        Assert.Equal(expected, AssessmentListText.About(new(1, "Loops lab", AssessmentMode.Exam, AssessmentStatus.Draft, questions, 0m, DateTime.UnixEpoch, null, [])));

    [Fact]
    public void Every_refusal_has_its_own_plain_reason()
    {
        Assert.Equal("That assessment no longer exists. The list has been refreshed.", AssessmentListText.Describe(AssessmentError.NotFound));
        Assert.Equal("Only a draft can be deleted. A published assessment is kept for its students' work.", AssessmentListText.Describe(AssessmentError.NotDraft));
        Assert.Equal("That could not be done.", AssessmentListText.Describe(AssessmentError.Invalid));
    }

    [Fact]
    public void The_empty_states_tell_the_teacher_what_to_do()
    {
        Assert.Equal("No assessments yet", AssessmentListText.NoneTitle);
        Assert.Equal("Create your first assessment to see it here. Drafts and published assessments both appear in this list.", AssessmentListText.NoneSubtitle);
        Assert.Equal("No assessments match", AssessmentListText.NoMatchTitle);
        Assert.Equal("Try a different search, or clear the filters.", AssessmentListText.NoMatchSubtitle);
    }
}
