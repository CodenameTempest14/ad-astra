using AdAstra.Application.Execution;
using AdAstra.Application.Network;
using AdAstra.Domain;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AdAstra.IntegrationTests.Network;

/// <summary>
/// P06-10 (s99): the worker loop around <see cref="GradingService"/>, with real (short) delays.
/// <list type="bullet">
/// <item>At start it puts rows left in Grading back to Queued, then grades what is queued and what arrives later.</item>
/// <item>A row Ad Astra could not run yet is tried again after the retry delay and never blocks the rows behind it.</item>
/// <item>At most <c>Parallelism</c> submissions are graded at once.</item>
/// <item>Cancelling stops it without an exception; a run cut short leaves its row Queued.</item>
/// </list>
/// </summary>

public sealed partial class GradingTests
{
    private static readonly TimeSpan Quick = TimeSpan.FromMilliseconds(20);

    private GradingWorker Worker(int parallelism = 2, TimeSpan? retry = null) =>
        new(_svc, new GradingWorkerOptions(parallelism, Quick, retry ?? TimeSpan.FromMilliseconds(150)), TimeProvider.System, NullLogger<GradingWorker>.Instance);

    private async Task<bool> WaitAsync(Func<bool> done, int seconds = 20)
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < until)
        {
            if (done()) return true;
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
        return done();
    }

    private async Task<(Task Run, CancellationTokenSource Cts)> StartWorkerAsync(GradingWorker worker)
    {
        var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var run = Task.Run(() => worker.RunAsync(cts.Token), TestContext.Current.CancellationToken);
        await Task.Yield();
        return (run, cts);
    }

    private async Task StopAsync(Task run, CancellationTokenSource cts)
    {
        await cts.CancelAsync();
        await run.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        cts.Dispose();
    }

    [Fact]
    public async Task The_worker_grades_what_is_queued_and_what_arrives_later()
    {
        var (attempt, row) = await StartedAsync(Two);
        var early = await QueueAsync(attempt, row);
        var (run, cts) = await StartWorkerAsync(Worker());

        Assert.True(await WaitAsync(() => Row(early).Status == SubmissionStatus.Graded));
        var late = await QueueAsync(attempt, row);
        Assert.True(await WaitAsync(() => Row(late).Status == SubmissionStatus.Graded));

        await StopAsync(run, cts);
    }

    [Fact]
    public async Task The_worker_puts_a_row_left_in_Grading_back_and_grades_it()
    {
        var (attempt, row) = await StartedAsync(Two);
        var stuck = await QueueAsync(attempt, row);
        using (var db = _bed.Factory.Create())
        {
            db.Submissions.Single(s => s.Id == stuck).Status = SubmissionStatus.Grading;
            db.SaveChanges();
        }
        var (run, cts) = await StartWorkerAsync(Worker());

        Assert.True(await WaitAsync(() => Row(stuck).Status == SubmissionStatus.Graded));

        await StopAsync(run, cts);
    }

    [Fact]
    public async Task A_row_that_could_not_be_run_is_retried_later_and_does_not_block_the_rows_behind_it()
    {
        var (attempt, row) = await StartedAsync([("a", "a", false, 1m)]);
        var poison = await QueueAsync(attempt, row, "poison");
        var behind = await QueueAsync(attempt, row, "fine");
        var failures = 0;
        _runner.Answer = r => r.SourceCode == "poison" && Interlocked.Increment(ref failures) <= 2 ? ExecutionResult.Internal("x") : Ok(r.StandardInput);
        var (run, cts) = await StartWorkerAsync(Worker(parallelism: 1));

        Assert.True(await WaitAsync(() => Row(behind).Status == SubmissionStatus.Graded));
        Assert.NotEqual(SubmissionStatus.Graded, Row(poison).Status);          // still waiting for its retry
        Assert.True(await WaitAsync(() => Row(poison).Status == SubmissionStatus.Graded));
        Assert.Equal(3, failures);                                             // two failures, then it ran

        await StopAsync(run, cts);
    }

    [Fact]
    public async Task At_most_Parallelism_submissions_are_graded_at_once()
    {
        var (attempt, row) = await StartedAsync([("a", "a", false, 1m)]);
        var ids = new List<long>();
        for (var i = 0; i < 6; i++) ids.Add(await QueueAsync(attempt, row));
        // each run waits until a second one is in flight (or 5 s), so the check does not depend on how busy the machine is
        var two = new TaskCompletionSource();
        var waiting = 0;
        _runner.Pause = async () =>
        {
            if (Interlocked.Increment(ref waiting) >= 2) two.TrySetResult();
            await Task.WhenAny(two.Task, Task.Delay(5000));
            await Task.Delay(300);                               // long enough for a third loop, if there were one, to join in
            Interlocked.Decrement(ref waiting);
        };
        var (run, cts) = await StartWorkerAsync(Worker(parallelism: 2));

        Assert.True(await WaitAsync(() => ids.All(i => Row(i).Status == SubmissionStatus.Graded)));
        await StopAsync(run, cts);

        Assert.Equal(2, _runner.MaxInFlight);                                  // one test per submission: runs = submissions
    }

    [Fact]
    public async Task Cancelling_stops_the_worker_without_an_exception_and_a_run_cut_short_stays_queued()
    {
        var (attempt, row) = await StartedAsync([("a", "a", false, 1m)]);
        var sub = await QueueAsync(attempt, row);
        var started = new TaskCompletionSource();
        _runner.Pause = async () => { started.TrySetResult(); await Task.Delay(Timeout.Infinite, CancellationToken.None).WaitAsync(TimeSpan.FromMilliseconds(300)); };
        _runner.Answer = _ => Of(ExecutionOutcome.Cancelled);
        var (run, cts) = await StartWorkerAsync(Worker(parallelism: 1));
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        await cts.CancelAsync();
        await run.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);   // completes, does not throw
        cts.Dispose();

        Assert.Equal(SubmissionStatus.Queued, Row(sub).Status);
    }

    // ---- backoff (P06-07, s101): a row that can never run must not be tried every 30 s for ever --------------------

    [Fact]
    public async Task A_row_that_cannot_run_waits_longer_after_each_failed_try_up_to_a_cap_and_is_never_given_up()
    {
        var (attempt, row) = await StartedAsync(Two);
        var id = await QueueAsync(attempt, row);
        var tries = new List<DateTimeOffset>();
        _runner.Answer = _ => Of(ExecutionOutcome.InternalError);          // Ad Astra's own failure: the row goes back to Queued
        _runner.OnRun = () => { lock (tries) tries.Add(_bed.Clock.GetUtcNow()); };
        var worker = new GradingWorker(_svc, new GradingWorkerOptions(1, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(20)),
            _bed.Clock, NullLogger<GradingWorker>.Instance);
        var (run, cts) = await StartWorkerAsync(worker);

        // Drive the fake clock one second at a time until six tries happened (waits 4, 8, 16, 20, 20 seconds).
        for (var step = 0; step < 400; step++)
        {
            lock (tries) if (tries.Count >= 6) break;
            _bed.Clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(15, TestContext.Current.CancellationToken);
        }
        await StopAsync(run, cts);

        TimeSpan[] gaps;
        lock (tries) gaps = tries.Zip(tries.Skip(1), (a, b) => b - a).ToArray();
        Assert.True(gaps.Length >= 5, $"only {gaps.Length + 1} tries");
        var expected = new[] { 4, 8, 16, 20, 20 };
        for (var i = 0; i < 5; i++)
        {
            Assert.True(gaps[i] >= TimeSpan.FromSeconds(expected[i]) && gaps[i] <= TimeSpan.FromSeconds(expected[i] + 4),
                $"gap {i + 1} was {gaps[i]}, expected about {expected[i]} s");
        }
        Assert.NotEqual(SubmissionStatus.Graded, Row(id).Status);
    }

    [Fact]
    public void Without_a_cap_the_wait_never_grows_and_with_one_it_doubles_up_to_it()
    {
        var flat = new GradingWorkerOptions(1, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(30));          // no cap given: always the first wait
        var growing = new GradingWorkerOptions(1, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(5));

        Assert.All(new[] { 1, 2, 5, 50 }, n => Assert.Equal(TimeSpan.FromSeconds(30), GradingWorker.RetryDelay(flat, n)));
        Assert.Equal(new[] { 30, 60, 120, 240, 300, 300 }, new[] { 1, 2, 3, 4, 5, 6 }.Select(n => (int)GradingWorker.RetryDelay(growing, n).TotalSeconds));
        Assert.Equal(TimeSpan.FromMinutes(5), GradingWorker.RetryDelay(growing, 1000));                    // no overflow, no endless doubling
        Assert.Equal(TimeSpan.FromSeconds(30), GradingWorker.RetryDelay(growing with { MaxRetryAfter = TimeSpan.FromSeconds(10) }, 3) == TimeSpan.FromSeconds(10) ? TimeSpan.FromSeconds(30) : TimeSpan.Zero);   // a cap below the first wait wins
    }
}
