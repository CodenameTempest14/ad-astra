using AdAstra.Application.Execution;
using AdAstra.Application.Settings;
using AdAstra.Execution.Languages;
using AdAstra.Execution.Running;
using AdAstra.Execution.Toolchains;
using Xunit;

namespace AdAstra.IntegrationTests.Execution;

/// <summary>
/// P03-07: the Python adapter against the real interpreter on this PC, through the whole pipeline (real toolchain detection,
/// real Job Object runner). The matrix from the Phase 3 checklist: valid program, syntax error, runtime error, right and
/// wrong output, empty and multi-line output, stdin, infinite loop, excessive output, cancellation + cleanup.
/// </summary>
[Trait("Category", "Integration")]
public sealed class PythonMatrixTests : IDisposable
{
    private readonly string _runsRoot = Path.Combine(Path.GetTempPath(), "adastra-it-python-" + Guid.NewGuid().ToString("N"));
    private readonly LanguageExecutor _executor;

    public PythonMatrixTests()
    {
        var toolchains = new ToolchainService(new PathExecutableLocator(), new SystemProcessRunner(), new AppSettings());
        _executor = new LanguageExecutor(toolchains, new UntrustedProcessRunner(), [new PythonAdapter()], _runsRoot);
    }

    public void Dispose() { if (Directory.Exists(_runsRoot)) Directory.Delete(_runsRoot, recursive: true); }

    private static readonly ExecutionLimits Limits = new(TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(3), 20_000, 512L * 1024 * 1024);

    private Task<ExecutionResult> Run(string code, string stdin = "", ExecutionLimits? limits = null, CancellationToken ct = default)
        => _executor.ExecuteAsync(new ExecutionRequest("python", code, stdin, limits ?? Limits), ct);

    private static string Lf(string s) => s.Replace("\r\n", "\n");

    private void AssertRunFolderDeleted() => Assert.Empty(Directory.Exists(_runsRoot) ? Directory.EnumerateDirectories(_runsRoot) : []);

    [Fact]
    public async Task A_valid_program_succeeds()
    {
        var r = await Run("print('hello')", ct: TestContext.Current.CancellationToken);

        Assert.True(r.Outcome == ExecutionOutcome.Success, $"{r.Outcome}: {r.InternalMessage} {r.StdErr}");
        Assert.Equal("hello\n", Lf(r.StdOut));
        Assert.Equal(0, r.ExitCode);
        AssertRunFolderDeleted();
    }

    [Fact]
    public async Task A_syntax_error_is_a_compile_error_with_the_python_message_and_the_program_never_runs()
    {
        var r = await Run("print('before')\nif True print('x')\n", ct: TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.CompileError, r.Outcome);
        Assert.Contains("SyntaxError", r.CompileOutput);
        Assert.Contains("main.py", r.CompileOutput);
        Assert.Equal("", r.StdOut);                       // 'before' must not be printed: the program was not run
        Assert.Null(r.ExitCode);
    }

    [Fact]
    public async Task A_runtime_error_keeps_the_traceback_and_the_exit_code()
    {
        var r = await Run("print('partial')\nprint(1 / 0)\n", ct: TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.RuntimeError, r.Outcome);
        Assert.Equal(1, r.ExitCode);
        Assert.Equal("partial\n", Lf(r.StdOut));
        Assert.Contains("ZeroDivisionError", r.StdErr);
    }

    [Fact]
    public async Task A_chosen_exit_code_is_reported()
    {
        var r = await Run("import sys\nsys.exit(3)", ct: TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.RuntimeError, r.Outcome);
        Assert.Equal(3, r.ExitCode);
    }

    [Fact]
    public async Task Wrong_output_is_still_a_success_of_the_run_the_comparison_happens_later()
    {
        var r = await Run("print(2 + 2)", ct: TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.Success, r.Outcome);
        Assert.NotEqual("5\n", Lf(r.StdOut));
        Assert.Equal("4\n", Lf(r.StdOut));
    }

    [Fact]
    public async Task Empty_output_is_an_empty_string()
    {
        var r = await Run("pass", ct: TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.Success, r.Outcome);
        Assert.Equal("", r.StdOut);
    }

    [Fact]
    public async Task Multi_line_output_is_kept_in_order()
    {
        var r = await Run("for i in range(3):\n    print('line', i)\n", ct: TestContext.Current.CancellationToken);

        Assert.Equal("line 0\nline 1\nline 2\n", Lf(r.StdOut));
    }

    [Fact]
    public async Task Standard_input_reaches_the_program_and_non_ascii_text_survives_both_ways()
    {
        var r = await Run("name = input()\nnumber = int(input())\nprint(name.upper(), number * 2)\n", "héllo ✓\n21\n", ct: TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.Success, r.Outcome);
        Assert.Equal("HÉLLO ✓ 42\n", Lf(r.StdOut));
    }

    [Fact]
    public async Task A_non_ascii_source_file_is_read_as_utf8()
    {
        var r = await Run("print('naïve → ✓')", ct: TestContext.Current.CancellationToken);

        Assert.Equal("naïve → ✓\n", Lf(r.StdOut));
    }

    [Fact]
    public async Task An_infinite_loop_is_stopped_at_the_run_timeout()
    {
        var limits = Limits with { RunTimeout = TimeSpan.FromSeconds(1) };

        var r = await Run("while True:\n    pass\n", limits: limits, ct: TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.TimedOut, r.Outcome);
        AssertRunFolderDeleted();
    }

    [Fact]
    public async Task Excessive_output_is_stopped_and_cut_at_the_cap()
    {
        var r = await Run("while True:\n    print('x' * 1000)\n", ct: TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.OutputLimitExceeded, r.Outcome);
        Assert.True(r.StdOut.Length <= 20_000);
        AssertRunFolderDeleted();
    }

    [Fact]
    public async Task Cancelling_stops_a_sleeping_program_and_the_run_folder_is_cleaned()
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        var limits = Limits with { RunTimeout = TimeSpan.FromSeconds(60) };

        var r = await Run("import time\ntime.sleep(30)\n", limits: limits, ct: cancel.Token)
            .WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.Cancelled, r.Outcome);
        AssertRunFolderDeleted();
    }

    [Fact]
    public async Task A_program_cannot_see_the_environment_variables_of_the_host_that_python_ignores_in_isolated_mode()
    {
        // -I ignores PYTHON* variables: PYTHONSTARTUP would otherwise run arbitrary code before the student's program.
        var r = await Run("import sys\nprint(sys.flags.isolated, sys.flags.utf8_mode)", ct: TestContext.Current.CancellationToken);

        Assert.Equal("1 1\n", Lf(r.StdOut));
    }
}
