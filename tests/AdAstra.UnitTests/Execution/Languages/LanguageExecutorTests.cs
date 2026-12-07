using AdAstra.Application;
using AdAstra.Application.Execution;
using AdAstra.Application.Toolchains;
using AdAstra.Execution.Languages;
using AdAstra.Execution.Running;
using Xunit;

namespace AdAstra.UnitTests.Execution.Languages;

/// <summary>
/// The shared pipeline behind every language (P03-07 onwards): write the source, build if the language needs it, run, and
/// turn what the process runner reported into one <see cref="ExecutionResult"/>. A fake runner and a fake language are used
/// here, so these tests need no compiler and run in milliseconds; the real languages are in the integration tests.
/// </summary>
public sealed class LanguageExecutorTests : IDisposable
{
    private readonly string _runsRoot = Path.Combine(Path.GetTempPath(), "adastra-tests-exec-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_runsRoot)) Directory.Delete(_runsRoot, recursive: true); }

    private static readonly ExecutionLimits Limits = new(TimeSpan.FromSeconds(7), TimeSpan.FromSeconds(3), 1234, 99_000_000);

    private sealed class ScriptedRunner(params Func<ProcessSpec, ProcessRunResult>[] script) : IUntrustedProcessRunner
    {
        public List<ProcessSpec> Calls { get; } = [];
        public Task<ProcessRunResult> RunAsync(ProcessSpec spec, CancellationToken ct = default)
        {
            Calls.Add(spec);
            return Task.FromResult(script[Calls.Count - 1](spec));
        }
    }

    private sealed class FakeAdapter(bool compiles) : ILanguageAdapter
    {
        public string Language => "fake";
        public LanguagePlan CreatePlan(ExecutionRequest request, string toolchainPath) => new(
            "code.txt",
            compiles ? new BuildStep(toolchainPath, ["build"]) : null,
            new BuildStep(toolchainPath, ["run"]));
    }

    private sealed class FakeToolchains(bool found = true) : IToolchainService
    {
        public int Detections { get; private set; }
        public Task<IReadOnlyList<ToolchainStatus>> DetectAllAsync(CancellationToken ct = default)
        {
            Detections++;
            IReadOnlyList<ToolchainStatus> list =
            [
                found ? new("fake", "Fake", true, @"C:\tools\fake.exe", "1.0", null)
                      : new("fake", "Fake", false, null, null, new UserFacingProblem("Fake cannot be used.", "not installed", "install it")),
            ];
            return Task.FromResult(list);
        }
    }

    private LanguageExecutor Executor(ScriptedRunner runner, bool compiles = false, bool toolchainFound = true, FakeToolchains? toolchains = null)
        => new(toolchains ?? new FakeToolchains(toolchainFound), runner, [new FakeAdapter(compiles)], _runsRoot, TimeSpan.Zero);

    private static ExecutionRequest Request(string language = "fake", string source = "print 1", string stdin = "in") => new(language, source, stdin, Limits);

    private static ProcessRunResult Ended(int exit, string stdout = "", string stderr = "") =>
        new(ProcessEnd.Exited, exit, stdout, stderr, TimeSpan.FromMilliseconds(40));

    private static ProcessRunResult EndedBy(ProcessEnd end) => new(end, null, "partial", "", TimeSpan.FromMilliseconds(40));

    // s26 decision 4 (owner: recommended option): C, C++ and Java print CRLF on Windows, Python and C# print LF. The executor
    // turns CRLF into LF once, so a correct program is not marked wrong by the platform. A lone CR is the program's own text.
    [Fact]
    [Trait("Category", "Fast")]
    public async Task Windows_line_endings_in_every_text_field_become_LF_and_a_lone_CR_stays()
    {
        var build = new ScriptedRunner(_ => Ended(1, "build\r\nfailed\r\n", ""));
        var c = await Executor(build, compiles: true).ExecuteAsync(Request(), TestContext.Current.CancellationToken);
        Assert.Equal("build\nfailed\n", c.CompileOutput);                        // compile messages too

        var run = new ScriptedRunner(_ => Ended(0, "a\r\nb\rc\r\n", "w\r\nx"));
        var r = await Executor(run).ExecuteAsync(Request(), TestContext.Current.CancellationToken);
        Assert.Equal("a\nb\rc\n", r.StdOut);
        Assert.Equal("w\nx", r.StdErr);

        var stopped = new ScriptedRunner(_ => new(ProcessEnd.TimedOut, null, "p\r\nq", "e\r\n", TimeSpan.FromMilliseconds(40)));
        var t = await Executor(stopped).ExecuteAsync(Request(), TestContext.Current.CancellationToken);
        Assert.Equal("p\nq", t.StdOut);                                          // partial output of a stopped run too
        Assert.Equal("e\n", t.StdErr);
    }

    // s21 carry, wired in s69: the app starts detection at start-up so the first teacher's check does not wait seconds for it,
    // and the first run reuses that answer instead of probing the five tools again.
    [Fact]
    [Trait("Category", "Fast")]
    public async Task Detection_started_at_start_up_is_the_one_every_run_uses()
    {
        var toolchains = new FakeToolchains();
        var executor = Executor(new ScriptedRunner(_ => Ended(0)), toolchains: toolchains);

        var found = await executor.DetectToolchainsAsync();
        await executor.ExecuteAsync(Request(), TestContext.Current.CancellationToken);
        await executor.DetectToolchainsAsync();

        Assert.Equal("fake", Assert.Single(found).Language);
        Assert.Equal(1, toolchains.Detections);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task A_program_that_exits_with_zero_is_a_success_and_its_output_is_passed_on()
    {
        var runner = new ScriptedRunner(_ => Ended(0, "hello\n", "warn"));

        var r = await Executor(runner).ExecuteAsync(Request(), TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.Success, r.Outcome);
        Assert.Equal("hello\n", r.StdOut);
        Assert.Equal("warn", r.StdErr);
        Assert.Equal(0, r.ExitCode);
        Assert.Equal(TimeSpan.FromMilliseconds(40), r.RunDuration);
        Assert.Equal(TimeSpan.Zero, r.CompileDuration);
        Assert.Single(runner.Calls);                    // an interpreted language has no build step
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task The_source_is_written_to_the_run_folder_and_stdin_and_limits_reach_the_runner()
    {
        string? written = null;
        var runner = new ScriptedRunner(spec =>
        {
            written = File.ReadAllText(Path.Combine(spec.WorkingDirectory, "code.txt"));
            return Ended(0);
        });

        await Executor(runner).ExecuteAsync(Request(source: "héllo ✓", stdin: "typed"), TestContext.Current.CancellationToken);

        Assert.Equal("héllo ✓", written);
        var spec = Assert.Single(runner.Calls);
        Assert.Equal(@"C:\tools\fake.exe", spec.FileName);
        Assert.Equal(["run"], spec.Arguments);
        Assert.Equal("typed", spec.StandardInput);
        Assert.Equal(TimeSpan.FromSeconds(3), spec.Timeout);
        Assert.Equal(99_000_000, spec.MaxMemoryBytes);
        Assert.Equal(1234, spec.MaxOutputBytes);
        Assert.StartsWith(_runsRoot, spec.WorkingDirectory);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task The_run_folder_is_deleted_afterwards()
    {
        var runner = new ScriptedRunner(_ => Ended(0));

        await Executor(runner).ExecuteAsync(Request(), TestContext.Current.CancellationToken);

        Assert.Empty(Directory.EnumerateDirectories(_runsRoot));
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task A_failed_build_is_a_compile_error_and_the_program_is_not_started()
    {
        var runner = new ScriptedRunner(_ => new(ProcessEnd.Exited, 1, "out-line\n", "code.txt:1: error", TimeSpan.FromMilliseconds(90)));

        var r = await Executor(runner, compiles: true).ExecuteAsync(Request(), TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.CompileError, r.Outcome);
        Assert.Contains("code.txt:1: error", r.CompileOutput);
        Assert.Equal(TimeSpan.FromMilliseconds(90), r.CompileDuration);
        Assert.Null(r.ExitCode);
        Assert.Equal("", r.StdOut);
        Assert.Single(runner.Calls);                    // only the build was run
        Assert.Equal(["build"], runner.Calls[0].Arguments);
        Assert.Equal(TimeSpan.FromSeconds(7), runner.Calls[0].Timeout);   // the compile limit, not the run limit
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task A_clean_build_is_followed_by_the_run_and_both_durations_are_reported()
    {
        var runner = new ScriptedRunner(_ => Ended(0, "", "note"), _ => Ended(0, "42"));

        var r = await Executor(runner, compiles: true).ExecuteAsync(Request(), TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.Success, r.Outcome);
        Assert.Equal("42", r.StdOut);
        Assert.Equal("note", r.CompileOutput);          // warnings from a clean build are still shown
        Assert.Equal(2, runner.Calls.Count);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task A_non_zero_exit_code_is_a_runtime_error()
    {
        var runner = new ScriptedRunner(_ => Ended(3, "partial", "Traceback"));

        var r = await Executor(runner).ExecuteAsync(Request(), TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.RuntimeError, r.Outcome);
        Assert.Equal(3, r.ExitCode);
        Assert.Equal("partial", r.StdOut);
        Assert.Equal("Traceback", r.StdErr);
    }

    [Theory]
    [Trait("Category", "Fast")]
    [InlineData(ProcessEnd.TimedOut, ExecutionOutcome.TimedOut)]
    [InlineData(ProcessEnd.OutputLimitExceeded, ExecutionOutcome.OutputLimitExceeded)]
    [InlineData(ProcessEnd.Cancelled, ExecutionOutcome.Cancelled)]
    public async Task How_the_run_was_stopped_maps_to_the_outcome(ProcessEnd end, ExecutionOutcome expected)
    {
        var runner = new ScriptedRunner(_ => EndedBy(end));

        var r = await Executor(runner).ExecuteAsync(Request(), TestContext.Current.CancellationToken);

        Assert.Equal(expected, r.Outcome);
        Assert.Null(r.ExitCode);
        Assert.Equal("partial", r.StdOut);              // what was captured before the stop is kept
    }

    [Theory]
    [Trait("Category", "Fast")]
    [InlineData(ProcessEnd.TimedOut, ExecutionOutcome.TimedOut)]
    [InlineData(ProcessEnd.Cancelled, ExecutionOutcome.Cancelled)]
    public async Task A_build_that_is_stopped_ends_the_whole_run_the_same_way(ProcessEnd end, ExecutionOutcome expected)
    {
        var runner = new ScriptedRunner(_ => EndedBy(end));

        var r = await Executor(runner, compiles: true).ExecuteAsync(Request(), TestContext.Current.CancellationToken);

        Assert.Equal(expected, r.Outcome);
        Assert.Single(runner.Calls);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task A_program_that_cannot_be_started_is_an_application_error_not_the_students()
    {
        var runner = new ScriptedRunner(_ => ProcessRunResult.NotStarted(@"C:\tools\fake.exe: not found"));

        var r = await Executor(runner).ExecuteAsync(Request(), TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.InternalError, r.Outcome);
        Assert.True(r.Outcome.IsApplicationError());
        Assert.Contains("not found", r.InternalMessage);
        Assert.Equal("", r.StdErr);
    }

    // s31 /security-review finding 1: Windows refuses to start a student's main.exe whose static data is bigger than the memory
    // cap (ERROR_COMMITMENT_LIMIT, measured in CMatrixTests). That is the student's program, so it must not become NotGraded.
    private static ProcessRunResult RefusedForMemory() => ProcessRunResult.NotStarted("The paging file is too small for this operation to complete.", 1455);

    [Fact]
    [Trait("Category", "Fast")]
    public async Task A_built_program_refused_for_needing_more_memory_than_the_cap_is_the_students_runtime_error()
    {
        var runner = new ScriptedRunner(_ => Ended(0), _ => RefusedForMemory());
        var executor = new LanguageExecutor(new FakeToolchains(), runner, [new RelativeRunAdapter()], _runsRoot, TimeSpan.Zero);

        var r = await executor.ExecuteAsync(Request(), TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.RuntimeError, r.Outcome);
        Assert.False(r.Outcome.IsApplicationError());
        Assert.Contains("memory", r.StdErr);
        Assert.Null(r.ExitCode);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task A_toolchain_program_refused_for_memory_stays_an_application_error()
    {
        // The run step starts Ad Astra's own runtime by full path (java, python, dotnet): the cap is ours to get right.
        var r = await Executor(new ScriptedRunner(_ => RefusedForMemory())).ExecuteAsync(Request(), TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.InternalError, r.Outcome);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task A_built_program_that_cannot_be_started_for_another_reason_stays_an_application_error()
    {
        // e.g. an antivirus removed main.exe between build and run: not something the student's code decides.
        var runner = new ScriptedRunner(_ => Ended(0), _ => ProcessRunResult.NotStarted("The system cannot find the file specified.", 2));
        var executor = new LanguageExecutor(new FakeToolchains(), runner, [new RelativeRunAdapter()], _runsRoot, TimeSpan.Zero);

        var r = await executor.ExecuteAsync(Request(), TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.InternalError, r.Outcome);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task A_missing_toolchain_is_an_application_error_and_nothing_is_started()
    {
        var runner = new ScriptedRunner();

        var r = await Executor(runner, toolchainFound: false).ExecuteAsync(Request(), TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.InternalError, r.Outcome);
        Assert.Contains("not installed", r.InternalMessage);
        Assert.Empty(runner.Calls);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task A_language_with_no_adapter_is_an_application_error()
    {
        var r = await Executor(new ScriptedRunner()).ExecuteAsync(Request(language: "cobol"), TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.InternalError, r.Outcome);
        Assert.Contains("cobol", r.InternalMessage);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task An_unexpected_exception_becomes_an_application_error_and_never_escapes()
    {
        var runner = new ScriptedRunner(_ => throw new InvalidOperationException("boom"));

        var r = await Executor(runner).ExecuteAsync(Request(), TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.InternalError, r.Outcome);
        Assert.Contains("boom", r.InternalMessage);
        Assert.Empty(Directory.EnumerateDirectories(_runsRoot));        // the folder is cleaned even then
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task A_token_cancelled_before_the_start_starts_nothing()
    {
        var runner = new ScriptedRunner();
        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();

        var r = await Executor(runner).ExecuteAsync(Request(), cancel.Token);

        Assert.Equal(ExecutionOutcome.Cancelled, r.Outcome);
        Assert.Empty(runner.Calls);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task Toolchains_are_detected_once_not_for_every_run()
    {
        var toolchains = new FakeToolchains();
        var runner = new ScriptedRunner(_ => Ended(0), _ => Ended(0));
        var executor = Executor(runner, toolchains: toolchains);

        await executor.ExecuteAsync(Request(), TestContext.Current.CancellationToken);
        await executor.ExecuteAsync(Request(), TestContext.Current.CancellationToken);

        Assert.Equal(1, toolchains.Detections);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task A_relative_program_name_is_resolved_inside_the_run_folder()
    {
        var runner = new ScriptedRunner(_ => Ended(0), _ => Ended(0));
        var executor = new LanguageExecutor(new FakeToolchains(), runner, [new RelativeRunAdapter()], _runsRoot, TimeSpan.Zero);

        await executor.ExecuteAsync(Request(), TestContext.Current.CancellationToken);

        Assert.Equal(@"C:\tools\fake.exe", runner.Calls[0].FileName);                      // a full path stays as it is
        Assert.Equal(Path.Combine(runner.Calls[1].WorkingDirectory, "built.exe"), runner.Calls[1].FileName);
    }

    private sealed class RelativeRunAdapter : ILanguageAdapter
    {
        public string Language => "fake";
        public LanguagePlan CreatePlan(ExecutionRequest request, string toolchainPath)
            => new("code.txt", new BuildStep(toolchainPath, ["build"]), new BuildStep("built.exe", []));
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task Extra_files_of_the_plan_are_in_the_run_folder_before_the_build_starts()
    {
        string? seen = null;
        var runner = new ScriptedRunner(spec => { seen = File.ReadAllText(Path.Combine(spec.WorkingDirectory, "helper.c")); return Ended(0); }, _ => Ended(0));
        var executor = new LanguageExecutor(new FakeToolchains(), runner, [new ExtraFileAdapter()], _runsRoot, TimeSpan.Zero);

        await executor.ExecuteAsync(Request(), TestContext.Current.CancellationToken);

        Assert.Equal("/* helper */", seen);
    }

    /// <summary>s25 (C#): the compiler needs the run folder's path (-pathmap), which exists only after the plan is made.</summary>
    [Fact]
    [Trait("Category", "Fast")]
    public async Task The_run_folder_placeholder_in_step_arguments_becomes_the_run_folders_full_path()
    {
        // The raw TEMP variable is often an 8.3 short path (C:\Users\MJBUTA~1\...); Path.GetTempPath() already expands it,
        // so start from TEMP to prove a short root still gives a long run folder (RunWorkspace's Path.GetFullPath expands it;
        // a configured data folder could be short).
        var shortRoot = Path.Combine(Environment.GetEnvironmentVariable("TEMP") ?? Path.GetTempPath(), "adastra-tests-short-" + Guid.NewGuid().ToString("N"));
        var runner = new ScriptedRunner(_ => Ended(0), _ => Ended(0));
        var executor = new LanguageExecutor(new FakeToolchains(), runner, [new PlaceholderAdapter()], shortRoot, TimeSpan.Zero);
        try
        {
            await executor.ExecuteAsync(Request(), TestContext.Current.CancellationToken);
        }
        finally
        {
            if (Directory.Exists(shortRoot)) Directory.Delete(shortRoot, recursive: true);
        }

        var folder = runner.Calls[0].WorkingDirectory;
        Assert.Equal(["-pathmap:" + folder + "=.", "plain"], runner.Calls[0].Arguments);
        Assert.Equal([folder + @"\x"], runner.Calls[1].Arguments);
        Assert.DoesNotContain("~", folder);                         // long form: the compiler compares against long paths
    }

    private sealed class PlaceholderAdapter : ILanguageAdapter
    {
        public string Language => "fake";
        public LanguagePlan CreatePlan(ExecutionRequest request, string toolchainPath)
            => new("code.txt", new BuildStep(toolchainPath, ["-pathmap:" + LanguagePlan.RunFolder + "=.", "plain"]),
                new BuildStep(toolchainPath, [LanguagePlan.RunFolder + @"\x"]));
    }

    private sealed class ExtraFileAdapter : ILanguageAdapter
    {
        public string Language => "fake";
        public LanguagePlan CreatePlan(ExecutionRequest request, string toolchainPath)
            => new("code.txt", new BuildStep(toolchainPath, ["build"]), new BuildStep("built.exe", []))
            {
                ExtraFiles = new Dictionary<string, string> { ["helper.c"] = "/* helper */" },
            };
    }
}
