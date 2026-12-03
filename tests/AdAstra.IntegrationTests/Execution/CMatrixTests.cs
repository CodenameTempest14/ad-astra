using AdAstra.Application.Execution;
using AdAstra.Application.Settings;
using AdAstra.Execution.Languages;
using AdAstra.Execution.Running;
using AdAstra.Execution.Toolchains;
using Xunit;

namespace AdAstra.IntegrationTests.Execution;

/// <summary>P03-08: the C adapter against the real compiler on this PC, through the whole pipeline. Same matrix as Python.</summary>
[Trait("Category", "Integration")]
public sealed class CMatrixTests : IDisposable
{
    private readonly string _runsRoot = Path.Combine(Path.GetTempPath(), "adastra-it-c-" + Guid.NewGuid().ToString("N"));
    private readonly LanguageExecutor _executor;

    public CMatrixTests()
    {
        var toolchains = new ToolchainService(new PathExecutableLocator(), new SystemProcessRunner(), new AppSettings());
        _executor = new LanguageExecutor(toolchains, new UntrustedProcessRunner(), [new CAdapter()], _runsRoot);
    }

    public void Dispose() { if (Directory.Exists(_runsRoot)) Directory.Delete(_runsRoot, recursive: true); }

    private static readonly ExecutionLimits Limits = new(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(3), 20_000, 512L * 1024 * 1024);

    private Task<ExecutionResult> Run(string code, string stdin = "", ExecutionLimits? limits = null, CancellationToken ct = default)
        => _executor.ExecuteAsync(new ExecutionRequest("c", code, stdin, limits ?? Limits), ct);

    private static string Lf(string s) => s.Replace("\r\n", "\n");

    private void AssertRunFolderDeleted() => Assert.Empty(Directory.Exists(_runsRoot) ? Directory.EnumerateDirectories(_runsRoot) : []);

    private static string Ok(ExecutionResult r) => $"{r.Outcome}: {r.InternalMessage} | {r.CompileOutput} | {r.StdErr}";

    [Fact]
    public async Task A_valid_program_succeeds()
    {
        var r = await Run("#include <stdio.h>\nint main(void){ printf(\"hello\\n\"); return 0; }\n", ct: TestContext.Current.CancellationToken);

        Assert.True(r.Outcome == ExecutionOutcome.Success, Ok(r));
        Assert.Equal("hello\n", Lf(r.StdOut));
        Assert.Equal(0, r.ExitCode);
        Assert.True(r.CompileDuration > TimeSpan.Zero);
        AssertRunFolderDeleted();
    }

    [Fact]
    public async Task A_compile_error_returns_the_compiler_message_and_the_program_never_runs()
    {
        var r = await Run("#include <stdio.h>\nint main(void){ printf(\"before\\n\") return 0; }\n", ct: TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.CompileError, r.Outcome);
        Assert.Contains("error", r.CompileOutput);
        Assert.Contains("main.c", r.CompileOutput);
        Assert.Equal("", r.StdOut);
        Assert.Null(r.ExitCode);
    }

    [Fact]
    public async Task A_chosen_exit_code_is_a_runtime_error_with_that_code()
    {
        var r = await Run("#include <stdio.h>\nint main(void){ printf(\"partial\\n\"); fprintf(stderr, \"bad\\n\"); return 3; }\n", ct: TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.RuntimeError, r.Outcome);
        Assert.Equal(3, r.ExitCode);
        Assert.Equal("partial\n", Lf(r.StdOut));
        Assert.Equal("bad\n", Lf(r.StdErr));
    }

    [Fact]
    public async Task A_crash_is_a_runtime_error_not_an_application_error()
    {
        var r = await Run("int main(void){ volatile int *p = 0; return *p; }\n", ct: TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.RuntimeError, r.Outcome);
        Assert.NotEqual(0, r.ExitCode);                     // Windows access violation, 0xC0000005
    }

    [Fact]
    public async Task A_failed_assert_is_a_runtime_error_that_ends_through_abort_not_Windows_Error_Reporting()
    {
        var r = await Run("#include <assert.h>\nint main(void){ int x = 1; assert(x == 2); return 0; }\n", ct: TestContext.Current.CancellationToken);

        Assert.True(r.Outcome == ExecutionOutcome.RuntimeError, Ok(r));
        Assert.Contains("Assertion failed", r.StdErr);
        Assert.Equal(3, r.ExitCode);                        // abort's own exit code; 0xC0000409 = fast-fail into WER (s23)
        AssertRunFolderDeleted();
    }

