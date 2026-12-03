namespace AdAstra.Application.Execution;

/// <summary>How a question turns passed tests into points (D-012). The teacher picks one per question.</summary>
public enum ScoringMode
{
    /// <summary>Points × (weight of the passed tests ÷ weight of all tests).</summary>
    PartialCredit,
    /// <summary>All the points when every test passed, otherwise none.</summary>
    AllOrNothing,
}

/// <summary>The verdict on one test case: how much it weighs and whether the program passed it.</summary>
public sealed record TestCaseOutcome(decimal Weight, bool Passed);

/// <summary>What a question earned. <see cref="Earned"/> is rounded to two decimals (halves go up).</summary>
public sealed record QuestionScore(decimal Earned, decimal Possible, int PassedCount, int TotalCount);

/// <summary>
/// Scoring (P03-13, D-012): pure arithmetic, no I/O. Attempt penalties (F-TCH-11) are not part of it; they await approval.
/// Decimal arithmetic, so 0.1 + 0.2 weights add up exactly and a teacher sees the number they expect.
/// </summary>
public static class ScoreCalculator
{
    /// <summary>A test passes only when the run <b>succeeded</b> (exit code 0, no crash, no limit hit) <b>and</b> the output matches under the test's own policy.
    /// A program that prints the right answer and then crashes does not pass.</summary>
    public static bool Passed(ExecutionResult result, string expectedOutput, ComparisonPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(result);
        return result.Outcome == ExecutionOutcome.Success && OutputComparer.AreEqual(policy, expectedOutput, result.StdOut);
    }

    /// <summary>The score for one question.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Points are negative, a weight is zero or negative, or the mode is unknown.</exception>
    /// <remarks>No tests means nothing was proven, so the score is zero (never the full points, and no division by zero).</remarks>
    public static QuestionScore Calculate(decimal points, ScoringMode mode, IReadOnlyList<TestCaseOutcome> tests)
    {
        ArgumentNullException.ThrowIfNull(tests);
        if (points < 0) throw new ArgumentOutOfRangeException(nameof(points), points, "A question cannot be worth negative points.");
        if (!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown scoring mode.");
        foreach (var t in tests)
            if (t.Weight <= 0) throw new ArgumentOutOfRangeException(nameof(tests), t.Weight, "A test weight must be above zero.");

        var total = tests.Sum(t => t.Weight);
        var passedWeight = tests.Where(t => t.Passed).Sum(t => t.Weight);
        var passedCount = tests.Count(t => t.Passed);

        decimal earned;
        if (tests.Count == 0) earned = 0m;
        else if (mode == ScoringMode.AllOrNothing) earned = passedCount == tests.Count ? points : 0m;
        else earned = points * passedWeight / total;

        return new QuestionScore(Math.Round(earned, 2, MidpointRounding.AwayFromZero), points, passedCount, tests.Count);
    }
}
