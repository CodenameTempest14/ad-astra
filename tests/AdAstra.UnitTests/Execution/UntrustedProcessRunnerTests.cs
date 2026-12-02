using AdAstra.Execution.Running;
using Xunit;

namespace AdAstra.UnitTests.Execution;

/// <summary>
/// P03-03: the runner for student code. Starts AdAstra.FakeProgram (a stand-in whose behaviour each test chooses)
/// so the tests are fast and need no compiler.
/// </summary>
public sealed class UntrustedProcessRunnerTests : IDisposable
{
    private readonly RunWorkspace _ws = RunWorkspace.Create(Path.Combine(Path.GetTempPath(), "adastra-tests-runs"), TimeSpan.Zero);
    private readonly UntrustedProcessRunner _runner = new();

    public void Dispose() => _ws.Dispose();

    /// <summary>The fake program's .exe: same configuration and framework folder as this test assembly, in the sibling project.</summary>
    internal static string FakeProgram
    {
        get
        {
            var testBin = AppContext.BaseDirectory;   // ...\tests\AdAstra.UnitTests\bin\Debug\net10.0\
            var path = Path.Combine(testBin.Replace("AdAstra.UnitTests", "AdAstra.FakeProgram"), "AdAstra.FakeProgram.exe");
            Assert.True(File.Exists(path), $"fake program not built: {path}");
            return path;
        }
    }

    private ProcessSpec Spec(string stdin, params string[] args) => new(FakeProgram, args, _ws.Folder, stdin, TimeSpan.FromSeconds(15));

    [Fact]
    [Trait("Category", "Fast")]
    public async Task Arguments_arrive_exactly_as_given_and_no_shell_interprets_them()
    {
        string[] tricky = ["two words", "", "quote\"inside", @"C:\path with\trailing\", "a & echo hacked", "|more", "%PATH%"];
        var r = await _runner.RunAsync(Spec("", ["args", .. tricky]), TestContext.Current.CancellationToken);

        Assert.Equal(ProcessEnd.Exited, r.End);
        var lines = r.StdOut.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(tricky.Select(a => $"<{a}>"), lines);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task Standard_input_reaches_the_program_including_non_ASCII_text()
    {
        const string input = "3\n1 2 3\nnaïve café ✓\n";
        var r = await _runner.RunAsync(Spec(input, "echo-stdin"), TestContext.Current.CancellationToken);
        Assert.Equal(input, r.StdOut);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task Standard_error_is_captured_separately()
    {
        var r = await _runner.RunAsync(Spec("", "stderr", "boom"), TestContext.Current.CancellationToken);
        Assert.Equal("boom", r.StdErr);
        Assert.Equal("", r.StdOut);
    }

    [Theory]
    [Trait("Category", "Fast")]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(42)]
    public async Task The_exit_code_is_returned(int code)
    {
        var r = await _runner.RunAsync(Spec("", "exit", code.ToString()), TestContext.Current.CancellationToken);
        Assert.Equal(ProcessEnd.Exited, r.End);
        Assert.Equal(code, r.ExitCode);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task Duration_covers_the_time_the_program_ran()
    {
        var r = await _runner.RunAsync(Spec("", "sleep", "300"), TestContext.Current.CancellationToken);
        Assert.True(r.Duration >= TimeSpan.FromMilliseconds(300), $"duration {r.Duration}");
        Assert.True(r.Duration < TimeSpan.FromSeconds(10), $"duration {r.Duration}");
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task The_program_runs_in_the_given_working_folder()
    {
        var r = await _runner.RunAsync(Spec("", "cwd"), TestContext.Current.CancellationToken);
        Assert.Equal(_ws.Folder.TrimEnd('\\'), r.StdOut.TrimEnd('\\'), ignoreCase: true);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task A_program_that_cannot_start_is_reported_not_thrown()
    {
        var spec = new ProcessSpec(Path.Combine(_ws.Folder, "does-not-exist.exe"), [], _ws.Folder, "", TimeSpan.FromSeconds(15));
        var r = await _runner.RunAsync(spec, TestContext.Current.CancellationToken);
        Assert.Equal(ProcessEnd.CouldNotStart, r.End);
        Assert.Null(r.ExitCode);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task A_program_name_without_a_folder_is_not_searched_on_PATH()
    {
        // "cmd.exe" exists on every PATH. Searching for it would let a planted cmd.exe in the working folder run instead.
        var spec = new ProcessSpec("cmd.exe", ["/c", "echo hi"], _ws.Folder, "", TimeSpan.FromSeconds(15));
        var r = await _runner.RunAsync(spec, TestContext.Current.CancellationToken);
        Assert.Equal(ProcessEnd.CouldNotStart, r.End);
        Assert.Equal("", r.StdOut);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task A_program_that_ignores_a_large_input_does_not_hang_or_throw()
    {
        var bigInput = new string('1', 2 * 1024 * 1024);
        var r = await _runner.RunAsync(Spec(bigInput, "exit", "0"), TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        Assert.Equal(ProcessEnd.Exited, r.End);
        Assert.Equal(0, r.ExitCode);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task Large_output_on_both_streams_does_not_deadlock()
    {
        const int bytes = 512 * 1024;   // far beyond the 4 KiB pipe buffer: a sequential reader would block here
        var r = await _runner.RunAsync(Spec("", "big-output", bytes.ToString()), TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        Assert.Equal(bytes, r.StdOut.Length);
        Assert.Equal(bytes, r.StdErr.Length);
    }
}
