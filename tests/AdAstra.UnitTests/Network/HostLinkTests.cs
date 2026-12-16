using AdAstra.Application.Network;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace AdAstra.UnitTests.Network;

/// <summary>
/// P06-14 (s105): the lab PC's watch on its link (<see cref="HostLink"/>). Rules under test:
/// <list type="bullet">
/// <item>No answer → Reconnecting; pings after 2, 4, 8, 16, then every 30 s; one retry loop however often it is told.</item>
/// <item>Any answer (from a ping or from a real call) → Online, pings stop, the "back online" work runs once.</item>
/// <item>The wrong host → WrongHost, no more pings (never retried silently).</item>
/// <item>After coming back, the next drop starts again at 2 s; Dispose stops everything.</item>
/// </list>
/// </summary>
[Trait("Category", "Fast")]
public sealed class HostLinkTests : IDisposable
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);   // s104 lesson: every wait has its own timeout
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(100);

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 16, 9, 0, 0, TimeSpan.Zero));
    private readonly PingHost _host;
    private readonly List<HostLinkStatus> _changes = [];
    private int _backOnline;
    private readonly HostLink _link;

    public HostLinkTests()
    {
        _host = new PingHost(_clock);
        _link = new HostLink(_host, _clock, _ => { Interlocked.Increment(ref _backOnline); return Task.CompletedTask; });
        _link.StatusChanged += s => { lock (_changes) _changes.Add(s); };
    }

    public void Dispose() => _link.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task Eventually(Func<bool> condition)
    {
        var until = DateTime.UtcNow + Limit;
        while (!condition())
        {
            if (DateTime.UtcNow > until) Assert.Fail("The condition did not hold within " + Limit);
            await Task.Delay(10, Ct);
        }
    }

    /// <summary>Moves the fake clock and lets the loop run what came due.</summary>
    private async Task Advance(TimeSpan by)
    {
        _clock.Advance(by);
        await Task.Delay(Settle, Ct);
    }

    // ---- backoff -------------------------------------------------------------------------------------

    [Fact]
    public void The_pauses_are_2_4_8_16_then_30_seconds_for_ever()
    {
        Assert.Equal([2, 4, 8, 16, 30, 30, 30], new[] { 1, 2, 3, 4, 5, 6, 100 }.Select(a => HostLink.RetryDelay(a).TotalSeconds));
        Assert.Throws<ArgumentOutOfRangeException>(() => HostLink.RetryDelay(0));
    }

    // ---- going down ----------------------------------------------------------------------------------

    [Fact]
    public void It_starts_online_and_an_answer_keeps_it_there_without_pinging()
    {
        _link.Observe(null);
        _link.Observe(HostCallError.Refused);
        _link.Observe(HostCallError.SignedOut);

        Assert.Equal(HostLinkStatus.Online, _link.Status);
        Assert.Empty(_changes);
        Assert.Equal(0, _host.Pings);
    }

    [Fact]
    public async Task No_answer_means_reconnecting_and_the_first_ping_comes_after_two_seconds()
    {
        _host.Answer(HostCallError.Unreachable);
        _link.Observe(HostCallError.Unreachable);

        Assert.Equal(HostLinkStatus.Reconnecting, _link.Status);
        Assert.Equal([HostLinkStatus.Reconnecting], _changes);
        await Advance(TimeSpan.FromSeconds(2) - TimeSpan.FromTicks(1));
        Assert.Equal(0, _host.Pings);
        await Advance(TimeSpan.FromTicks(1));
        await Eventually(() => _host.Pings == 1);
    }

    [Fact]
    public async Task While_the_host_stays_silent_the_pings_follow_the_backoff()
    {
        _host.Answer(HostCallError.Unreachable);
        _link.Observe(HostCallError.Unreachable);

        // Cumulative times of pings 1..6: 2, 6, 14, 30, 60, 90 s.
        foreach (var (step, expected) in new[] { (2, 1), (4, 2), (8, 3), (16, 4), (30, 5), (30, 6) })
        {
            await Advance(TimeSpan.FromSeconds(step) - TimeSpan.FromMilliseconds(1));
            Assert.Equal(expected - 1, _host.Pings);
            await Advance(TimeSpan.FromMilliseconds(1));
            await Eventually(() => _host.Pings == expected);
        }
        Assert.Equal(HostLinkStatus.Reconnecting, _link.Status);
        Assert.Equal([HostLinkStatus.Reconnecting], _changes);
        Assert.Equal(0, _backOnline);
    }

    [Fact]
    public async Task Being_told_again_while_reconnecting_does_not_start_a_second_loop()
    {
        _host.Answer(HostCallError.Unreachable);
        _link.Observe(HostCallError.Unreachable);
        await Advance(TimeSpan.FromSeconds(1));
        _link.Observe(HostCallError.Unreachable);
        _link.Observe(HostCallError.Unreachable);

        await Advance(TimeSpan.FromSeconds(1));
        await Eventually(() => _host.Pings == 1);
        await Advance(TimeSpan.FromSeconds(3.9));
        Assert.Equal(1, _host.Pings);
        Assert.Equal([HostLinkStatus.Reconnecting], _changes);
    }

    // ---- coming back ---------------------------------------------------------------------------------

    [Theory]
    [InlineData(null)]
    [InlineData(HostCallError.Refused)]
    public async Task A_ping_that_is_answered_brings_it_back_online_and_runs_the_back_online_work_once(HostCallError? answer)
    {
        _host.Answer(HostCallError.Unreachable, answer);
        _link.Observe(HostCallError.Unreachable);

        await Advance(TimeSpan.FromSeconds(2));
        await Eventually(() => _host.Pings == 1);
        Assert.Equal(HostLinkStatus.Reconnecting, _link.Status);
        await Advance(TimeSpan.FromSeconds(4));
        await Eventually(() => _link.Status == HostLinkStatus.Online);
        await _link.Background.WaitAsync(Limit, Ct);

        Assert.Equal(1, _backOnline);
        Assert.Equal([HostLinkStatus.Reconnecting, HostLinkStatus.Online], _changes);
        await Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(2, _host.Pings);
    }

    [Fact]
    public async Task An_answer_to_a_real_call_while_reconnecting_brings_it_back_and_stops_the_pings()
    {
        _host.Answer(HostCallError.Unreachable);
        _link.Observe(HostCallError.Unreachable);

        _link.Observe(null);   // e.g. the student's next draft save went through
        await _link.Background.WaitAsync(Limit, Ct);

        Assert.Equal(HostLinkStatus.Online, _link.Status);
        Assert.Equal(1, _backOnline);
        await Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(0, _host.Pings);
    }

    [Fact]
    public async Task After_coming_back_the_next_drop_starts_again_at_two_seconds()
    {
        _host.Answer(HostCallError.Unreachable, HostCallError.Unreachable, HostCallError.Unreachable, null);
        _link.Observe(HostCallError.Unreachable);
        await Advance(TimeSpan.FromSeconds(2));
        await Advance(TimeSpan.FromSeconds(4));
        await Advance(TimeSpan.FromSeconds(8));
        await Eventually(() => _host.Pings == 3);
        _link.Observe(null);
        await _link.Background.WaitAsync(Limit, Ct);

        _link.Observe(HostCallError.Unreachable);
        await Advance(TimeSpan.FromSeconds(2));
        await Eventually(() => _host.Pings == 4);
        await Eventually(() => _link.Status == HostLinkStatus.Online);
        Assert.Equal(2, _backOnline);
    }

    [Fact]
    public async Task When_the_back_online_work_fails_the_link_stays_online_and_keeps_the_error()
    {
        var boom = new InvalidOperationException("disk");
        using var link = new HostLink(_host, _clock, _ => throw boom);
        link.Observe(HostCallError.Unreachable);
        link.Observe(null);
        await link.Background.WaitAsync(Limit, Ct);

        Assert.Equal(HostLinkStatus.Online, link.Status);
        Assert.Same(boom, link.LastBackOnlineError);
    }

    // ---- wrong host and stop -------------------------------------------------------------------------

    [Fact]
    public async Task A_ping_that_meets_the_wrong_host_stops_retrying()
    {
        _host.Answer(HostCallError.WrongHost);
        _link.Observe(HostCallError.Unreachable);

        await Advance(TimeSpan.FromSeconds(2));
        await Eventually(() => _link.Status == HostLinkStatus.WrongHost);
        await Advance(TimeSpan.FromMinutes(5));

        Assert.Equal(1, _host.Pings);
        Assert.Equal(0, _backOnline);
        Assert.Equal([HostLinkStatus.Reconnecting, HostLinkStatus.WrongHost], _changes);
    }

    [Fact]
    public async Task A_call_that_meets_the_wrong_host_stops_the_pings_at_once()
    {
        _host.Answer(HostCallError.Unreachable);
        _link.Observe(HostCallError.Unreachable);
        _link.Observe(HostCallError.WrongHost);

        await Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(HostLinkStatus.WrongHost, _link.Status);
        Assert.Equal(0, _host.Pings);
    }

    [Fact]
    public async Task After_the_wrong_host_an_answer_can_only_come_from_the_right_one_so_it_is_back_online()
    {
        // The client is pinned (D-046): an answer means the real host now holds the address again.
        _link.Observe(HostCallError.WrongHost);
        _link.Observe(null);
        await _link.Background.WaitAsync(Limit, Ct);

        Assert.Equal(HostLinkStatus.Online, _link.Status);
        Assert.Equal(1, _backOnline);
        Assert.Equal([HostLinkStatus.WrongHost, HostLinkStatus.Online], _changes);
    }

    [Fact]
    public async Task A_late_answer_to_a_ping_of_an_earlier_loop_changes_nothing()
    {
        // Loop A's ping is on its way when a real call shows the host is back; then the link drops again (loop B).
        var late = new TaskCompletionSource<HostCallError?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _host.HoldNext = late;
        _link.Observe(HostCallError.Unreachable);
        await Advance(TimeSpan.FromSeconds(2));
        await _host.PingStarted.Task.WaitAsync(Limit, Ct);
        _link.Observe(null);
        _link.Observe(HostCallError.Unreachable);
        var loopB = _link.Background;

        late.SetResult(HostCallError.WrongHost);   // loop A's answer arrives now
        await Task.Delay(Settle, Ct);

        Assert.Equal(HostLinkStatus.Reconnecting, _link.Status);
        Assert.Equal([HostLinkStatus.Reconnecting, HostLinkStatus.Online, HostLinkStatus.Reconnecting], _changes);
        _host.Answer((HostCallError?)null);   // loop B goes on pinging and brings it back
        await Advance(TimeSpan.FromSeconds(2));
        await Eventually(() => _link.Status == HostLinkStatus.Online);
        await loopB.WaitAsync(Limit, Ct);
    }

    [Fact]
    public async Task Dispose_stops_the_pings()
    {
        _host.Answer(HostCallError.Unreachable);
        _link.Observe(HostCallError.Unreachable);
        _link.Dispose();

        await Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(0, _host.Pings);
        _link.Observe(HostCallError.Unreachable);   // after Dispose: ignored, no new loop
        await Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(0, _host.Pings);
    }

    // ---- double --------------------------------------------------------------------------------------

    /// <summary>Answers pings from a script (null = answered); after the script, the last answer repeats.</summary>
    private sealed class PingHost(TimeProvider clock) : IHostClient
    {
        private readonly Queue<HostCallError?> _script = new();
        private HostCallError? _last = HostCallError.Unreachable;
        private int _pings;

        public int Pings => Volatile.Read(ref _pings);

        public void Answer(params HostCallError?[] answers)
        {
            foreach (var a in answers) _script.Enqueue(a);
        }

        /// <summary>When set, the next ping waits for this answer and ignores its cancel (an answer already on its way).</summary>
        public TaskCompletionSource<HostCallError?>? HoldNext { get; set; }

        public TaskCompletionSource PingStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<HostCallResult<PingResponse>> PingAsync(CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _pings);
            PingStarted.TrySetResult();
            if (HoldNext is { } held)
            {
                HoldNext = null;
                var late = await held.Task.WaitAsync(Limit, CancellationToken.None);
                return late is { } e ? HostCallResult<PingResponse>.Fail(e) : HostCallResult<PingResponse>.Ok(new PingResponse("Ad Astra"));
            }
            return await Answered();
        }

        private Task<HostCallResult<PingResponse>> Answered()
        {
            HostCallError? answer;
            lock (_script) answer = _script.Count > 0 ? _last = _script.Dequeue() : _last;
            _ = clock;
            return Task.FromResult(answer is { } error
                ? HostCallResult<PingResponse>.Fail(error)
                : HostCallResult<PingResponse>.Ok(new PingResponse("Ad Astra")));
        }

        public Task<HostCallResult<SignInResponse>> SignInAsync(SignInRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<HostCallResult<MyAssessmentsResponse>> MyAssessmentsAsync(string token, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<HostCallResult<AttemptResponse>> StartAttemptAsync(string token, StartAttemptRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<HostCallResult<DraftSavedResponse>> SaveDraftAsync(string token, SaveDraftRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<HostCallResult<SubmissionReceipt>> SubmitAsync(string token, SubmitRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<HostCallResult<ResultsResponse>> ResultsAsync(string token, long attemptId, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
