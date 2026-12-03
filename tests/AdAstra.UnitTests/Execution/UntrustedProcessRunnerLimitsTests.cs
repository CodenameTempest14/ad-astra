using System.Diagnostics;
using AdAstra.Execution.Running;
using Xunit;

namespace AdAstra.UnitTests.Execution;

/// <summary>
/// P03-04: the wall-clock timeout and the process-tree kill through a Windows Job Object, plus the memory cap.
/// "Tree" matters: student code can start other programs, and none of them may outlive the run.
/// </summary>
public sealed class UntrustedProcessRunnerLimitsTests : IDisposable
{
    private readonly RunWorkspace _ws = RunWorkspace.Create(Path.Combine(Path.GetTempPath(), "adastra-tests-runs"), TimeSpan.Zero);
    private readonly UntrustedProcessRunner _runner = new();
    private readonly List<int> _childIds = [];

    // Safety net: if a test fails, do not leave a sleeping fake program behind on the PC.
    public void Dispose()
    {
        foreach (var id in _childIds)
        {
            if (TryGetFakeProgram(id) is { } p) using (p) p.Kill();
        }
        _ws.Dispose();
    }

    private ProcessSpec Spec(TimeSpan timeout, long? maxMemory, params string[] args) =>
        new(UntrustedProcessRunnerTests.FakeProgram, args, _ws.Folder, "", timeout, maxMemory);

    /// <summary>The fake program with this id, or null when it no longer runs. The name check guards against id reuse.</summary>
    internal static Process? TryGetFakeProgram(int id)
    {
        try
        {
            var p = Process.GetProcessById(id);
            if (!p.HasExited && p.ProcessName == "AdAstra.FakeProgram") return p;
            p.Dispose();
            return null;
        }
        catch (ArgumentException) { return null; }      // no process with that id
        catch (InvalidOperationException) { return null; } // it ended while we looked
    }

    private int ChildIdFrom(ProcessRunResult r)
    {
        var line = r.StdOut.Split('\n').First(l => l.StartsWith("child ", StringComparison.Ordinal));
        var id = int.Parse(line["child ".Length..].Trim());
        _childIds.Add(id);
        return id;
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task A_program_that_never_ends_is_stopped_at_the_timeout()
    {
        var r = await _runner.RunAsync(Spec(TimeSpan.FromMilliseconds(500), null, "sleep", "30000"), TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

        Assert.Equal(ProcessEnd.TimedOut, r.End);
        Assert.Null(r.ExitCode);   // it never ended by itself, so there is no exit code of its own
        Assert.True(r.Duration < TimeSpan.FromSeconds(5), $"duration {r.Duration}");
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task A_timeout_also_kills_the_programs_the_program_started()
    {
        // Parent sleeps 30 s (past the timeout), its child sleeps 30 s too. The timeout was 1.5 s; under full-suite load
        // (s25 once, s29 every run) the parent had not yet printed its child's id by then, so the test failed before its
        // real check. 5 s leaves room for two .NET start-ups and still ends long before the 30 s sleeps (s29).
        var r = await _runner.RunAsync(Spec(TimeSpan.FromSeconds(5), null, "spawn-child", "30000", "30000"), TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

        Assert.Equal(ProcessEnd.TimedOut, r.End);
        var child = ChildIdFrom(r);
        Assert.Null(TryGetFakeProgram(child));
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task A_child_that_outlives_its_parent_is_killed_when_the_run_ends()
    {
        // The parent exits at once; its child would sleep for 30 s, holding the output pipe open the whole time.
        var r = await _runner.RunAsync(Spec(TimeSpan.FromSeconds(10), null, "spawn-child", "30000", "0"), TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

        Assert.Equal(ProcessEnd.Exited, r.End);
        Assert.Equal(0, r.ExitCode);
        Assert.True(r.Duration < TimeSpan.FromSeconds(5), $"duration {r.Duration}");
        var child = ChildIdFrom(r);
        Assert.Null(TryGetFakeProgram(child));
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task A_program_over_the_memory_cap_fails_instead_of_using_the_memory()
    {
        // 128 MiB cap, the program tries to commit 512 MiB: its allocation fails and it ends with an error.
        var r = await _runner.RunAsync(Spec(TimeSpan.FromSeconds(15), 128L * 1024 * 1024, "alloc", "512"), TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.Equal(ProcessEnd.Exited, r.End);
        Assert.NotEqual(0, r.ExitCode);
        Assert.DoesNotContain("allocated", r.StdOut);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task The_same_program_under_a_generous_cap_runs_normally()
    {
        // Control for the test above: proves the failure there comes from the cap, not from the fake program.
        var r = await _runner.RunAsync(Spec(TimeSpan.FromSeconds(15), 1024L * 1024 * 1024, "alloc", "64"), TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.Equal(ProcessEnd.Exited, r.End);
        Assert.Equal(0, r.ExitCode);
        Assert.Equal("allocated 64", r.StdOut);
    }
}
