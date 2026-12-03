using AdAstra.Application.Execution;
using Xunit;

namespace AdAstra.UnitTests.Execution;

/// <summary>P03-13 / D-012: score = weight of passed tests ÷ total weight × question points; a teacher may switch to all-or-nothing.</summary>
public class ScoreCalculatorTests
{
    private static TestCaseOutcome T(decimal weight, bool passed) => new(weight, passed);
    private static TestCaseOutcome N(decimal weight) => new(weight, false, NotGraded: true);

    // ---- Partial credit: weight passed / total weight x points ----

    [Fact]
    [Trait("Category", "Fast")]
    public void Partial_credit_is_the_passed_weight_over_the_total_weight_times_the_points()
    {
        var s = ScoreCalculator.Calculate(10m, ScoringMode.PartialCredit, [T(1, true), T(1, false), T(2, true)]);

        Assert.Equal(7.5m, s.Earned);          // (1 + 2) / 4 x 10
        Assert.Equal(10m, s.Possible);
        Assert.Equal(2, s.PassedCount);
        Assert.Equal(3, s.TotalCount);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void Weights_matter_not_the_number_of_tests()
    {
        // One heavy test passed, three light ones failed: 6 of 9 weight, not 1 of 4 tests.
        var s = ScoreCalculator.Calculate(9m, ScoringMode.PartialCredit, [T(6, true), T(1, false), T(1, false), T(1, false)]);

        Assert.Equal(6m, s.Earned);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void Every_test_passed_earns_the_full_points_and_none_passed_earns_zero()
    {
        Assert.Equal(5m, ScoreCalculator.Calculate(5m, ScoringMode.PartialCredit, [T(1, true), T(3, true)]).Earned);
        Assert.Equal(0m, ScoreCalculator.Calculate(5m, ScoringMode.PartialCredit, [T(1, false), T(3, false)]).Earned);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void A_score_is_rounded_to_two_decimals_with_halves_going_up()
    {
        Assert.Equal(3.33m, ScoreCalculator.Calculate(10m, ScoringMode.PartialCredit, [T(1, true), T(1, false), T(1, false)]).Earned);   // 3.333...
        Assert.Equal(6.67m, ScoreCalculator.Calculate(10m, ScoringMode.PartialCredit, [T(1, true), T(1, true), T(1, false)]).Earned);    // 6.666...
        Assert.Equal(0.13m, ScoreCalculator.Calculate(1m, ScoringMode.PartialCredit, [T(1, true), T(7, false)]).Earned);                 // 0.125 -> up
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void Fractional_weights_and_points_work()
    {
        var s = ScoreCalculator.Calculate(2.5m, ScoringMode.PartialCredit, [T(0.5m, true), T(1.5m, false)]);

        Assert.Equal(0.63m, s.Earned);         // 0.25 x 2.5 = 0.625 -> 0.63
    }

    // ---- All-or-nothing ----

    [Fact]
    [Trait("Category", "Fast")]
    public void All_or_nothing_gives_the_full_points_only_when_every_test_passed()
    {
        Assert.Equal(10m, ScoreCalculator.Calculate(10m, ScoringMode.AllOrNothing, [T(1, true), T(2, true)]).Earned);
        Assert.Equal(0m, ScoreCalculator.Calculate(10m, ScoringMode.AllOrNothing, [T(1, true), T(2, false)]).Earned);   // 1 of 3 weight earns nothing
        Assert.Equal(0m, ScoreCalculator.Calculate(10m, ScoringMode.AllOrNothing, [T(9, true), T(1, false)]).Earned);   // not even 90 %
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void The_counts_are_the_same_in_both_modes()
    {
        var tests = new[] { T(1, true), T(2, false) };

        Assert.Equal(1, ScoreCalculator.Calculate(4m, ScoringMode.AllOrNothing, tests).PassedCount);
        Assert.Equal(2, ScoreCalculator.Calculate(4m, ScoringMode.AllOrNothing, tests).TotalCount);
    }

    // ---- Edges: nothing to divide by, and bad input ----

    [Theory]
    [Trait("Category", "Fast")]
    [InlineData(ScoringMode.PartialCredit)]
    [InlineData(ScoringMode.AllOrNothing)]
    public void A_question_with_no_tests_earns_zero_never_full_points_and_never_divides_by_zero(ScoringMode mode)
    {
        var s = ScoreCalculator.Calculate(10m, mode, []);

        Assert.Equal(0m, s.Earned);
        Assert.Equal(10m, s.Possible);
        Assert.Equal(0, s.TotalCount);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void A_question_worth_zero_points_earns_zero()
        => Assert.Equal(0m, ScoreCalculator.Calculate(0m, ScoringMode.PartialCredit, [T(1, true)]).Earned);

    [Theory]
    [Trait("Category", "Fast")]
    [InlineData(0)]
    [InlineData(-1)]
    public void A_test_weight_must_be_above_zero(int weight)
        => Assert.Throws<ArgumentOutOfRangeException>(() => ScoreCalculator.Calculate(10m, ScoringMode.PartialCredit, [T(1, true), T(weight, true)]));

    [Fact]
    [Trait("Category", "Fast")]
    public void Negative_points_and_an_unknown_mode_and_null_tests_are_refused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ScoreCalculator.Calculate(-1m, ScoringMode.PartialCredit, [T(1, true)]));
        Assert.Throws<ArgumentOutOfRangeException>(() => ScoreCalculator.Calculate(1m, (ScoringMode)99, [T(1, true)]));
        Assert.Throws<ArgumentNullException>(() => ScoreCalculator.Calculate(1m, ScoringMode.PartialCredit, null!));
    }

    // ---- Judging one test: the run must have succeeded AND the output must match ----

    private static ExecutionResult Run(ExecutionOutcome outcome, string stdout = "42\n")
        => new(outcome, "", stdout, "", outcome == ExecutionOutcome.Success ? 0 : 1, TimeSpan.Zero, TimeSpan.Zero);

    [Fact]
    [Trait("Category", "Fast")]
    public void A_test_passes_when_the_run_succeeded_and_the_output_matches()
        => Assert.True(ScoreCalculator.Passed(Run(ExecutionOutcome.Success), "42\n", ComparisonPolicy.Exact));

    [Fact]
    [Trait("Category", "Fast")]
    public void A_test_fails_when_the_output_differs()
        => Assert.False(ScoreCalculator.Passed(Run(ExecutionOutcome.Success, "41\n"), "42\n", ComparisonPolicy.Exact));

    [Theory]
    [Trait("Category", "Fast")]
    [InlineData(ExecutionOutcome.RuntimeError)]
    [InlineData(ExecutionOutcome.CompileError)]
    [InlineData(ExecutionOutcome.TimedOut)]
    [InlineData(ExecutionOutcome.OutputLimitExceeded)]
    [InlineData(ExecutionOutcome.Cancelled)]
    public void A_test_fails_when_the_run_did_not_succeed_even_if_the_output_happens_to_match(ExecutionOutcome outcome)
        => Assert.False(ScoreCalculator.Passed(Run(outcome, "42\n"), "42\n", ComparisonPolicy.Exact));      // e.g. printed the answer, then crashed

    [Fact]
    [Trait("Category", "Fast")]
    public void The_tests_own_policy_decides_how_the_output_is_compared()
    {
        var run = Run(ExecutionOutcome.Success, "3.1400001\n");

        Assert.False(ScoreCalculator.Passed(run, "3.14\n", ComparisonPolicy.Exact));
        Assert.True(ScoreCalculator.Passed(run, "3.14\n", ComparisonPolicy.NumericTolerance(0.001)));
    }

    // ---- P03-14: Ad Astra's own failure is not the student's failure ----

    [Fact]
    [Trait("Category", "Fast")]
    public void An_internal_error_run_is_not_graded_even_if_the_output_happens_to_match()
        => Assert.Equal(TestVerdict.NotGraded, ScoreCalculator.Verdict(Run(ExecutionOutcome.InternalError, "42\n"), "42\n", ComparisonPolicy.Exact));

    [Theory]
    [Trait("Category", "Fast")]
    [InlineData(ExecutionOutcome.RuntimeError)]
    [InlineData(ExecutionOutcome.CompileError)]
    [InlineData(ExecutionOutcome.TimedOut)]
    [InlineData(ExecutionOutcome.OutputLimitExceeded)]
    [InlineData(ExecutionOutcome.Cancelled)]
    public void Every_student_side_ending_is_graded_as_failed_never_as_not_graded(ExecutionOutcome outcome)
        => Assert.Equal(TestVerdict.Failed, ScoreCalculator.Verdict(Run(outcome, "42\n"), "42\n", ComparisonPolicy.Exact));

    [Fact]
    [Trait("Category", "Fast")]
    public void A_clean_run_is_passed_or_failed_by_its_output()
    {
        Assert.Equal(TestVerdict.Passed, ScoreCalculator.Verdict(Run(ExecutionOutcome.Success, "42\n"), "42\n", ComparisonPolicy.Exact));
        Assert.Equal(TestVerdict.Failed, ScoreCalculator.Verdict(Run(ExecutionOutcome.Success, "41\n"), "42\n", ComparisonPolicy.Exact));
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void A_not_graded_test_is_left_out_of_the_score_and_the_score_is_marked_incomplete()
    {
        // 3 equal tests: one passed, one failed, one not graded -> 1 of the 2 graded tests = 5 of 10, but not final.
        var s = ScoreCalculator.Calculate(10m, ScoringMode.PartialCredit, [T(1, true), T(1, false), N(1)]);

        Assert.Equal(5m, s.Earned);
        Assert.Equal(1, s.NotGradedCount);
        Assert.Equal(3, s.TotalCount);
        Assert.False(s.IsComplete);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void A_score_with_every_test_graded_is_complete()
        => Assert.True(ScoreCalculator.Calculate(10m, ScoringMode.PartialCredit, [T(1, true), T(1, false)]).IsComplete);

    [Fact]
    [Trait("Category", "Fast")]
    public void Nothing_graded_at_all_earns_zero_and_is_incomplete()
    {
        var s = ScoreCalculator.Calculate(10m, ScoringMode.PartialCredit, [N(1), N(2)]);

        Assert.Equal(0m, s.Earned);
        Assert.False(s.IsComplete);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void All_or_nothing_ignores_not_graded_tests_but_a_failed_graded_test_still_costs_everything()
    {
        Assert.Equal(0m, ScoreCalculator.Calculate(10m, ScoringMode.AllOrNothing, [T(1, true), T(1, false), N(1)]).Earned);
        var provisional = ScoreCalculator.Calculate(10m, ScoringMode.AllOrNothing, [T(1, true), T(1, true), N(1)]);
        Assert.Equal(10m, provisional.Earned);          // provisional: the last test may still fail on retry
        Assert.False(provisional.IsComplete);
    }
}
