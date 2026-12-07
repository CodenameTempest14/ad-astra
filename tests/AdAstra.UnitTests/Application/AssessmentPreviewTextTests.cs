using AdAstra.Application.Assessments;
using Xunit;

namespace AdAstra.UnitTests.Application;

/// <summary>
/// P05-UI-06: the words of the assessment preview. Every sentence is ONE string (s56/s57 lesson); numbers use the invariant
/// culture, whatever the PC's own settings.
/// </summary>
[Trait("Category", "Fast")]
public sealed class AssessmentPreviewTextTests
{
    [Fact]
    public void The_banner_says_it_is_a_preview_and_that_nothing_runs_or_counts() =>
        Assert.Equal("Preview: this is what a student sees. Run and Submit are off, and nothing here is saved or scored.", AssessmentPreviewText.Banner);

    [Fact]
    public void The_editor_says_why_preview_is_off_with_unsaved_changes() =>
        Assert.Equal("Save your changes first: the preview shows what is saved.", AssessmentPreviewText.SaveFirst);

    [Fact]
    public void The_empty_assessment_says_what_to_do() =>
        Assert.Equal(("Nothing to preview yet", "This assessment has no questions. Add questions in the editor, then preview it again."),
            (AssessmentPreviewText.NoQuestionsTitle, AssessmentPreviewText.NoQuestionsSubtitle));

    [Fact]
    public void The_test_list_words() =>
        Assert.Equal(("No visible tests.", "Not run", "Run on Submit"),
            (AssessmentPreviewText.NoVisibleTests, AssessmentPreviewText.NotRun, AssessmentPreviewText.RunOnSubmit));

    [Theory]
    [InlineData(1, 3, "Question 1 of 3")]
    [InlineData(3, 3, "Question 3 of 3")]
    [InlineData(1, 1, "Question 1 of 1")]
    public void Question_of(int number, int count, string expected) => Assert.Equal(expected, AssessmentPreviewText.QuestionOf(number, count));

    [Theory]
    [InlineData("20", "20 pts")]
    [InlineData("1", "1 pt")]
    [InlineData("12.5", "12.5 pts")]
    [InlineData("0.5", "0.5 pts")]
    [InlineData("10.00", "10 pts")]
    [InlineData("1000", "1,000 pts")]
    public void Points_are_short_and_invariant(string points, string expected) =>
        Assert.Equal(expected, AssessmentPreviewText.Points(decimal.Parse(points, System.Globalization.CultureInfo.InvariantCulture)));

    [Theory]
    [InlineData(1, "Visible test 1")]
    [InlineData(12, "Visible test 12")]
    public void Visible_tests_are_numbered_from_one(int number, string expected) => Assert.Equal(expected, AssessmentPreviewText.VisibleTest(number));

    [Theory]
    [InlineData(1, "1 hidden test")]
    [InlineData(2, "2 hidden tests")]
    [InlineData(10, "10 hidden tests")]
    public void Hidden_tests_are_only_a_count(int count, string expected) => Assert.Equal(expected, AssessmentPreviewText.HiddenTests(count));

    [Fact]
    public void A_sample_lists_the_input_lines_then_an_arrow_and_the_output() =>
        Assert.Equal("3\n4\n→ 7", AssessmentPreviewText.Sample("3\n4\n", "7\n"));

    [Fact]
    public void A_sample_reads_windows_line_ends() =>
        Assert.Equal("3\n4\n→ 7", AssessmentPreviewText.Sample("3\r\n4\r\n", "7\r\n"));

    [Fact]
    public void A_sample_with_no_input_shows_only_the_output() =>
        Assert.Equal("→ hello", AssessmentPreviewText.Sample("", "hello"));

    [Fact]
    public void A_sample_with_no_output_says_so() =>
        Assert.Equal("5\n→ (no output)", AssessmentPreviewText.Sample("5", ""));

    [Fact]
    public void A_sample_shows_at_most_three_input_lines_and_marks_the_rest() =>
        Assert.Equal("1\n2\n…\n→ 10", AssessmentPreviewText.Sample("1\n2\n3\n4\n", "10"));

    [Fact]
    public void A_sample_shows_the_first_output_line_and_marks_the_rest() =>
        Assert.Equal("1\n→ a …", AssessmentPreviewText.Sample("1", "a\nb\nc"));

    [Fact]
    public void A_long_line_is_cut_at_28_characters()
    {
        var sample = AssessmentPreviewText.Sample(new string('x', 40), new string('y', 40));
        Assert.Equal(new string('x', 27) + "…\n→ " + new string('y', 25) + "…", sample);
        Assert.All(sample.Split('\n'), line => Assert.True(line.Length <= 28, line));
    }
}