    // s31 /security-review finding 1: a program the student built that Windows refuses to start must not become
    // InternalError (= NotGraded, left out of the score). The cap is 512 MiB; the arrays are 1 GiB, 1.9 GiB and 3 GiB, all touched.
    [Theory]
    [InlineData("#include <string.h>\nstatic char big[1u << 30]; int main(void){ memset(big, 1, sizeof big); return 0; }\n")]
    [InlineData("#include <string.h>\nstatic char big[1900u << 20]; int main(void){ memset(big, 1, sizeof big); return 0; }\n")]
    [InlineData("#include <string.h>\nstatic char big[3ull << 30]; int main(void){ memset(big, 1, sizeof big); return 0; }\n")]
    public async Task A_program_too_big_for_its_memory_cap_is_the_students_error_not_an_application_error(string code)
    {
        var r = await Run(code, ct: TestContext.Current.CancellationToken);

        Assert.False(r.Outcome.IsApplicationError(), Ok(r));
        Assert.NotEqual(ExecutionOutcome.Success, r.Outcome);
        AssertRunFolderDeleted();
    }

    [Fact]
    public async Task Empty_output_and_multi_line_output()
    {
        var empty = await Run("int main(void){ return 0; }\n", ct: TestContext.Current.CancellationToken);
        var lines = await Run("#include <stdio.h>\nint main(void){ for (int i = 0; i < 3; i++) printf(\"line %d\\n\", i); return 0; }\n", ct: TestContext.Current.CancellationToken);

        Assert.Equal("", empty.StdOut);
        Assert.Equal("line 0\nline 1\nline 2\n", Lf(lines.StdOut));
    }

    [Fact]
    public async Task Standard_input_reaches_the_program()
    {
        var r = await Run("#include <stdio.h>\nint main(void){ int a, b; if (scanf(\"%d %d\", &a, &b) != 2) return 2; printf(\"%d\\n\", a + b); return 0; }\n", "20 22\n", ct: TestContext.Current.CancellationToken);

        Assert.True(r.Outcome == ExecutionOutcome.Success, Ok(r));
        Assert.Equal("42\n", Lf(r.StdOut));
    }

    [Fact]
    public async Task The_math_library_links()
    {
        var r = await Run("#include <stdio.h>\n#include <math.h>\nint main(void){ printf(\"%.1f\\n\", sqrt(16.0)); return 0; }\n", ct: TestContext.Current.CancellationToken);

        Assert.Equal("4.0\n", Lf(r.StdOut));
    }

    [Fact]
    public async Task An_infinite_loop_is_stopped_at_the_run_timeout()
    {
        var limits = Limits with { RunTimeout = TimeSpan.FromSeconds(1) };

        var r = await Run("int main(void){ for(;;){} }\n", limits: limits, ct: TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(40), TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.TimedOut, r.Outcome);
        AssertRunFolderDeleted();                           // main.exe was killed, so the folder can be deleted
    }

    [Fact]
    public async Task Excessive_output_is_stopped_and_cut_at_the_cap()
    {
        var r = await Run("#include <stdio.h>\nint main(void){ for(;;) puts(\"xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx\"); }\n", ct: TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(40), TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.OutputLimitExceeded, r.Outcome);
        Assert.True(r.StdOut.Length <= 20_000);
        AssertRunFolderDeleted();
    }

    [Fact]
    public async Task Cancelling_a_running_program_stops_it_and_the_run_folder_is_cleaned()
    {
        using var cancel = new CancellationTokenSource();
        var limits = Limits with { RunTimeout = TimeSpan.FromSeconds(60) };
        // Cancel only once the build is over: the program prints a line and then spins.
        var task = Run("#include <stdio.h>\nint main(void){ puts(\"up\"); fflush(stdout); for(;;){} }\n", limits: limits, ct: cancel.Token);
        await Task.Delay(TimeSpan.FromSeconds(8), TestContext.Current.CancellationToken);
        await cancel.CancelAsync();

        var r = await task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.Cancelled, r.Outcome);
        AssertRunFolderDeleted();
    }
}
