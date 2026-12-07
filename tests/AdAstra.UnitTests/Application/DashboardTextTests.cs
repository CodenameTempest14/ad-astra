using AdAstra.Application.Dashboard;
using AdAstra.Domain;
using Xunit;

namespace AdAstra.UnitTests.Application;

/// <summary>
/// P05-UI-02: the words of the teacher dashboard. Every sentence is built as ONE string (s56/s57 lesson: separate text nodes
/// are drawn differently by Chromium and WebView2). Times are stored in UTC and shown in the PC's own time zone.
/// </summary>
[Trait("Category", "Fast")]
public sealed class DashboardTextTests
{
    private static readonly TimeZoneInfo Manila = TimeZoneInfo.CreateCustomTimeZone("UTC+8", TimeSpan.FromHours(8), "UTC+8", "UTC+8");

    private static DashboardWindow Window(WindowState state, DateTime? opens, DateTime? closes) =>
        new(1, "Loops lab", AssessmentMode.Exam, 2, "CS101 BSCS 1-A", opens, closes, state);

    [Fact]
    public void The_greeting_is_one_sentence_with_the_name() =>
        Assert.Equal("Welcome back, Sample Teacher", DashboardText.Greeting("Sample Teacher"));

    [Theory]
    [InlineData(0, 0, "No assessments yet.")]
    [InlineData(1, 0, "Assessments: 1 draft, 0 published.")]
    [InlineData(2, 3, "Assessments: 2 drafts, 3 published.")]
    [InlineData(0, 1, "Assessments: 0 drafts, 1 published.")]
    public void The_assessment_sentence_counts_drafts_and_published(int drafts, int published, string expected) =>
        Assert.Equal(expected, DashboardText.Assessments(drafts, published));

    [Theory]
    [InlineData(0, "No students yet")]
    [InlineData(1, "1 student")]
    [InlineData(34, "34 students")]
    [InlineData(1200, "1,200 students")]
    public void Students_are_counted_in_words(int count, string expected) =>
        Assert.Equal(expected, DashboardText.Students(count));

    [Fact]
    public void States_and_modes_have_plain_names()
    {
        Assert.Equal(("Open now", "Upcoming"), (DashboardText.State(WindowState.Running), DashboardText.State(WindowState.Upcoming)));
        Assert.Equal(["Practice", "Assignment", "Exam"], new[] { AssessmentMode.Practice, AssessmentMode.Assignment, AssessmentMode.Exam }.Select(DashboardText.Mode));
    }

    [Fact]
    public void An_open_window_says_when_it_closes_in_local_time()
    {
        var w = Window(WindowState.Running, null, new DateTime(2026, 12, 7, 9, 0, 0, DateTimeKind.Utc));
        Assert.Equal("Closes 7 Dec 2026, 17:00", DashboardText.When(w, Manila));
    }

    [Fact]
    public void A_time_read_back_from_sqlite_without_a_kind_is_taken_as_utc()
    {
        var w = Window(WindowState.Running, null, new DateTime(2026, 12, 7, 9, 0, 0, DateTimeKind.Unspecified));
        Assert.Equal("Closes 7 Dec 2026, 17:00", DashboardText.When(w, Manila));
    }

    [Fact]
    public void An_open_window_without_a_closing_time_says_so() =>
        Assert.Equal("No closing time", DashboardText.When(Window(WindowState.Running, null, null), Manila));

    [Fact]
    public void An_upcoming_window_says_when_it_opens_and_the_date_crosses_midnight_in_local_time()
    {
        var w = Window(WindowState.Upcoming, new DateTime(2026, 12, 8, 23, 30, 0, DateTimeKind.Utc), null);
        Assert.Equal("Opens 9 Dec 2026, 07:30", DashboardText.When(w, Manila));
    }
}
