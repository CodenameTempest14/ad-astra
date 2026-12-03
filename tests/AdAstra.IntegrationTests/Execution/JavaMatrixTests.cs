using AdAstra.Application.Execution;
using AdAstra.Application.Settings;
using AdAstra.Execution.Languages;
using AdAstra.Execution.Running;
using AdAstra.Execution.Toolchains;
using Xunit;

namespace AdAstra.IntegrationTests.Execution;

/// <summary>P03-10: the Java adapter against the real JDK on this PC, through the whole pipeline. Same matrix as C/C++,
/// plus Java specifics: the JVM under a small memory cap, OutOfMemoryError, a JVM fatal error, UTF-8 both ways, and a
/// class not named Main.</summary>
[Trait("Category", "Integration")]
public sealed class JavaMatrixTests : IDisposable
{
    private readonly string _runsRoot = Path.Combine(Path.GetTempPath(), "adastra-it-java-" + Guid.NewGuid().ToString("N"));
    private readonly LanguageExecutor _executor;

    public JavaMatrixTests()
        => _executor = new LanguageExecutor(new ToolchainService(new PathExecutableLocator(), new SystemProcessRunner(), new AppSettings()),
            new UntrustedProcessRunner(), [new JavaAdapter()], _runsRoot);

    public void Dispose() { if (Directory.Exists(_runsRoot)) Directory.Delete(_runsRoot, recursive: true); }

    private static readonly ExecutionLimits Limits = new(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(5), 20_000, 512L * 1024 * 1024);

    private Task<ExecutionResult> Run(string code, string stdin = "", ExecutionLimits? limits = null, CancellationToken ct = default)
        => _executor.ExecuteAsync(new ExecutionRequest("java", code, stdin, limits ?? Limits), ct);

    private static string Program(string body) => "public class Main {\n  public static void main(String[] args) throws Exception {\n" + body + "\n  }\n}\n";

    private static string Lf(string s) => s.Replace("\r\n", "\n");

    private void AssertRunFolderDeleted() => Assert.Empty(Directory.Exists(_runsRoot) ? Directory.EnumerateDirectories(_runsRoot) : []);

    private static string Ok(ExecutionResult r) => $"{r.Outcome}: {r.InternalMessage} | {r.CompileOutput} | {r.StdErr}";

    [Fact]
    public async Task A_valid_program_using_the_standard_library_succeeds()
    {
        var r = await Run(Program("var v = new java.util.ArrayList<>(java.util.List.of(3, 1, 2)); java.util.Collections.sort(v); System.out.println(v);"),
            ct: TestContext.Current.CancellationToken);

        Assert.True(r.Outcome == ExecutionOutcome.Success, Ok(r));
        Assert.Equal("[1, 2, 3]\n", Lf(r.StdOut));
        Assert.Equal(0, r.ExitCode);
        Assert.True(r.CompileDuration > TimeSpan.Zero);
        AssertRunFolderDeleted();
    }

    [Fact]
    public async Task A_compile_error_returns_the_compiler_message_and_the_program_never_runs()
    {
        var r = await Run(Program("System.out.println(\"before\") int x = 1;"), ct: TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.CompileError, r.Outcome);
        Assert.Contains("error", r.CompileOutput);
        Assert.Contains("Main.java", r.CompileOutput);
        Assert.Equal("", r.StdOut);
        Assert.Null(r.ExitCode);
    }

    /// <summary>The file is always Main.java: a public class with another name is the student's compile error, named by javac.</summary>
    [Fact]
    public async Task A_public_class_not_named_Main_is_a_compile_error_that_says_so()
    {
        var r = await Run("public class Solution { public static void main(String[] a) { } }\n", ct: TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.CompileError, r.Outcome);
        Assert.Contains("Solution", r.CompileOutput);
    }

    [Fact]
    public async Task A_chosen_exit_code_is_a_runtime_error_with_that_code()
    {
        var r = await Run(Program("System.out.println(\"partial\"); System.err.println(\"bad\"); System.exit(3);"), ct: TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.RuntimeError, r.Outcome);
        Assert.Equal(3, r.ExitCode);
        Assert.Equal("partial\n", Lf(r.StdOut));
        Assert.Equal("bad\n", Lf(r.StdErr));
    }

    [Fact]
    public async Task An_uncaught_exception_is_a_runtime_error_with_the_stack_trace()
    {
        var r = await Run(Program("int[] a = new int[2]; System.out.println(a[5]);"), ct: TestContext.Current.CancellationToken);

        Assert.True(r.Outcome == ExecutionOutcome.RuntimeError, Ok(r));
        Assert.Equal(1, r.ExitCode);
        Assert.Contains("ArrayIndexOutOfBoundsException", r.StdErr);
        Assert.Contains("Main.java:", r.StdErr);                  // line numbers are kept for the student
        AssertRunFolderDeleted();
    }

