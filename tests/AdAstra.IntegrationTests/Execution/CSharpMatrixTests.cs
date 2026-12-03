using AdAstra.Application.Execution;
using AdAstra.Application.Settings;
using AdAstra.Execution.Languages;
using AdAstra.Execution.Running;
using AdAstra.Execution.Toolchains;
using Xunit;

namespace AdAstra.IntegrationTests.Execution;

/// <summary>P03-11: the C# adapter against the real .NET SDK on this PC, through the whole pipeline. Same matrix as the
/// other languages, plus C# specifics measured in s25: exact line numbers without the run folder's path, the .NET runtime's
/// own crashes (stack overflow, out of memory) under the Job Object, UTF-8 output and culture-independent numbers.</summary>
[Trait("Category", "Integration")]
public sealed class CSharpMatrixTests : IDisposable
{
    private readonly string _runsRoot = Path.Combine(Path.GetTempPath(), "adastra-it-csharp-" + Guid.NewGuid().ToString("N"));
    private readonly LanguageExecutor _executor;

    public CSharpMatrixTests()
        => _executor = new LanguageExecutor(new ToolchainService(new PathExecutableLocator(), new SystemProcessRunner(), new AppSettings()),
            new UntrustedProcessRunner(), [new CSharpAdapter()], _runsRoot);

    public void Dispose() { if (Directory.Exists(_runsRoot)) Directory.Delete(_runsRoot, recursive: true); }

    private static readonly ExecutionLimits Limits = new(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(5), 20_000, 512L * 1024 * 1024);

    private Task<ExecutionResult> Run(string code, string stdin = "", ExecutionLimits? limits = null, CancellationToken ct = default)
        => _executor.ExecuteAsync(new ExecutionRequest("csharp", code, stdin, limits ?? Limits), ct);

    private static string Lf(string s) => s.Replace("\r\n", "\n");

    private void AssertRunFolderDeleted() => Assert.Empty(Directory.Exists(_runsRoot) ? Directory.EnumerateDirectories(_runsRoot) : []);

    private static string Ok(ExecutionResult r) => $"{r.Outcome}: {r.InternalMessage} | {r.CompileOutput} | {r.StdErr}";

    /// <summary>Top-level statements with the SDK's implicit usings (no <c>using System;</c>), as in <c>dotnet new console</c>.</summary>
    [Fact]
    public async Task A_top_level_program_using_LINQ_without_using_lines_succeeds()
    {
        var r = await Run("var v = new List<int> { 3, 1, 2 };\nConsole.WriteLine(string.Join(\",\", v.Order()));\n",
            ct: TestContext.Current.CancellationToken);

        Assert.True(r.Outcome == ExecutionOutcome.Success, Ok(r));
        Assert.Equal("1,2,3\n", Lf(r.StdOut));
        Assert.Equal(0, r.ExitCode);
        Assert.True(r.CompileDuration > TimeSpan.Zero);
        AssertRunFolderDeleted();
    }

    /// <summary>The classic form with its own <c>using System;</c>: must not clash with our global usings.</summary>
    [Fact]
    public async Task A_classic_program_with_a_static_Main_and_its_own_using_lines_succeeds()
    {
        var r = await Run("using System;\nusing System.Linq;\nclass Program {\n  static void Main() { Console.WriteLine(new[] { 1, 2, 3 }.Sum()); }\n}\n",
            ct: TestContext.Current.CancellationToken);

        Assert.True(r.Outcome == ExecutionOutcome.Success, Ok(r));
        Assert.Equal("6\n", Lf(r.StdOut));
    }

    [Fact]
    public async Task A_compile_error_returns_the_compiler_message_and_the_program_never_runs()
    {
        var r = await Run("Console.WriteLine(\"before\") int x = 1;\n", ct: TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.CompileError, r.Outcome);
        Assert.Contains("Program.cs(1,", r.CompileOutput);
        Assert.Contains("error CS1002", r.CompileOutput);
        Assert.Equal("", r.StdOut);
        Assert.Null(r.ExitCode);
        AssertRunFolderDeleted();
    }

    [Fact]
    public async Task A_chosen_exit_code_is_a_runtime_error_with_that_code()
    {
        var r = await Run("Console.WriteLine(\"partial\"); Console.Error.WriteLine(\"bad\"); Environment.Exit(3);", ct: TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.RuntimeError, r.Outcome);
        Assert.Equal(3, r.ExitCode);
        Assert.Equal("partial\n", Lf(r.StdOut));
        Assert.Equal("bad\n", Lf(r.StdErr));
    }

