using AdAstra.Application.Execution;
using AdAstra.Application.Toolchains;
using AdAstra.Execution.Running;

namespace AdAstra.Execution.Languages;

/// <summary>
/// The engine's one door (<see cref="ICodeExecutor"/>), shared by all five languages: new run folder → write the source →
/// build (if the adapter has a build step) → run → one normalised <see cref="ExecutionResult"/> → delete the folder.
/// A student's mistake is an outcome, never an exception; anything that is Ad Astra's own fault is
/// <see cref="ExecutionOutcome.InternalError"/> (P03-14).
/// </summary>
public sealed class LanguageExecutor : ICodeExecutor
{
    private readonly IUntrustedProcessRunner _runner;
    private readonly Dictionary<string, ILanguageAdapter> _adapters;
    private readonly string _runsRoot;
    private readonly TimeSpan? _cleanupRetryDelay;
    private readonly Lazy<Task<IReadOnlyList<ToolchainStatus>>> _toolchains;

    public LanguageExecutor(IToolchainService toolchains, IUntrustedProcessRunner runner, IEnumerable<ILanguageAdapter> adapters,
        string runsRoot, TimeSpan? cleanupRetryDelay = null)
    {
        _runner = runner;
        _adapters = adapters.ToDictionary(a => a.Language, StringComparer.Ordinal);
        _runsRoot = runsRoot;
        _cleanupRetryDelay = cleanupRetryDelay;
        // Detected once, at the first run: probing five tools takes seconds. The Toolchain page tells people to restart
        // Ad Astra after fixing an install, so a stale answer cannot outlive a restart. CancellationToken.None on purpose:
        // one caller's cancel must not poison the cached answer for everyone else (each probe has its own 10 s timeout).
        _toolchains = new(() => toolchains.DetectAllAsync(CancellationToken.None));
    }

    /// <summary>
    /// Starts toolchain detection now instead of at the first run (the app calls it at start-up, s21 carry) and returns what
    /// was found. Detection happens once: this and every later run share the same answer. Never throws for a missing tool.
    /// </summary>
    public Task<IReadOnlyList<ToolchainStatus>> DetectToolchainsAsync() => _toolchains.Value;

