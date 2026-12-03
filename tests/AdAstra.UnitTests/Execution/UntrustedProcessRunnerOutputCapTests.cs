using AdAstra.Execution.Running;
using Xunit;

namespace AdAstra.UnitTests.Execution;

/// <summary>
/// P03-05: the output cap. One budget for stdout and stderr together; going over kills the run at once, so an endless
/// print loop costs neither memory nor the whole timeout.
/// </summary>
public sealed class UntrustedProcessRunnerOutputCapTests : IDisposable
{
    private readonly RunWorkspace _ws = RunWorkspace.Create(Path.Combine(Path.GetTempPath(), "adastra-tests-runs"), TimeSpan.Zero);
    private readonly UntrustedProcessRunner _runner = new();

    public void Dispose() => _ws.Dispose();

    private Task<ProcessRunResult> Run(int? maxOutput, params string[] args) =>
        _runner.RunAsync(new ProcessSpec(UntrustedProcessRunnerTests.FakeProgram, args, _ws.Folder, "", TimeSpan.FromSeconds(15), null, maxOutput), TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Category", "Fast")]
    public async Task An_endless_print_loop_is_stopped_by_the_cap_long_before_the_timeout()
    {
        var r = await Run(64 * 1024, "flood");

        Assert.Equal(ProcessEnd.OutputLimitExceeded, r.End);
        Assert.Null(r.ExitCode);
        Assert.Equal(64 * 1024, r.StdOut.Length);   // the first 64 KiB are kept (ASCII: one byte per character)
        Assert.True(r.Duration < TimeSpan.FromSeconds(5), $"duration {r.Duration}");
    }

    [Theory]
    [Trait("Category", "Fast")]
    [InlineData(20_000, ProcessEnd.Exited)]               // 10 000 bytes on each stream = 20 000 in total: exactly at the cap
    [InlineData(19_999, ProcessEnd.OutputLimitExceeded)]  // one byte less: over
    public async Task Stdout_and_stderr_share_one_budget(int cap, ProcessEnd expected)
    {
        var r = await Run(cap, "big-output", "10000");

        Assert.Equal(expected, r.End);
        Assert.True(r.StdOut.Length + r.StdErr.Length <= cap, $"kept {r.StdOut.Length} + {r.StdErr.Length}");
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task Output_under_the_cap_is_returned_whole()
    {
        var r = await Run(1024 * 1024, "big-output", "100000");

        Assert.Equal(ProcessEnd.Exited, r.End);
        Assert.Equal(0, r.ExitCode);
        Assert.Equal(100_000, r.StdOut.Length);
        Assert.Equal(100_000, r.StdErr.Length);
    }
}
