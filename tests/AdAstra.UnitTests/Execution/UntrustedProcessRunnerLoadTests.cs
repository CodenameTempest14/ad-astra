using System.Diagnostics;
using AdAstra.Execution.Running;
using Xunit;

namespace AdAstra.UnitTests.Execution;

/// <summary>
/// s21 defect, fixed in s22: under load the runner starved the .NET thread pool. Anonymous pipes have no real asynchronous
/// I/O, so every awaited read held a pool thread for as long as the program stayed silent. With 64 silent programs a probe
/// (s22) saw 112 reads queued behind a pool of 17-20 threads that grew by one thread per ~500 ms. Every other run then
/// waited: in the s21 benchmark output floods came back <see cref="ProcessEnd.TimedOut"/> (the student's fault) instead of
/// <see cref="ProcessEnd.OutputLimitExceeded"/>.
/// The outcome alone is not a reliable signal: the timeout timer runs on the same starved pool and fires late, so a flood
/// can still end "right" after the silent programs finish. Time to finish is the reliable signal: a flood needs well under
/// a second; starved, it waits for the silent programs (8 s). Not in the Fast category: it starts 80 programs at once.
/// </summary>
public sealed class UntrustedProcessRunnerLoadTests : IDisposable
{
    private const int Silent = 64;
    private const int Floods = 16;
    private readonly RunWorkspace _ws = RunWorkspace.Create(Path.Combine(Path.GetTempPath(), "adastra-tests-runs"), TimeSpan.Zero);

    public void Dispose() => _ws.Dispose();

    [Theory]
    [InlineData(false)]   // the normal path: overlapped named pipes (owner decision (b))
    [InlineData(true)]    // the fallback: anonymous pipes on dedicated threads (owner decision (a))
    public async Task Output_floods_end_at_the_cap_at_once_while_sixty_four_silent_programs_run(bool fallback)
    {
        var runner = new UntrustedProcessRunner(fallback ? PipeTransport.DedicatedThreads : PipeTransport.Overlapped);
        var ct = TestContext.Current.CancellationToken;
        var silent = new ProcessSpec(UntrustedProcessRunnerTests.FakeProgram, ["sleep", "8000"], _ws.Folder, "", TimeSpan.FromSeconds(15));
        var flood = new ProcessSpec(UntrustedProcessRunnerTests.FakeProgram, ["flood"], _ws.Folder, "", TimeSpan.FromSeconds(5), null, 64 * 1024);

        var fallbacksBefore = UntrustedProcessRunner.Fallbacks;
        var silentRuns = Enumerable.Range(0, Silent).Select(_ => runner.RunAsync(silent, ct)).ToList();
        await Task.Delay(500, ct);   // the silent programs are started and their reads are waiting

        var clock = Stopwatch.StartNew();
        var floodRuns = Enumerable.Range(0, Floods).Select(async _ =>
        {
            var r = await runner.RunAsync(flood, ct);
            return (Result: r, EndedAt: clock.Elapsed);
        }).ToList();
        var floods = await Task.WhenAll(floodRuns).WaitAsync(TimeSpan.FromSeconds(60), ct);
        var sleepers = await Task.WhenAll(silentRuns).WaitAsync(TimeSpan.FromSeconds(60), ct);

        var slowest = floods.Max(f => f.EndedAt);
        Assert.True(slowest < TimeSpan.FromSeconds(3),
            $"the slowest of {Floods} floods ended after {slowest.TotalSeconds:F1} s (alone: well under 1 s): the runner waited for the silent programs");
        Assert.All(floods, f => Assert.Equal(ProcessEnd.OutputLimitExceeded, f.Result.End));
        Assert.All(floods, f => Assert.Equal(64 * 1024, f.Result.StdOut.Length));
        Assert.All(sleepers, r => Assert.Equal(ProcessEnd.Exited, r.End));
        if (!fallback) Assert.Equal(fallbacksBefore, UntrustedProcessRunner.Fallbacks);   // the overlapped path really ran
    }

    [Theory]
    [Trait("Category", "Fast")]
    [InlineData(true)]
    [InlineData(false)]
    public void Our_end_of_an_overlapped_pipe_is_truly_asynchronous(bool programReads)
    {
        using var pipe = ChildPipe.Create(programReads, PipeTransport.Overlapped);

        var ours = Assert.IsType<System.IO.Pipes.NamedPipeServerStream>(pipe.Ours);
        Assert.True(ours.IsAsync);
        Assert.Equal(programReads, ours.CanWrite);
        Assert.False(pipe.Theirs.IsInvalid);
    }
}
