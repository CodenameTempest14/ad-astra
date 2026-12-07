using System.Globalization;
using AdAstra.Application.Execution;

namespace AdAstra.Application.Assessments;

/// <summary>Why a check or a generation did not complete. A completed check that found failures is not an error: see <see cref="ReferenceCheckResult.IsReady"/>.</summary>
public enum ReferenceSolutionError
{
    /// <summary>No such question, or it is another teacher's (the answer is the same, so ids don't leak).</summary>
    NotFound,

    /// <summary>The question has no reference solution to run.</summary>
    NoSolution,

    /// <summary>The question has no tests (a check), or no test with an empty expected output to fill (a generation without overwrite).</summary>
    NoTests,

    /// <summary>Generation only: at least one run did not succeed or printed too much, so nothing was filled in.</summary>
    RunFailed,

    /// <summary>The question or its tests changed while the runs were going on: nothing was saved, run it again.</summary>
    Changed,

    /// <summary>The caller cancelled: nothing was saved.</summary>
    Cancelled,
}

/// <summary>
/// One test as the reference solution did on it. Teacher-only (the owner sees their own hidden tests anyway), so the
/// program's output is included to help them find the mistake. <see cref="ActualOutput"/> and <see cref="ErrorOutput"/>
/// are cut at <see cref="ReferenceSolutionRules.MaxShownOutput"/> characters.
/// </summary>
public sealed record ReferenceTestRun(int Position, bool IsHidden, TestVerdict Verdict, ExecutionOutcome Outcome, string ActualOutput, string ErrorOutput);

/// <summary>
/// The answer to "does my reference solution pass every test?" (F-TCH-05). When <see cref="Error"/> is null the check ran:
/// <see cref="IsReady"/> says whether the question may now be published. <see cref="CompileOutput"/> is set (and
/// <see cref="Runs"/> empty) when the solution does not build.
/// </summary>
public sealed record ReferenceCheckResult(ReferenceSolutionError? Error, bool IsReady, string? CompileOutput, IReadOnlyList<ReferenceTestRun> Runs)
{
    public static ReferenceCheckResult Refused(ReferenceSolutionError error) => new(error, false, null, []);

    public bool Completed => Error is null;

    public int PassedCount => Runs.Count(r => r.Verdict == TestVerdict.Passed);

    /// <summary>One sentence for the teacher, naming the failing tests by place.</summary>
    public string Summary
    {
        get
        {
            if (Error is { } e) return ReferenceSolutionRules.Describe(e);
            if (CompileOutput is not null) return "The reference solution does not compile, so no test could run. The question is not ready.";
            var notGraded = Runs.Where(r => r.Verdict == TestVerdict.NotGraded).Select(r => r.Position).ToList();
            if (notGraded.Count > 0)
                return $"Ad Astra could not run {Places(notGraded)} (not the solution's fault: check the toolchain and run the check again). Nothing was decided.";
            var failed = Runs.Where(r => r.Verdict == TestVerdict.Failed).Select(r => r.Position).ToList();
            return failed.Count == 0
                ? $"The reference solution passed all {Runs.Count.ToString(CultureInfo.InvariantCulture)} tests. The question is ready."
                : $"The reference solution failed {Places(failed)}. The question is not ready.";
        }
    }

    private static string Places(List<int> positions) =>
        (positions.Count == 1 ? "test " : "tests ") + string.Join(", ", positions.Select(p => p.ToString(CultureInfo.InvariantCulture)));
}

/// <summary>One test the generator ran: whether its expected output was filled in, and if not, why.</summary>
public sealed record GeneratedOutput(int Position, bool IsHidden, bool Filled, ExecutionOutcome Outcome, string ErrorOutput);

/// <summary>
/// The answer to "fill in the expected outputs from my reference solution" (F-TCH-06). All or nothing: when any run failed
/// (<see cref="ReferenceSolutionError.RunFailed"/>), nothing was written and <see cref="Runs"/> says which.
/// </summary>
public sealed record GenerateResult(ReferenceSolutionError? Error, string? CompileOutput, IReadOnlyList<GeneratedOutput> Runs)
{
    public static GenerateResult Refused(ReferenceSolutionError error) => new(error, null, []);

    public bool Succeeded => Error is null;

    public int FilledCount => Runs.Count(r => r.Filled);
}

/// <summary>The limits of a check or a generation (s69 decisions).</summary>
public static class ReferenceSolutionRules
{
    /// <summary>Runs of one check at the same time. The shared executor's own limit still applies on top (D-036), so a check never takes every place.</summary>
    public const int MaxParallelRuns = 4;

    /// <summary>The most characters of a run's output or errors handed back to the screen.</summary>
    public const int MaxShownOutput = 10_000;

    internal static string Describe(ReferenceSolutionError error) => error switch
    {
        ReferenceSolutionError.NotFound => "The question was not found.",
        ReferenceSolutionError.NoSolution => "Write a reference solution first.",
        ReferenceSolutionError.NoTests => "Add at least one test first.",
        ReferenceSolutionError.RunFailed => "The reference solution did not run cleanly on every test, so no expected output was filled in.",
        ReferenceSolutionError.Changed => "The question changed while the check was running. Nothing was saved: run it again.",
        ReferenceSolutionError.Cancelled => "Stopped. Nothing was saved.",
        _ => throw new ArgumentOutOfRangeException(nameof(error), error, "Unknown error."),
    };
}