    public async Task<ExecutionResult> ExecuteAsync(ExecutionRequest request, CancellationToken ct = default)
    {
        try
        {
            return await ExecuteCoreAsync(request, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return Cancelled(TimeSpan.Zero, TimeSpan.Zero);
        }
        catch (Exception ex)
        {
            return ExecutionResult.Internal($"Unexpected failure while running {request.Language}: {ex}");
        }
    }

    private async Task<ExecutionResult> ExecuteCoreAsync(ExecutionRequest request, CancellationToken ct)
    {
        if (ct.IsCancellationRequested) return Cancelled(TimeSpan.Zero, TimeSpan.Zero);

        if (!_adapters.TryGetValue(request.Language, out var adapter))
            return ExecutionResult.Internal($"No language adapter for '{request.Language}'.");

        var status = (await _toolchains.Value).FirstOrDefault(s => s.Language == request.Language);
        if (status is not { Found: true, Path: { } toolPath })
            return ExecutionResult.Internal($"Toolchain for '{request.Language}' is not usable: {status?.Problem?.Why ?? "not detected"}");

        var plan = adapter.CreatePlan(request, toolPath);
        var limits = request.Limits;
        using var workspace = RunWorkspace.Create(_runsRoot, _cleanupRetryDelay);
        // Already in long form (no 8.3 short names such as MJBUTA~1): RunWorkspace uses Path.GetFullPath, which expands
        // them on Windows. The C# compiler compares its -pathmap against long paths (s25).
        var folder = workspace.Folder;
        // UTF-8 without a byte-order mark: compilers and Python read it the same way.
        await File.WriteAllTextAsync(Path.Combine(folder, plan.SourceFileName), request.SourceCode, new System.Text.UTF8Encoding(false), ct);
        foreach (var (name, text) in plan.ExtraFiles)
            await File.WriteAllTextAsync(Path.Combine(folder, name), text, new System.Text.UTF8Encoding(false), ct);

        var compileOutput = "";
        var compileTime = TimeSpan.Zero;
        if (plan.Compile is { } build)
        {
            var built = await _runner.RunAsync(
                new ProcessSpec(InFolder(folder, build.FileName), Fill(build.Arguments, folder), folder, "", limits.CompileTimeout, limits.MaxMemoryBytes, limits.MaxOutputBytes), ct);
            compileTime = built.Duration;
            compileOutput = Lf(built.StdOut + built.StdErr);

            switch (built.End)
            {
                case ProcessEnd.CouldNotStart: return StartFailure(built);
                case ProcessEnd.TimedOut: return Stopped(ExecutionOutcome.TimedOut, compileOutput, compileTime, TimeSpan.Zero);
                case ProcessEnd.Cancelled: return Cancelled(compileTime, TimeSpan.Zero, compileOutput);
                // Output past the cap during a build still means the build did not produce a program: the student's code, not ours.
                case ProcessEnd.OutputLimitExceeded: return new(ExecutionOutcome.CompileError, compileOutput, "", "", null, compileTime, TimeSpan.Zero);
                case ProcessEnd.Exited when built.ExitCode != 0:
                    return new(ExecutionOutcome.CompileError, compileOutput, "", "", null, compileTime, TimeSpan.Zero);
            }
        }

        var ran = await _runner.RunAsync(
            new ProcessSpec(InFolder(folder, plan.Run.FileName), Fill(plan.Run.Arguments, folder), folder, request.StandardInput, limits.RunTimeout, limits.MaxMemoryBytes, limits.MaxOutputBytes), ct);

        return ran.End switch
        {
            ProcessEnd.CouldNotStart when RefusedForMemory(plan.Run, ran) => new(ExecutionOutcome.RuntimeError, compileOutput, "",
                "The program needs more memory than its limit allows, so Windows did not start it (for example a very large array).",
                null, compileTime, TimeSpan.Zero),
            ProcessEnd.CouldNotStart => StartFailure(ran),
            ProcessEnd.Exited => new(ran.ExitCode == 0 ? ExecutionOutcome.Success : ExecutionOutcome.RuntimeError,
                compileOutput, Lf(ran.StdOut), Lf(ran.StdErr), ran.ExitCode, compileTime, ran.Duration),
            ProcessEnd.TimedOut => Stopped(ExecutionOutcome.TimedOut, compileOutput, compileTime, ran.Duration, ran),
            ProcessEnd.OutputLimitExceeded => Stopped(ExecutionOutcome.OutputLimitExceeded, compileOutput, compileTime, ran.Duration, ran),
            ProcessEnd.Cancelled => Stopped(ExecutionOutcome.Cancelled, compileOutput, compileTime, ran.Duration, ran),
            _ => ExecutionResult.Internal($"Unknown process end {ran.End}."),
        };
    }

    // A step may name a program the build just made ("main.exe"): a relative name lives in the run folder; a full path is kept.
    private static string InFolder(string folder, string fileName) => Path.Combine(folder, fileName);

    // LanguagePlan.RunFolder in an argument becomes the run folder (the plan is made before the folder exists).
    private static string[] Fill(IReadOnlyList<string> arguments, string folder)
        => [.. arguments.Select(a => a.Replace(LanguagePlan.RunFolder, folder, StringComparison.Ordinal))];

    // s31 (/security-review finding 1): a program the build made from the student's code (a relative name: C, C++ main.exe) that the
    // job refuses because its static data is bigger than the memory cap is the student's error. Left as InternalError it was
    // NotGraded, i.e. left out of the score, which a student could trigger on purpose. Every other start failure stays ours:
    // a full-path run program is Ad Astra's runtime (java, python, dotnet), and other codes (file gone, antivirus) are not the code's doing.
    private static bool RefusedForMemory(BuildStep run, ProcessRunResult r)
        => r.StartErrorCode == Win32.ERROR_COMMITMENT_LIMIT && !Path.IsPathFullyQualified(run.FileName);

    private static ExecutionResult StartFailure(ProcessRunResult r)
        => ExecutionResult.Internal($"Could not start the program: {r.StartError}");

    private static ExecutionResult Cancelled(TimeSpan compile, TimeSpan run, string compileOutput = "")
        => new(ExecutionOutcome.Cancelled, compileOutput, "", "", null, compile, run);

    private static ExecutionResult Stopped(ExecutionOutcome outcome, string compileOutput, TimeSpan compile, TimeSpan run, ProcessRunResult? ran = null)
        => new(outcome, compileOutput, Lf(ran?.StdOut ?? ""), Lf(ran?.StdErr ?? ""), null, compile, run);

    // C, C++ and Java print CRLF on Windows; Python and C# print LF. Normalised once, here, so every later consumer (the comparer,
    // the student's output panel) sees the same text whatever the language (s26 decision 4). A lone CR is left alone.
    private static string Lf(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);
}
