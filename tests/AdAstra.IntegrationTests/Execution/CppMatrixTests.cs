using System.Text;
using AdAstra.Application.Execution;
using AdAstra.Application.Settings;
using AdAstra.Execution.Languages;
using AdAstra.Execution.Running;
using AdAstra.Execution.Toolchains;
using Xunit;

namespace AdAstra.IntegrationTests.Execution;

/// <summary>P03-09: the C++ adapter against the real compiler on this PC, through the whole pipeline. Same matrix as C,
/// plus C++ specifics: iostream/STL, an uncaught exception, and a program that needs no MinGW DLLs at run time.</summary>
[Trait("Category", "Integration")]
public sealed class CppMatrixTests : IDisposable
{
    private readonly string _runsRoot = Path.Combine(Path.GetTempPath(), "adastra-it-cpp-" + Guid.NewGuid().ToString("N"));
    private readonly ToolchainService _toolchains = new(new PathExecutableLocator(), new SystemProcessRunner(), new AppSettings());
    private readonly LanguageExecutor _executor;

    public CppMatrixTests() => _executor = new LanguageExecutor(_toolchains, new UntrustedProcessRunner(), [new CppAdapter()], _runsRoot);

    public void Dispose() { if (Directory.Exists(_runsRoot)) Directory.Delete(_runsRoot, recursive: true); }

    private static readonly ExecutionLimits Limits = new(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(3), 20_000, 512L * 1024 * 1024);

    private Task<ExecutionResult> Run(string code, string stdin = "", ExecutionLimits? limits = null, CancellationToken ct = default)
        => _executor.ExecuteAsync(new ExecutionRequest("cpp", code, stdin, limits ?? Limits), ct);

    private static string Lf(string s) => s.Replace("\r\n", "\n");

    private void AssertRunFolderDeleted() => Assert.Empty(Directory.Exists(_runsRoot) ? Directory.EnumerateDirectories(_runsRoot) : []);

    private static string Ok(ExecutionResult r) => $"{r.Outcome}: {r.InternalMessage} | {r.CompileOutput} | {r.StdErr}";

    [Fact]
    public async Task A_valid_program_using_iostream_and_the_standard_library_succeeds()
    {
        var r = await Run("#include <iostream>\n#include <vector>\n#include <algorithm>\nint main(){ std::vector<int> v{3,1,2}; std::sort(v.begin(), v.end()); for (int x : v) std::cout << x << ' '; std::cout << \"\\n\"; }\n",
            ct: TestContext.Current.CancellationToken);

        Assert.True(r.Outcome == ExecutionOutcome.Success, Ok(r));
        Assert.Equal("1 2 3 \n", Lf(r.StdOut));
        Assert.Equal(0, r.ExitCode);
        Assert.True(r.CompileDuration > TimeSpan.Zero);
        AssertRunFolderDeleted();
    }

    [Fact]
    public async Task A_compile_error_returns_the_compiler_message_and_the_program_never_runs()
    {
        var r = await Run("#include <iostream>\nint main(){ std::cout << \"before\" return 0; }\n", ct: TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.CompileError, r.Outcome);
        Assert.Contains("error", r.CompileOutput);
        Assert.Contains("main.cpp", r.CompileOutput);
        Assert.Equal("", r.StdOut);
        Assert.Null(r.ExitCode);
    }

    [Fact]
    public async Task A_chosen_exit_code_is_a_runtime_error_with_that_code()
    {
        var r = await Run("#include <iostream>\nint main(){ std::cout << \"partial\" << std::endl; std::cerr << \"bad\" << std::endl; return 3; }\n", ct: TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.RuntimeError, r.Outcome);
        Assert.Equal(3, r.ExitCode);
        Assert.Equal("partial\n", Lf(r.StdOut));
        Assert.Equal("bad\n", Lf(r.StdErr));
    }

    [Fact]
    public async Task A_crash_is_a_runtime_error_not_an_application_error()
    {
        var r = await Run("int main(){ volatile int *p = nullptr; return *p; }\n", ct: TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.RuntimeError, r.Outcome);
        Assert.NotEqual(0, r.ExitCode);                     // Windows access violation, 0xC0000005
    }

