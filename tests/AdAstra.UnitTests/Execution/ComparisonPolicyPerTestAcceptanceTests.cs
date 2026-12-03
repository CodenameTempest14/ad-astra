using AdAstra.Application.Execution;
using Xunit;

namespace AdAstra.UnitTests.Execution;

/// <summary>
/// P03-F02, acceptance for F-TCH-07 "Output comparison policy per test (exact / ignore trailing whitespace / numeric tolerance),
/// shown clearly" (FEATURES.md), at engine level: each test case of one question carries its own policy, and each policy has a
/// plain sentence for the teacher. The details of each policy are in OutputComparerTests; the teacher screen is P05.
/// </summary>
public class ComparisonPolicyPerTestAcceptanceTests
{
    private sealed record TestCase(string Expected, ComparisonPolicy Policy, decimal Weight);

    private static ExecutionResult Printed(string stdout) => new(ExecutionOutcome.Success, "", stdout, "", 0, TimeSpan.Zero, TimeSpan.Zero);

    [Fact]
    [Trait("Category", "Fast")]
    public void Each_test_of_a_question_is_judged_by_its_own_policy()
    {
        // One question, three tests, each with a different policy. The student's program prints the same text for all three
        // (a trailing space, and pi to 5 places).
        TestCase[] tests =
        [
            new("3.14159\n", ComparisonPolicy.Exact, 1),
            new("3.14159\n", ComparisonPolicy.IgnoreTrailingWhitespace, 1),
            new("3.14\n", ComparisonPolicy.NumericTolerance(0.01), 2),
        ];
        var run = Printed("3.14159 \n");

        var verdicts = tests.Select(t => ScoreCalculator.Verdict(run, t.Expected, t.Policy)).ToArray();

        Assert.Equal([TestVerdict.Failed, TestVerdict.Passed, TestVerdict.Passed], verdicts);
        var score = ScoreCalculator.Calculate(10m, ScoringMode.PartialCredit,
            [.. tests.Zip(verdicts, (t, v) => TestCaseOutcome.From(t.Weight, v))]);
        Assert.Equal(7.5m, score.Earned);   // weight 3 of 4 passed
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void The_same_output_and_expected_text_can_pass_under_one_policy_and_fail_under_another()
    {
        var run = Printed("Total: 10.004\r\n");

        Assert.Equal(TestVerdict.Failed, ScoreCalculator.Verdict(run, "Total: 10\n", ComparisonPolicy.Exact));
        Assert.Equal(TestVerdict.Failed, ScoreCalculator.Verdict(run, "Total: 10\n", ComparisonPolicy.IgnoreTrailingWhitespace));
        Assert.Equal(TestVerdict.Passed, ScoreCalculator.Verdict(run, "Total: 10\n", ComparisonPolicy.NumericTolerance(0.01)));
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void Every_policy_is_shown_as_a_plain_sentence_that_names_the_rule()
    {
        var exact = ComparisonPolicy.Exact.Describe();
        var trailing = ComparisonPolicy.IgnoreTrailingWhitespace.Describe();
        var numeric = ComparisonPolicy.NumericTolerance(0.01, 0.001).Describe();

        Assert.StartsWith("Exact:", exact, StringComparison.Ordinal);
        Assert.StartsWith("Ignore trailing whitespace:", trailing, StringComparison.Ordinal);
        Assert.StartsWith("Numeric tolerance:", numeric, StringComparison.Ordinal);
        Assert.Contains("0.01", numeric, StringComparison.Ordinal);       // the teacher sees the actual tolerance, not just the kind
        Assert.Contains("0.1 %", numeric, StringComparison.Ordinal);
        Assert.Equal(3, new[] { exact, trailing, numeric }.Distinct().Count());
    }
}
