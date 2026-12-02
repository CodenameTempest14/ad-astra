namespace AdAstra.Application.Execution;

// The adapter contract (MASTER-PLAN §9.2, P03-01). Everything the rest of the app knows about running student code is here:
// what goes in (ExecutionRequest), what comes out (ExecutionResult), and one entry point (ICodeExecutor).
// No UI code and no database code: the engine can be tested alone.

/// <summary>How a run ended. Everything except <see cref="InternalError"/> is about the student's program; InternalError is Ad Astra's own failure (P03-14).</summary>
public enum ExecutionOutcome
{
    /// <summary>Built (if needed) and ran to the end with exit code 0.</summary>
    Success,
    /// <summary>The compiler rejected the code (or Python could not parse it). Diagnostics are in <see cref="ExecutionResult.CompileOutput"/>.</summary>
    CompileError,
    /// <summary>The program started but ended with a non-zero exit code or crashed.</summary>
    RuntimeError,
    /// <summary>The compile step or the run went past its wall-clock limit and the whole process tree was killed.</summary>
    TimedOut,
    /// <summary>The program wrote more than <see cref="ExecutionLimits.MaxOutputBytes"/> and was stopped.</summary>
    OutputLimitExceeded,
    /// <summary>The caller cancelled; the process tree was killed.</summary>
    Cancelled,
    /// <summary>Not the student's fault: missing toolchain, temp folder problem, unexpected exception. Never shown to a student as their error.</summary>
    InternalError,
}

public static class ExecutionOutcomeExtensions
{
    /// <summary>True only for <see cref="ExecutionOutcome.InternalError"/>: the failure belongs to Ad Astra, not to the student's program.</summary>
    public static bool IsApplicationError(this ExecutionOutcome outcome) => outcome == ExecutionOutcome.InternalError;
}

/// <summary>The limits for one run. Per-language values come from the assessment settings later (F-PLT-01); these defaults are for tests and first use.</summary>
/// <param name="CompileTimeout">Wall-clock limit for the build step (Java and C# compile slowly on first use).</param>
/// <param name="RunTimeout">Wall-clock limit for the program itself.</param>
/// <param name="MaxOutputBytes">Cap on standard output and standard error together (one shared byte budget, P03-05).</param>
/// <param name="MaxMemoryBytes">Per-process memory cap enforced through the Windows Job Object.</param>
public sealed record ExecutionLimits(TimeSpan CompileTimeout, TimeSpan RunTimeout, int MaxOutputBytes, long MaxMemoryBytes)
{
    public static ExecutionLimits Default { get; } = new(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(5), 1024 * 1024, 512L * 1024 * 1024);
}

/// <summary>What to run. <paramref name="Language"/> is the stable id from <c>ToolchainStatus</c>: "c", "cpp", "java", "python" or "csharp".</summary>
public sealed record ExecutionRequest(string Language, string SourceCode, string StandardInput, ExecutionLimits Limits);

/// <summary>What happened, in one normalised shape whatever the language.</summary>
/// <param name="Outcome">How the run ended.</param>
/// <param name="CompileOutput">Compiler messages (empty for Python, or when the build was clean).</param>
/// <param name="StdOut">What the program printed (cut at the output cap).</param>
/// <param name="StdErr">What the program wrote to standard error (cut at the output cap).</param>
/// <param name="ExitCode">The program's exit code; null when it never ran or was killed.</param>
/// <param name="CompileDuration">Time spent building; zero for interpreted languages.</param>
/// <param name="RunDuration">Time the program ran; zero when it never ran.</param>
/// <param name="InternalMessage">Only for <see cref="ExecutionOutcome.InternalError"/>: a description for the log. May contain paths, so it must not reach a student.</param>
public sealed record ExecutionResult(
    ExecutionOutcome Outcome,
    string CompileOutput,
    string StdOut,
    string StdErr,
    int? ExitCode,
    TimeSpan CompileDuration,
    TimeSpan RunDuration,
    string? InternalMessage = null)
{
    /// <summary>An application failure. The student-facing fields stay empty on purpose; the detail goes in <see cref="InternalMessage"/> for the log.</summary>
    public static ExecutionResult Internal(string message)
        => new(ExecutionOutcome.InternalError, "", "", "", null, TimeSpan.Zero, TimeSpan.Zero, message);
}

/// <summary>The one door into the engine: runs a request end to end (write files, build, run, collect, clean up) and never throws for a student's mistake.</summary>
public interface ICodeExecutor
{
    Task<ExecutionResult> ExecuteAsync(ExecutionRequest request, CancellationToken ct = default);
}
