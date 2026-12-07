using AdAstra.Application.Assessments;
using AdAstra.Application.Execution;
using AdAstra.Domain;
using Xunit;

namespace AdAstra.UnitTests.Application;

/// <summary>
/// P05-UI-05: the words of the question editor. Every sentence is ONE string (s56/s57 lesson); numbers use the invariant
/// culture, whatever the PC's own settings.
/// </summary>
[Trait("Category", "Fast")]
public sealed class QuestionEditorTextTests
{
    [Theory]
    [InlineData(QuestionDifficulty.Easy, "Easy")]
    [InlineData(QuestionDifficulty.Medium, "Medium")]
    [InlineData(QuestionDifficulty.Hard, "Hard")]
    public void Each_difficulty_has_a_name(QuestionDifficulty difficulty, string expected) =>
        Assert.Equal(expected, QuestionEditorText.Difficulty(difficulty));

    [Theory]
    [InlineData(ScoringMode.PartialCredit, "Partial credit")]
    [InlineData(ScoringMode.AllOrNothing, "All or nothing")]
    public void Each_scoring_mode_has_a_name(ScoringMode mode, string expected) => Assert.Equal(expected, QuestionEditorText.Scoring(mode));

    [Theory]
    [InlineData(ScoringMode.PartialCredit, "Partial credit: the points are shared out by the weight of the tests that pass.")]
    [InlineData(ScoringMode.AllOrNothing, "All or nothing: the full points only when every test passes, otherwise none.")]
    public void Each_scoring_mode_says_what_it_means_in_one_sentence(ScoringMode mode, string expected) =>
        Assert.Equal(expected, QuestionEditorText.ScoringHint(mode));

    [Theory]
    [InlineData(ComparisonKind.Exact, "Exact match")]
    [InlineData(ComparisonKind.IgnoreTrailingWhitespace, "Ignore trailing whitespace")]
    [InlineData(ComparisonKind.NumericTolerance, "Numeric tolerance")]
    public void Each_comparison_has_a_name(ComparisonKind kind, string expected) => Assert.Equal(expected, QuestionEditorText.Comparison(kind));

    [Theory]
    [InlineData(ComparisonKind.Exact, "Every character must be the same, including spaces and line endings.")]
    [InlineData(ComparisonKind.IgnoreTrailingWhitespace, "Spaces at the end of a line and blank lines at the end are ignored.")]
    [InlineData(ComparisonKind.NumericTolerance, "Numbers match when they are within the tolerance below; other words must match.")]
    public void Each_comparison_says_what_it_ignores(ComparisonKind kind, string expected) => Assert.Equal(expected, QuestionEditorText.ComparisonHint(kind));

    [Theory]
    [InlineData(0, "0 / 20,000 characters")]
    [InlineData(312, "312 / 20,000 characters")]
    [InlineData(20000, "20,000 / 20,000 characters")]
    public void The_statement_counter_uses_thousands_separators(int count, string expected) =>
        Assert.Equal(expected, QuestionEditorText.Characters(count, QuestionRules.MaxStatementLength));

