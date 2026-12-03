namespace AdAstra.Application.Execution;

/// <summary>
/// Puts a line in front of any <see cref="ICodeExecutor"/>: at most <c>maxConcurrentRuns</c> runs are inside the engine at once,
/// the others wait their turn (first come, first served as far as <see cref="SemaphoreSlim"/> allows).
/// </summary>
/// <remarks>
/// Why (s32, stress finding 1, owner chose option (a)): with 100 students at once on 16 cores, ~29 % of correct programs ended
/// TimedOut because the 5 s run limit is wall-clock and JVM/.NET start-up alone took longer under that load. The wait here
/// happens <b>before</b> the inner executor starts, so neither the compile limit nor the run limit is ticking while a run waits:
/// a busy PC makes a student wait longer for a result, it no longer costs them marks. A run cancelled while it waits returns
/// <see cref="ExecutionOutcome.Cancelled"/> and never reaches the engine. One instance must be shared by every caller on the PC
/// (registered once in DI when P05/P07 wire the engine in), or each instance has its own line and the limit means nothing.
/// </remarks>
public sealed class ConcurrencyLimitedExecutor : ICodeExecutor, IDisposable
{
    /// <summary>One run per logical core: a compile or a runtime start-up keeps about one core busy (s31 stress report: 16 at once on 16 cores gave no load timeouts).</summary>
    public static int DefaultLimit => Environment.ProcessorCount;

    private readonly ICodeExecutor _inner;
    private readonly SemaphoreSlim _places;

    public ConcurrencyLimitedExecutor(ICodeExecutor inner, int maxConcurrentRuns)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxConcurrentRuns, 1);
        _inner = inner;
        _places = new SemaphoreSlim(maxConcurrentRuns, maxConcurrentRuns);
    }

    public async Task<ExecutionResult> ExecuteAsync(ExecutionRequest request, CancellationToken ct = default)
    {
        try
        {
            await _places.WaitAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return new ExecutionResult(ExecutionOutcome.Cancelled, "", "", "", null, TimeSpan.Zero, TimeSpan.Zero);
        }

        try
        {
            return await _inner.ExecuteAsync(request, ct);
        }
        finally
        {
            _places.Release();
        }
    }

    public void Dispose() => _places.Dispose();
}
