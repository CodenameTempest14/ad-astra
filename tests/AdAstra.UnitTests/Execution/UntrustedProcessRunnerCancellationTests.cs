using AdAstra.Execution.Running;
using Xunit;

namespace AdAstra.UnitTests.Execution;

/// <summary>
/// P03-06: cancellation. The caller (Stop button, the exam's end, the app closing) cancels a token; the run must end at
/// once, with the program and everything it started killed, and report <see cref="ProcessEnd.Cancelled"/>: returned, not
/// thrown, so it maps straight onto <c>ExecutionOutcome.Cancelled</c>.
/// </summary>
public sealed class UntrustedProcessRunnerCancellationTests : IDisposable
{
    private readonly RunWorkspace _ws = RunWorkspace.Create(Path.Combine(Path.GetTempPath(), "adastra-tests-runs"), TimeSpan.Zero);
    private readonly UntrustedProcessRunner _runner = new();
    private readonly List<int> _childIds = [];

    // Safety net: if a test fails, do not leave a sleeping fake program behind on the PC.
    public void Dispose()
    {
        foreach (var id in _childIds)
        {
            if (UntrustedProcessRunnerLimitsTests.TryGetFakeProgram(id) is { } p) using (p) p.Kill();
        }
        _ws.Dispose();
    }

    // A 10 s timeout: far beyond the cancel, so a run that ignores the token ends as TimedOut, not Cancelled.
    private ProcessSpec Spec(params string[] args) =>
        new(UntrustedProcessRunnerTests.FakeProgram, args, _ws.Folder, "", TimeSpan.FromSeconds(10));

    [Fact]
    [Trait("Category", "Fast")]
    public async Task Cancelling_stops_a_running_program_at_once()
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));

        var r = await _runner.RunAsync(Spec("sleep", "30000"), cancel.Token)
            .WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

        Assert.Equal(ProcessEnd.Cancelled, r.End);
        Assert.Null(r.ExitCode);   // it never ended by itself
        Assert.True(r.Duration < TimeSpan.FromSeconds(3), $"duration {r.Duration}");
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task Cancelling_also_kills_the_programs_the_program_started()
    {
        // 5 s gives the parent time to start its child and print the child's id before the cancel. It was 1 s; under
        // full-suite load (s25 once, s29 every run) two .NET start-ups took longer and the id was never printed (s29).
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        var r = await _runner.RunAsync(Spec("spawn-child", "30000", "30000"), cancel.Token)
            .WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

        Assert.Equal(ProcessEnd.Cancelled, r.End);
        var line = r.StdOut.Split('\n').First(l => l.StartsWith("child ", StringComparison.Ordinal));
        var child = int.Parse(line["child ".Length..].Trim());
        _childIds.Add(child);
        Assert.Null(UntrustedProcessRunnerLimitsTests.TryGetFakeProgram(child));
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task A_token_cancelled_before_the_start_starts_nothing()
    {
        // A file that does not exist: if the runner tried to start it, the result would be CouldNotStart.
        var spec = Spec() with { FileName = Path.Combine(_ws.Folder, "not-there.exe") };

        var r = await _runner.RunAsync(spec, new CancellationToken(canceled: true))
            .WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

        Assert.Equal(ProcessEnd.Cancelled, r.End);
        Assert.Null(r.ExitCode);
        Assert.Equal(TimeSpan.Zero, r.Duration);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task A_token_that_is_never_cancelled_changes_nothing()
    {
        using var cancel = new CancellationTokenSource();

        var r = await _runner.RunAsync(Spec("exit", "3"), cancel.Token)
            .WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

        Assert.Equal(ProcessEnd.Exited, r.End);
        Assert.Equal(3, r.ExitCode);
    }
}
