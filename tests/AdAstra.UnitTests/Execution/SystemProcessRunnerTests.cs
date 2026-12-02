using AdAstra.Execution.Running;
using AdAstra.Execution.Toolchains;
using Xunit;

namespace AdAstra.UnitTests.Execution;

/// <summary>
/// The toolchain-probe runner (`gcc --version`), not the student-code runner. Phase 2 review carry-over (P03 brief): a
/// cancel by the caller stopped the wait but left the program running. Now the program is killed, then the cancel is thrown
/// on (callers such as ToolchainService expect the usual OperationCanceledException).
/// </summary>
public sealed class SystemProcessRunnerTests : IDisposable
{
    private readonly RunWorkspace _ws = RunWorkspace.Create(Path.Combine(Path.GetTempPath(), "adastra-tests-runs"), TimeSpan.Zero);
    private int? _pid;

    // Safety net: if the test fails, do not leave a sleeping fake program behind on the PC.
    public void Dispose()
    {
        if (_pid is { } id && UntrustedProcessRunnerLimitsTests.TryGetFakeProgram(id) is { } p) using (p) p.Kill();
        _ws.Dispose();
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task Cancelling_a_probe_kills_the_program_and_throws_the_cancel()
    {
        var pidFile = Path.Combine(_ws.Folder, "pid.txt");
        using var cancel = new CancellationTokenSource();
        var run = new SystemProcessRunner().RunAsync(UntrustedProcessRunnerTests.FakeProgram, ["write-pid", pidFile, "30000"],
            TimeSpan.FromSeconds(20), cancel.Token);

        // Wait until the program is really running (it has written its id), then cancel.
        var waited = TimeSpan.Zero;
        while (!File.Exists(pidFile) || new FileInfo(pidFile).Length == 0)
        {
            Assert.True(waited < TimeSpan.FromSeconds(10), "the fake program never wrote its id");
            await Task.Delay(50, TestContext.Current.CancellationToken);
            waited += TimeSpan.FromMilliseconds(50);
        }
        _pid = int.Parse(await File.ReadAllTextAsync(pidFile, TestContext.Current.CancellationToken));
        await cancel.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        Assert.Null(UntrustedProcessRunnerLimitsTests.TryGetFakeProgram(_pid.Value));
    }
}
