using AdAstra.Application.Execution;
using Xunit;

namespace AdAstra.UnitTests.Execution;

/// <summary>
/// s32 (stress finding 1, owner chose option (a)): at most N runs inside the engine at once; the others wait in line and the
/// wait does not count against any limit, because the inner executor (where the compile and run timers live) has not started yet.
/// </summary>
public class ConcurrencyLimitedExecutorTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly ExecutionRequest Req = new("python", "print(1)", "", ExecutionLimits.Default);
    private static readonly ExecutionResult Ok = new(ExecutionOutcome.Success, "", "1\n", "", 0, TimeSpan.Zero, TimeSpan.Zero);

    /// <summary>A stand-in engine whose runs stay inside until the test lets them out; counts how many are inside at once.</summary>
    private sealed class GatedExecutor : ICodeExecutor
    {
        private int _inside;
        public int MaxInside;
        public int Started;
        public readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<ExecutionResult> ExecuteAsync(ExecutionRequest request, CancellationToken ct = default)
        {
            Interlocked.Increment(ref Started);
            var now = Interlocked.Increment(ref _inside);
            lock (this) MaxInside = Math.Max(MaxInside, now);
            try
            {
                await Release.Task;
                return Ok;
            }
            finally { Interlocked.Decrement(ref _inside); }
        }
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        var until = DateTime.UtcNow.AddSeconds(5);
        while (!condition() && DateTime.UtcNow < until) await Task.Delay(10, Ct);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task No_more_than_the_limit_run_at_once_and_the_rest_wait_their_turn()
    {
        var inner = new GatedExecutor();
        var limited = new ConcurrencyLimitedExecutor(inner, maxConcurrentRuns: 3);

        var runs = Enumerable.Range(0, 10).Select(_ => limited.ExecuteAsync(Req, Ct)).ToArray();
        await WaitUntil(() => inner.Started >= 3);
        await Task.Delay(100, Ct);                      // give any wrongly admitted run time to show up

        Assert.Equal(3, inner.Started);              // 7 are waiting in line, not started (no timer ticking for them)
        inner.Release.SetResult();
        var results = await Task.WhenAll(runs);

        Assert.Equal(10, inner.Started);
        Assert.Equal(3, inner.MaxInside);
        Assert.All(results, r => Assert.Equal(ExecutionOutcome.Success, r.Outcome));
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task A_run_cancelled_while_waiting_ends_as_Cancelled_and_never_starts()
    {
        var inner = new GatedExecutor();
        var limited = new ConcurrencyLimitedExecutor(inner, maxConcurrentRuns: 1);
        var first = limited.ExecuteAsync(Req, Ct);
        await WaitUntil(() => inner.Started == 1);

        using var cts = new CancellationTokenSource();
        var waiting = limited.ExecuteAsync(Req, cts.Token);
        cts.Cancel();
        var r = await waiting.WaitAsync(TimeSpan.FromSeconds(5), Ct);

        Assert.Equal(ExecutionOutcome.Cancelled, r.Outcome);
        Assert.Equal(1, inner.Started);              // the cancelled one never reached the engine
        inner.Release.SetResult();
        await first;
        Assert.Equal(1, inner.Started);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task A_place_is_given_back_even_when_the_engine_throws()
    {
        var limited = new ConcurrencyLimitedExecutor(new ThrowingExecutor(), maxConcurrentRuns: 1);

        await Assert.ThrowsAsync<InvalidOperationException>(() => limited.ExecuteAsync(Req, Ct));
        // If the place leaked, this second call would wait forever.
        await Assert.ThrowsAsync<InvalidOperationException>(() => limited.ExecuteAsync(Req, Ct).WaitAsync(TimeSpan.FromSeconds(5), Ct));
    }

    private sealed class ThrowingExecutor : ICodeExecutor
    {
        public Task<ExecutionResult> ExecuteAsync(ExecutionRequest request, CancellationToken ct = default)
            => throw new InvalidOperationException("engine bug");
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void The_default_limit_is_the_number_of_logical_cores()
    {
        Assert.Equal(Environment.ProcessorCount, ConcurrencyLimitedExecutor.DefaultLimit);
    }

    [Theory]
    [Trait("Category", "Fast")]
    [InlineData(0)]
    [InlineData(-1)]
    public void A_limit_below_one_is_refused(int limit)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ConcurrencyLimitedExecutor(new ThrowingExecutor(), limit));
    }
}