    [Fact]
    public void The_counter_ignores_the_PCs_own_number_format()
    {
        var before = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            Assert.Equal("1,500 / 20,000 characters", QuestionEditorText.Characters(1500, QuestionRules.MaxStatementLength));
            Assert.Equal("2.5", QuestionEditorText.Weight(2.5m));
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = before;
        }
    }

    [Theory]
    [InlineData("1", "1")]
    [InlineData("2.50", "2.5")]
    [InlineData("0.25", "0.25")]
    [InlineData("1000", "1000")]
    public void Weights_drop_trailing_zeros(string weight, string expected) =>
        Assert.Equal(expected, QuestionEditorText.Weight(decimal.Parse(weight, System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    public void The_test_summary_counts_visible_and_hidden_tests()
    {
        Assert.Equal("No tests yet", QuestionEditorText.TestSummary([]));
        Assert.Equal("1 test · 1 visible, 0 hidden", QuestionEditorText.TestSummary([Test(1, hidden: false)]));
        Assert.Equal("4 tests · 2 visible, 2 hidden",
            QuestionEditorText.TestSummary([Test(1, false), Test(2, false), Test(3, true), Test(4, true)]));
    }

    [Fact]
    public void The_total_weight_is_one_sentence() =>
        Assert.Equal("Total weight: 6.5", QuestionEditorText.TotalWeight([Test(1, false, 1m), Test(2, true, 5.5m)]));

    [Theory]
    [InlineData("", "(empty)")]
    [InlineData("3 4", "3 4")]
    [InlineData("3\n4", "3 ↵ 4")]
    [InlineData("3\r\n4\r\n", "3 ↵ 4 ↵")]
    [InlineData("abcdefghijklmnopqrstuvwxyzabcdefghijklmnopqrstuvwxyz", "abcdefghijklmnopqrstuvwxyzabcdefghijklm…")]
    public void A_cell_shows_line_breaks_as_arrows_and_cuts_long_text(string text, string expected) =>
        Assert.Equal(expected, QuestionEditorText.Cell(text));

    [Fact]
    public void Visibility_is_said_in_words_not_colour_alone()
    {
        Assert.Equal("Visible", QuestionEditorText.Visibility(hidden: false));
        Assert.Equal("Hidden", QuestionEditorText.Visibility(hidden: true));
    }

    [Theory]
    [InlineData(true, 3, "Ready")]
    [InlineData(false, 3, "Not checked")]
    [InlineData(false, 0, "No tests")]
    [InlineData(true, 0, "No tests")]
    public void The_readiness_badge_says_what_is_missing(bool ready, int tests, string expected) =>
        Assert.Equal(expected, QuestionEditorText.Readiness(ready, tests));

    [Fact]
    public void The_test_dialog_is_named_after_its_test()
    {
        Assert.Equal("Add a test case", QuestionEditorText.TestDialogTitle(null));
        Assert.Equal("Edit test 3", QuestionEditorText.TestDialogTitle(3));
    }

    [Fact]
    public void Test_changes_name_the_test_and_say_the_check_must_run_again()
    {
        Assert.Equal("Test 3 added. Run the check again before publishing.", QuestionEditorText.TestAdded(3));
        Assert.Equal("Test 2 saved. Run the check again before publishing.", QuestionEditorText.TestSaved(2));
        Assert.Equal("Test 1 deleted. Run the check again before publishing.", QuestionEditorText.TestDeleted(1));
    }

    [Fact]
    public void A_shared_question_names_its_owner_and_what_is_left_out() =>
        Assert.Equal("This question belongs to Ana Cruz and is shared with you. You can read it but not change it; its reference solution and hidden tests are not shown.",
            QuestionEditorText.SharedNotice("Ana Cruz"));

    [Theory]
    [InlineData(QuestionError.Invalid, "Nothing was saved. Fix the fields marked in red.")]
    [InlineData(QuestionError.NotFound, "The question was not found. It may have been deleted.")]
    [InlineData(QuestionError.InUse, "An assessment uses this question, so it cannot be deleted.")]
    public void Each_question_refusal_has_words(QuestionError error, string expected) => Assert.Equal(expected, QuestionEditorText.Describe(error));

    [Theory]
    [InlineData(TestCaseError.Invalid, "The test was not saved. Fix the fields marked in red.")]
    [InlineData(TestCaseError.NotFound, "The test was not found. It may have been deleted.")]
    [InlineData(TestCaseError.TooMany, "A question can have at most 200 tests.")]
    public void Each_test_refusal_has_words(TestCaseError error, string expected) => Assert.Equal(expected, QuestionEditorText.Describe(error));

    [Fact]
    public void A_generation_says_how_many_outputs_were_filled_in()
    {
        Assert.Equal("Filled in 3 expected outputs from the reference solution. Run the check to mark the question ready.",
            QuestionEditorText.Generated(new GenerateResult(null, null, [Gen(1, true), Gen(2, true), Gen(3, true)])));
        Assert.Equal("Filled in 1 expected output from the reference solution. Run the check to mark the question ready.",
            QuestionEditorText.Generated(new GenerateResult(null, null, [Gen(1, true)])));
    }

    [Fact]
    public void A_refused_generation_says_why()
    {
        Assert.Equal("Every test already has an expected output, so nothing was filled in.",
            QuestionEditorText.Generated(GenerateResult.Refused(ReferenceSolutionError.NoTests)));
        Assert.Equal("The reference solution does not compile, so nothing was filled in.",
            QuestionEditorText.Generated(new GenerateResult(ReferenceSolutionError.RunFailed, "error: x", [])));
        Assert.Equal("The reference solution did not run cleanly on test 2, so nothing was filled in.",
            QuestionEditorText.Generated(new GenerateResult(ReferenceSolutionError.RunFailed, null, [Gen(1, false, ExecutionOutcome.Success), Gen(2, false, ExecutionOutcome.RuntimeError)])));
        Assert.Equal("Write a reference solution first.", QuestionEditorText.Generated(GenerateResult.Refused(ReferenceSolutionError.NoSolution)));
    }

    [Theory]
    [InlineData(2, true, TestVerdict.Failed, ExecutionOutcome.Success, "41\n", "Test 2 (hidden): wrong output; it printed 41.")]
    [InlineData(1, false, TestVerdict.Failed, ExecutionOutcome.Success, "", "Test 1: wrong output; it printed (empty).")]
    [InlineData(3, false, TestVerdict.Failed, ExecutionOutcome.TimedOut, "", "Test 3: it ran out of time.")]
    [InlineData(4, false, TestVerdict.Failed, ExecutionOutcome.RuntimeError, "", "Test 4: it stopped with an error.")]
    [InlineData(5, false, TestVerdict.Failed, ExecutionOutcome.OutputLimitExceeded, "", "Test 5: it printed too much.")]
    [InlineData(6, false, TestVerdict.NotGraded, ExecutionOutcome.InternalError, "", "Test 6: Ad Astra could not run it.")]
    public void A_failed_run_says_what_went_wrong_in_one_sentence(int position, bool hidden, TestVerdict verdict, ExecutionOutcome outcome, string printed, string expected) =>
        Assert.Equal(expected, QuestionEditorText.FailedRun(new ReferenceTestRun(position, hidden, verdict, outcome, printed, "")));

    private static TestCaseView Test(int position, bool hidden, decimal weight = 1m) =>
        new(position, position, "1", "1", hidden, ComparisonKind.Exact, 0, 0, weight, "");

    private static GeneratedOutput Gen(int position, bool filled, ExecutionOutcome outcome = ExecutionOutcome.Success) =>
        new(position, false, filled, outcome, "");
}