    [Fact]
    public async Task An_uncaught_exception_is_a_runtime_error()
    {
        var r = await Run("#include <stdexcept>\nint main(){ throw std::runtime_error(\"boom\"); }\n", ct: TestContext.Current.CancellationToken);

        Assert.True(r.Outcome == ExecutionOutcome.RuntimeError, Ok(r));
        // std::terminate -> abort(). Exit code 3 = abort ended the program itself. Without the helper the UCRT fast-fails
        // into Windows Error Reporting (0xC0000409): slow, can run into the time limit, and WerFault keeps main.exe locked.
        Assert.Equal(3, r.ExitCode);
        AssertRunFolderDeleted();
    }

    [Fact]
    public async Task Empty_output_and_multi_line_output()
    {
        var empty = await Run("int main(){ return 0; }\n", ct: TestContext.Current.CancellationToken);
        var lines = await Run("#include <iostream>\nint main(){ for (int i = 0; i < 3; i++) std::cout << \"line \" << i << '\\n'; }\n", ct: TestContext.Current.CancellationToken);

        Assert.Equal("", empty.StdOut);
        Assert.Equal("line 0\nline 1\nline 2\n", Lf(lines.StdOut));
    }

    [Fact]
    public async Task Standard_input_reaches_the_program_through_cin()
    {
        var r = await Run("#include <iostream>\nint main(){ int a, b; if (!(std::cin >> a >> b)) return 2; std::cout << a + b << '\\n'; }\n", "20 22\n", ct: TestContext.Current.CancellationToken);

        Assert.True(r.Outcome == ExecutionOutcome.Success, Ok(r));
        Assert.Equal("42\n", Lf(r.StdOut));
    }

    [Fact]
    public async Task An_infinite_loop_is_stopped_at_the_run_timeout()
    {
        var limits = Limits with { RunTimeout = TimeSpan.FromSeconds(1) };

        var r = await Run("int main(){ for(;;){} }\n", limits: limits, ct: TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(40), TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.TimedOut, r.Outcome);
        AssertRunFolderDeleted();
    }

    [Fact]
    public async Task Excessive_output_is_stopped_and_cut_at_the_cap()
    {
        var r = await Run("#include <iostream>\nint main(){ for(;;) std::cout << \"xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx\\n\"; }\n", ct: TestContext.Current.CancellationToken)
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
        var task = Run("#include <iostream>\nint main(){ std::cout << \"up\" << std::endl; for(;;){} }\n", limits: limits, ct: cancel.Token);
        await Task.Delay(TimeSpan.FromSeconds(8), TestContext.Current.CancellationToken);
        await cancel.CancelAsync();

        var r = await task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

        Assert.Equal(ExecutionOutcome.Cancelled, r.Outcome);
        AssertRunFolderDeleted();
    }

    /// <summary>
    /// A MinGW g++ program normally needs libstdc++-6.dll from the compiler's folder. A lab PC whose compiler is set in
    /// the settings but not on PATH would then fail to start every program. The adapter links statically, so the built
    /// file must not name that DLL. Builds with the adapter's own arguments in a folder we keep, then reads the file.
    /// </summary>
    [Fact]
    public async Task The_built_program_needs_no_compiler_DLLs_at_run_time()
    {
        var ct = TestContext.Current.CancellationToken;
        var gpp = (await _toolchains.DetectAllAsync(ct)).Single(s => s.Language == "cpp");
        Assert.True(gpp.Found, "g++ not found on this PC");
        var folder = Directory.CreateDirectory(Path.Combine(_runsRoot, "static-check")).FullName;
        File.WriteAllText(Path.Combine(folder, "main.cpp"), "#include <iostream>\nint main(){ std::cout << 1 << std::endl; }\n");
        var plan = new CppAdapter().CreatePlan(new ExecutionRequest("cpp", "", "", Limits), gpp.Path!);
        foreach (var (name, text) in plan.ExtraFiles) File.WriteAllText(Path.Combine(folder, name), text);

        var built = await new UntrustedProcessRunner().RunAsync(
            new ProcessSpec(plan.Compile!.FileName, plan.Compile.Arguments, folder, "", TimeSpan.FromSeconds(60), 512L * 1024 * 1024, 1_000_000), ct);

        Assert.True(built.ExitCode == 0, built.StdErr);
        var image = Encoding.ASCII.GetString(File.ReadAllBytes(Path.Combine(folder, "main.exe")));
        Assert.DoesNotContain("libstdc++-6.dll", image);
    }
}