    [Fact]
    public async Task Running_out_of_heap_is_the_students_OutOfMemoryError_not_a_JVM_failure()
    {
        var r = await Run(Program("var keep = new java.util.ArrayList<long[]>(); for (;;) keep.add(new long[1 << 20]);"), ct: TestContext.Current.CancellationToken);

        Assert.True(r.Outcome == ExecutionOutcome.RuntimeError, Ok(r));
        Assert.Contains("java.lang.OutOfMemoryError: Java heap space", r.StdErr);
        AssertRunFolderDeleted();
    }

    /// <summary>s24: without -Xmx/-Xms the JVM commits 1/64 of the PC's RAM at start and failed under a 128 MB cap before
    /// main ran. A hello world must work under a small cap whatever the PC's RAM.</summary>
    [Fact]
    public async Task Hello_world_runs_under_a_128_MB_memory_cap()
    {
        var r = await Run(Program("System.out.println(\"hi\");"), limits: Limits with { MaxMemoryBytes = 128L * 1024 * 1024 }, ct: TestContext.Current.CancellationToken);

        Assert.True(r.Outcome == ExecutionOutcome.Success, Ok(r));
        Assert.Equal("hi\n", Lf(r.StdOut));
    }

    /// <summary>s23 warned that a runtime's fatal error may go through Windows Error Reporting (C/C++ abort did). A JVM
    /// crash (write to address 0) must end quickly as the student's runtime error, and the run folder (with the JVM's
    /// hs_err file in it) must still be deleted.</summary>
    [Fact]
    public async Task A_JVM_fatal_error_is_a_runtime_error_and_leaves_no_locked_files()
    {
        var r = await Run(Program(
            "var f = sun.misc.Unsafe.class.getDeclaredField(\"theUnsafe\"); f.setAccessible(true);\n" +
            "var u = (sun.misc.Unsafe) f.get(null); System.out.println(\"before\"); u.putAddress(0L, 42L);"),
            ct: TestContext.Current.CancellationToken);

        Assert.True(r.Outcome == ExecutionOutcome.RuntimeError, Ok(r));
        Assert.Equal(1, r.ExitCode);
        Assert.StartsWith("before", Lf(r.StdOut));
        Assert.Contains("A fatal error has been detected", r.StdOut);
        AssertRunFolderDeleted();
    }

    [Fact]
    public async Task Empty_output_and_multi_line_output()
    {
        var empty = await Run(Program(""), ct: TestContext.Current.CancellationToken);
        var lines = await Run(Program("for (int i = 0; i < 3; i++) System.out.println(\"line \" + i);"), ct: TestContext.Current.CancellationToken);

        Assert.True(empty.Outcome == ExecutionOutcome.Success, Ok(empty));
        Assert.Equal("", empty.StdOut);
        Assert.Equal("line 0\nline 1\nline 2\n", Lf(lines.StdOut));
    }

    [Fact]
    public async Task Standard_input_reaches_the_program_through_Scanner()
    {
        var r = await Run(Program("var in = new java.util.Scanner(System.in); int a = in.nextInt(), b = in.nextInt(); System.out.println(a + b);"),
            "20 22\n", ct: TestContext.Current.CancellationToken);

        Assert.True(r.Outcome == ExecutionOutcome.Success, Ok(r));
        Assert.Equal("42\n", Lf(r.StdOut));
    }

    /// <summary>s24: piped stdout used Cp1252 and "café" arrived broken. Source, stdin and stdout are UTF-8 end to end.</summary>
    [Fact]
    public async Task Non_ASCII_text_survives_source_stdin_and_stdout()
    {
        var r = await Run(Program("var in = new java.util.Scanner(System.in); System.out.println(\"café ✓ \" + in.nextLine()); System.err.println(\"ñ\");"),
            "Grüße 日本\n", ct: TestContext.Current.CancellationToken);

        Assert.True(r.Outcome == ExecutionOutcome.Success, Ok(r));
        Assert.Equal("café ✓ Grüße 日本\n", Lf(r.StdOut));
        Assert.Equal("ñ\n", Lf(r.StdErr));
    }

    [Fact]
    public async Task An_infinite_loop_is_stopped_at_the_run_timeout()
    {
        var r = await Run(Program("for (;;) { }"), limits: Limits with { RunTimeout = TimeSpan.FromSeconds(1) }, ct: TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(40), TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.TimedOut, r.Outcome);
        AssertRunFolderDeleted();
    }

    [Fact]
    public async Task Excessive_output_is_stopped_and_cut_at_the_cap()
    {
        var r = await Run(Program("for (;;) System.out.println(\"xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx\");"), ct: TestContext.Current.CancellationToken)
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
        var task = Run(Program("System.out.println(\"up\"); for (;;) { }"), limits: limits, ct: cancel.Token);
        await Task.Delay(TimeSpan.FromSeconds(8), TestContext.Current.CancellationToken);
        await cancel.CancelAsync();

        var r = await task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.Cancelled, r.Outcome);
        AssertRunFolderDeleted();
    }
}
