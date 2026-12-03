namespace AdAstra.Application.Execution;

/// <summary>How a question turns passed tests into points (D-012). The teacher picks one per question.</summary>
public enum ScoringMode
{
    /// <summary>Points × (weight of the passed tests ÷ weight of all tests).</summary>
    PartialCredit,
    /// <summary>All the points when every test passed, otherwise none.</summary>
    AllOrNothing,
}

/// <summary>What one test run proved (P03-14).</summary>
public enum TestVerdict
{
    /// <summary>The program succeeded and its output matched.</summary>
    Passed,
    /// <summary>The student's program failed this test (wrong output, crash, timeout, compile error, ...).</summary>
    Failed,
    /// <summary>Ad Astra itself failed (<see cref="ExecutionOutcome.InternalError"/>): nothing was proven about the student's program, so the test must be run again.</summary>
    NotGraded,
}

/// <summary>The verdict on one test case: how much it weighs and whether the program passed it.
/// <paramref name="NotGraded"/> marks a test that could not be graded because of an application error; it is left out of the score.</summary>
public sealed record TestCaseOutcome(decimal Weight, bool Passed, bool NotGraded = false)
{
    /// <summary>Builds the outcome from a <see cref="TestVerdict"/>.</summary>
    public static TestCaseOutcome From(decimal weight, TestVerdict verdict)
        => new(weight, verdict == TestVerdict.Passed, verdict == TestVerdict.NotGraded);
}

/// <summary>What a question earned. <see cref="Earned"/> is rounded to two decimals (halves go up).
/// When <see cref="NotGradedCount"/> is above zero the score covers only the graded tests and is <b>provisional</b> (<see cref="IsComplete"/> is false): run the missing tests again.</summary>
public sealed record QuestionScore(decimal Earned, decimal Possible, int PassedCount, int TotalCount, int NotGradedCount = 0)
{
    /// <summary>True when every test was graded, so the score is final.</summary>
    public bool IsComplete => NotGradedCount == 0;
}

/// <summary>
/// Scoring (P03-13, D-012): pure arithmetic, no I/O. Attempt penalties (F-TCH-11) are not part of it; they await approval.
/// Decimal arithmetic, so 0.1 + 0.2 weights add up exactly and a teacher sees the number they expect.
/// </summary>
public static class ScoreCalculator
{
    /// <summary>Passed, failed, or not graded. An <see cref="ExecutionOutcome.InternalError"/> is Ad Astra's fault, so it is never a failure of the student.</summary>
    public static TestVerdict Verdict(ExecutionResult result, string expectedOutput, ComparisonPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Outcome.IsApplicationError()) return TestVerdict.NotGraded;
        return Passed(result, expectedOutput, policy) ? TestVerdict.Passed : TestVerdict.Failed;
    }

    /// <summary>A test passes only when the run <b>succeeded</b> (exit code 0, no crash, no limit hit) <b>and</b> the output matches under the test's own policy.
    /// A program that prints the right answer and then crashes does not pass.</summary>
    public static bool Passed(ExecutionResult result, string expectedOutput, ComparisonPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(result);
        return result.Outcome == ExecutionOutcome.Success && OutputComparer.AreEqual(policy, expectedOutput, result.StdOut);
    }

    /// <summary>The score for one question.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Points are negative, a weight is zero or negative, or the mode is unknown.</exception>
    /// <remarks>Tests marked <see cref="TestCaseOutcome.NotGraded"/> are excluded and make the score provisional (P03-14). No tests means nothing was proven, so the score is zero (never the full points, and no division by zero).</remarks>
    public static QuestionScore Calculate(decimal points, ScoringMode mode, IReadOnlyList<TestCaseOutcome> tests)
    {
        ArgumentNullException.ThrowIfNull(tests);
        if (points < 0) throw new ArgumentOutOfRangeException(nameof(points), points, "A question cannot be worth negative points.");
        if (!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown scoring mode.");
        foreach (var t in tests)
            if (t.Weight <= 0) throw new ArgumentOutOfRangeException(nameof(tests), t.Weight, "A test weight must be above zero.");

        var graded = tests.Where(t => !t.NotGraded).ToList();     // an application error is left out, not counted as a failure
        var total = graded.Sum(t => t.Weight);
        var passedWeight = graded.Where(t => t.Passed).Sum(t => t.Weight);
        var passedCount = graded.Count(t => t.Passed);

        decimal earned;
        if (graded.Count == 0) earned = 0m;
        else if (mode == ScoringMode.AllOrNothing) earned = passedCount == graded.Count ? points : 0m;
        else earned = points * passedWeight / total;

        return new QuestionScore(Math.Round(earned, 2, MidpointRounding.AwayFromZero), points, passedCount, tests.Count, tests.Count - graded.Count);
    }
}