    /// <summary>s25: with an optimised build the stack trace named line 3 for a crash on line 7, and without -pathmap it
    /// carried the run folder's full path (with the Windows user name). The student gets the exact line and only the file name.</summary>
    [Fact]
    public async Task An_unhandled_exception_names_the_exact_line_and_not_the_run_folder()
    {
        var r = await Run("using System;\nclass Program {\n  static void Main() {\n    string s = Console.ReadLine();\n    Console.WriteLine(int.Parse(s) * 2);\n    int[] a = new int[1];\n    Console.WriteLine(a[3]);\n  }\n}\n",
            "4\n", ct: TestContext.Current.CancellationToken);

        Assert.True(r.Outcome == ExecutionOutcome.RuntimeError, Ok(r));
        Assert.Equal(unchecked((int)0xE0434352), r.ExitCode);            // the CLR's exit code for an unhandled exception
        Assert.Equal("8\n", Lf(r.StdOut));
        Assert.Contains("IndexOutOfRangeException", r.StdErr);
        Assert.Contains("Program.cs:line 7", r.StdErr);
        Assert.DoesNotContain("adastra-it-csharp", r.StdErr);
        Assert.DoesNotContain(Environment.UserName, r.StdErr);
        AssertRunFolderDeleted();
    }

    // Windows Error Reporting keeps one folder per crash report; their names can be listed without admin rights.
    private static readonly string[] WerFolders =
    [
        @"C:\ProgramData\Microsoft\Windows\WER\ReportArchive", @"C:\ProgramData\Microsoft\Windows\WER\ReportQueue",
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Windows\WER\ReportArchive"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Windows\WER\ReportQueue"),
    ];

    private static HashSet<string> DotnetCrashReports()
        => [.. WerFolders.Where(Directory.Exists).SelectMany(f => Directory.EnumerateDirectories(f, "*dotnet.EXE*"))];

    /// <summary>s25 guard: WerFault.exe runs outside our job; when it handles a crash it can hold the program past the run
    /// timeout and keep main.dll locked (seen for a stack overflow under load). An unhandled exception must end through the
    /// Job Object's DIE_ON_UNHANDLED_EXCEPTION without a WER report. This passed on its first run (not red): a guard that
    /// the current behaviour stays, not a test that drove a change.</summary>
    [Fact]
    public async Task An_unhandled_exception_ends_without_Windows_Error_Reporting()
    {
        var before = DotnetCrashReports();

        var r = await Run("Console.WriteLine(\"up\");\nthrow new InvalidOperationException(\"boom\");\n", ct: TestContext.Current.CancellationToken);
        await Task.Delay(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken);   // WER writes its report after the exit

        Assert.True(r.Outcome == ExecutionOutcome.RuntimeError, Ok(r));
        Assert.Equal(unchecked((int)0xE0434352), r.ExitCode);
        Assert.Equal("up\n", Lf(r.StdOut));
        Assert.Contains("Unhandled exception. System.InvalidOperationException: boom", r.StdErr);
        Assert.Contains("Program.cs:line 2", r.StdErr);
        Assert.Empty(DotnetCrashReports().Except(before));
        AssertRunFolderDeleted();
    }

    [Fact]
    public async Task Running_out_of_memory_under_the_cap_is_the_students_runtime_error()
    {
        var r = await Run("var keep = new List<byte[]>(); while (true) keep.Add(new byte[1 << 20]);",
            limits: Limits with { MaxMemoryBytes = 128L * 1024 * 1024 }, ct: TestContext.Current.CancellationToken);

        Assert.True(r.Outcome == ExecutionOutcome.RuntimeError, Ok(r));
        Assert.Contains("Out of memory", r.StdErr);
        AssertRunFolderDeleted();
    }

    /// <summary>s25: the compiler (csc on the dotnet host) and the program both fit a 64 MB cap.</summary>
    [Fact]
    public async Task Hello_world_compiles_and_runs_under_a_64_MB_memory_cap()
    {
        var r = await Run("Console.WriteLine(\"hi\");", limits: Limits with { MaxMemoryBytes = 64L * 1024 * 1024 }, ct: TestContext.Current.CancellationToken);

        Assert.True(r.Outcome == ExecutionOutcome.Success, Ok(r));
        Assert.Equal("hi\n", Lf(r.StdOut));
    }

    /// <summary>s23 warned that a runtime's fatal error may go through Windows Error Reporting. A stack overflow kills the
    /// .NET process (0xC00000FD); it must end quickly as the student's runtime error and leave the run folder deletable.</summary>
    [Fact]
    public async Task A_stack_overflow_is_a_runtime_error_and_leaves_no_locked_files()
    {
        var r = await Run("static int F(int n) => F(n + 1) + 1;\nConsole.WriteLine(\"before\");\nConsole.WriteLine(F(0));\n", ct: TestContext.Current.CancellationToken);

        Assert.True(r.Outcome == ExecutionOutcome.RuntimeError, Ok(r));
        Assert.Equal(unchecked((int)0xC00000FD), r.ExitCode);
        Assert.Equal("before\n", Lf(r.StdOut));
        Assert.Contains("Stack overflow", r.StdErr);
        // s25: the runtime's own stack-overflow path (it prints "Repeated N times: at …") ends in a fail-fast that, under
        // load, went through Windows Error Reporting: TimedOut and main.dll locked. Our helper's handler must end the
        // program first, so the runtime's trace never appears.
        Assert.DoesNotContain("Repeated", r.StdErr);
        AssertRunFolderDeleted();
    }

    [Fact]
    public async Task Empty_output_and_multi_line_output()
    {
        var empty = await Run("Console.Write(\"\");", ct: TestContext.Current.CancellationToken);
        var lines = await Run("for (int i = 0; i < 3; i++) Console.WriteLine(\"line \" + i);", ct: TestContext.Current.CancellationToken);

        Assert.True(empty.Outcome == ExecutionOutcome.Success, Ok(empty));
        Assert.Equal("", empty.StdOut);
        Assert.Equal("line 0\nline 1\nline 2\n", Lf(lines.StdOut));
    }

    /// <summary>s25: unlike Python, an empty C# file is not a program (CS5001, no entry point): the student's compile error.</summary>
    [Fact]
    public async Task An_empty_source_file_is_a_compile_error_saying_there_is_no_Main()
    {
        var r = await Run("", ct: TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.CompileError, r.Outcome);
        Assert.Contains("CS5001", r.CompileOutput);
    }

    [Fact]
    public async Task Standard_input_reaches_the_program_through_Console_ReadLine()
    {
        var r = await Run("var p = Console.ReadLine()!.Split(' '); Console.WriteLine(int.Parse(p[0]) + int.Parse(p[1]));",
            "20 22\n", ct: TestContext.Current.CancellationToken);

        Assert.True(r.Outcome == ExecutionOutcome.Success, Ok(r));
        Assert.Equal("42\n", Lf(r.StdOut));
    }

    /// <summary>s25: piped output was not UTF-8 ("café" arrived as "caf�"). Source, stdin and stdout are UTF-8 end to end.</summary>
    [Fact]
    public async Task Non_ASCII_text_survives_source_stdin_and_stdout()
    {
        var r = await Run("Console.WriteLine(\"café ✓ \" + Console.ReadLine()); Console.Error.WriteLine(\"ñ\");",
            "Grüße 日本\n", ct: TestContext.Current.CancellationToken);

        Assert.True(r.Outcome == ExecutionOutcome.Success, Ok(r));
        Assert.Equal("café ✓ Grüße 日本\n", Lf(r.StdOut));
        Assert.Equal("ñ\n", Lf(r.StdErr));
    }

    /// <summary>Numbers are printed and parsed the same way on every lab PC, whatever its Windows region settings
    /// (a comma-decimal region would print "2,5" where the teacher's expected output says "2.5").</summary>
    [Fact]
    public async Task Numbers_use_the_invariant_culture_whatever_the_PCs_region()
    {
        var r = await Run("Console.WriteLine(double.Parse(Console.ReadLine()!) * 2.5); Console.WriteLine($\"[{System.Globalization.CultureInfo.CurrentCulture.Name}]\");",
            "1.5\n", ct: TestContext.Current.CancellationToken);

        Assert.True(r.Outcome == ExecutionOutcome.Success, Ok(r));
        Assert.Equal("3.75\n[]\n", Lf(r.StdOut));
    }

    [Fact]
    public async Task An_infinite_loop_is_stopped_at_the_run_timeout()
    {
        var r = await Run("while (true) { }", limits: Limits with { RunTimeout = TimeSpan.FromSeconds(1) }, ct: TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(40), TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.TimedOut, r.Outcome);
        AssertRunFolderDeleted();
    }

    [Fact]
    public async Task Excessive_output_is_stopped_and_cut_at_the_cap()
    {
        var r = await Run("while (true) Console.WriteLine(\"xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx\");", ct: TestContext.Current.CancellationToken)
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
        var task = Run("Console.WriteLine(\"up\"); while (true) { }", limits: limits, ct: cancel.Token);
        await Task.Delay(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        await cancel.CancelAsync();

        var r = await task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.Cancelled, r.Outcome);
        AssertRunFolderDeleted();
    }
}
