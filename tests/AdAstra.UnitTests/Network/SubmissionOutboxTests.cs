using AdAstra.Application.Network;
using Xunit;

namespace AdAstra.UnitTests.Network;

/// <summary>
/// P06-14 (s105): the lab PC's queue of submissions (<see cref="SubmissionOutbox"/>). Rules under test:
/// <list type="bullet">
/// <item>A Submit press is kept in the store before anything is sent, with its own idempotency key and the next sequence.</item>
/// <item>A round sends oldest first and never lets a later submission overtake an earlier one.</item>
/// <item>No answer, the wrong host or a lost session stop the round and keep that submission and every later one; the next
/// round sends them again with the SAME key (the host then answers with the first receipt, D-048).</item>
/// <item>A host refusal is final: removed, reported with the host's code and sentence, and the round goes on.</item>
/// <item>One round at a time: two rounds never send one submission twice.</item>
/// </list>
/// The host's side of a re-sent key is proven over the real link (<c>OutboxOverTheLinkTests</c>).
/// </summary>
[Trait("Category", "Fast")]
public sealed class SubmissionOutboxTests
{
    private const long Attempt = 41;
    private const string Token = "session-token";
    private static readonly DateTime T0 = new(2026, 12, 16, 9, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);   // s104 lesson: a test that waits needs its own timeout

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly MemoryStore _store = new();
    private readonly FakeHost _host = new();
    private readonly Clock _clock = new(T0);

    private SubmissionOutbox Outbox() => new(_host, Attempt, _store, _clock);

    // ---- enqueue -------------------------------------------------------------------------------------

    [Fact]
    public void A_submit_is_kept_in_the_store_before_anything_is_sent()
    {
        var outbox = Outbox();
        var item = outbox.Enqueue(2, "print(1)");

        Assert.Equal(new QueuedSubmission(1, 2, "print(1)", item.IdempotencyKey, T0), item);
        Assert.NotEqual(Guid.Empty, item.IdempotencyKey);
        Assert.Equal([item], _store.Pending());
        Assert.Equal(1, outbox.Count);
        Assert.Empty(_host.Sent);
    }

    [Fact]
    public void Each_submit_gets_its_own_key_and_the_next_sequence()
    {
        var outbox = Outbox();
        var a = outbox.Enqueue(1, "a");
        _clock.Now = T0.AddMinutes(1);
        var b = outbox.Enqueue(1, "a");

        Assert.Equal((1L, 2L), (a.Sequence, b.Sequence));
        Assert.NotEqual(a.IdempotencyKey, b.IdempotencyKey);
        Assert.Equal(T0.AddMinutes(1), b.QueuedUtc);
    }

    [Fact]
    public void After_a_restart_the_sequence_continues_after_what_the_store_still_holds()
    {
        _store.Add(new QueuedSubmission(7, 1, "old", Guid.NewGuid(), T0));
        var item = Outbox().Enqueue(1, "new");
        Assert.Equal(8, item.Sequence);
    }

    [Fact]
    public async Task The_sequence_never_goes_back_after_the_queue_is_emptied()
    {
        var outbox = Outbox();
        outbox.Enqueue(1, "a");
        await outbox.SendPendingAsync(Token, Ct);
        Assert.Equal(2, outbox.Enqueue(1, "b").Sequence);
    }

    [Fact]
    public void When_the_store_cannot_keep_it_the_submit_fails_and_nothing_is_sent()
    {
        _store.FailAdd = true;
        var outbox = Outbox();
        Assert.Throws<IOException>(() => outbox.Enqueue(1, "a"));
        Assert.Equal(0, outbox.Count);
        Assert.Empty(_host.Sent);
    }

    [Fact]
    public void A_missing_code_or_a_position_below_one_is_refused()
    {
        var outbox = Outbox();
        Assert.Throws<ArgumentNullException>(() => outbox.Enqueue(1, null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => outbox.Enqueue(0, "a"));
        Assert.Empty(_store.Pending());
    }

    // ---- sending -------------------------------------------------------------------------------------

    [Fact]
    public async Task A_round_sends_oldest_first_with_the_token_attempt_and_each_key()
    {
        var outbox = Outbox();
        var items = new[] { outbox.Enqueue(2, "two"), outbox.Enqueue(1, "one"), outbox.Enqueue(2, "two again") };

        var report = await outbox.SendPendingAsync(Token, Ct);

        Assert.Equal(
            items.Select(i => (Token, new SubmitRequest(Attempt, i.QuestionPosition, i.Code, i.IdempotencyKey))),
            _host.Sent);
        Assert.Equal(items, report.Sent.Select(s => s.Item));
        Assert.Equal(_host.Receipts, report.Sent.Select(s => s.Receipt));
        Assert.Empty(report.Refused);
        Assert.Null(report.StoppedBy);
        Assert.Equal(0, report.StillQueued);
        Assert.Empty(_store.Pending());
    }

    [Fact]
    public async Task An_empty_queue_sends_nothing()
    {
        var report = await Outbox().SendPendingAsync(Token, Ct);
        Assert.Empty(_host.Sent);
        Assert.Empty(report.Sent);
        Assert.Empty(report.Refused);
        Assert.Null(report.StoppedBy);
        Assert.Equal(0, report.StillQueued);
    }

    [Theory]
    [InlineData(HostCallError.Unreachable)]
    [InlineData(HostCallError.WrongHost)]
    [InlineData(HostCallError.SignedOut)]
    public async Task Trouble_stops_the_round_and_keeps_that_submission_and_every_later_one(HostCallError trouble)
    {
        var outbox = Outbox();
        var first = outbox.Enqueue(1, "a");
        var second = outbox.Enqueue(1, "b");
        var third = outbox.Enqueue(2, "c");
        _host.Script(null, trouble, null);   // the third would be taken: it must not even be tried

        var report = await outbox.SendPendingAsync(Token, Ct);

        Assert.Equal([first], report.Sent.Select(s => s.Item));
        Assert.Equal(trouble, report.StoppedBy);
        Assert.Equal(2, report.StillQueued);
        Assert.Equal(2, _host.Sent.Count);
        Assert.Equal([second, third], _store.Pending());
        Assert.Equal(2, outbox.Count);
    }

    [Fact]
    public async Task The_next_round_sends_the_kept_ones_again_with_the_same_keys_in_the_same_order()
    {
        var outbox = Outbox();
        var first = outbox.Enqueue(1, "a");
        var second = outbox.Enqueue(1, "b");
        _host.Script(HostCallError.Unreachable);   // e.g. it arrived but the answer was lost
        await outbox.SendPendingAsync(Token, Ct);

        var report = await outbox.SendPendingAsync(Token, Ct);

        Assert.Equal([first.IdempotencyKey, first.IdempotencyKey, second.IdempotencyKey],
            _host.Sent.Select(s => s.Request.IdempotencyKey));
        Assert.Equal([first, second], report.Sent.Select(s => s.Item));
        Assert.Null(report.StoppedBy);
        Assert.Empty(_store.Pending());
    }

    [Fact]
    public async Task A_refusal_is_final_reported_with_the_hosts_code_and_sentence_and_the_round_goes_on()
    {
        var outbox = Outbox();
        var first = outbox.Enqueue(1, "a");
        var refused = outbox.Enqueue(1, "b");
        var third = outbox.Enqueue(2, "c");
        _host.Script(null, HostCallError.Refused, null);
        _host.RefusalMessage = "The time for this assessment is over.";
        _host.RefusalCode = HostRefusalCodes.AssessmentEnded;

        var report = await outbox.SendPendingAsync(Token, Ct);

        Assert.Equal([first, third], report.Sent.Select(s => s.Item));
        Assert.Equal([new RefusedSubmission(refused, "The time for this assessment is over.", HostRefusalCodes.AssessmentEnded)], report.Refused);
        Assert.Null(report.StoppedBy);
        Assert.Equal(0, report.StillQueued);
        Assert.Empty(_store.Pending());
        Assert.Equal(3, _host.Sent.Count);
    }

    [Fact]
    public async Task A_refusal_without_the_hosts_sentence_gets_a_plain_one()
    {
        var outbox = Outbox();
        var item = outbox.Enqueue(1, "a");
        _host.Script(HostCallError.Refused);

        var report = await outbox.SendPendingAsync(Token, Ct);

        Assert.Equal([new RefusedSubmission(item, SubmissionOutbox.UnexplainedRefusal, null)], report.Refused);
    }

    [Fact]
    public async Task A_submit_pressed_during_a_round_is_sent_in_that_round_after_the_earlier_ones()
    {
        var outbox = Outbox();
        var first = outbox.Enqueue(1, "a");
        QueuedSubmission? late = null;
        _host.OnSend = () => { if (late is null) late = outbox.Enqueue(2, "late"); };

        var report = await outbox.SendPendingAsync(Token, Ct);

        Assert.Equal([first, late!], report.Sent.Select(s => s.Item));
        Assert.Empty(_store.Pending());
    }

    [Fact]
    public async Task Two_rounds_at_once_never_send_one_submission_twice()
    {
        var outbox = Outbox();
        var items = new[] { outbox.Enqueue(1, "a"), outbox.Enqueue(1, "b"), outbox.Enqueue(2, "c") };
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _host.Hold = hold.Task;

        var roundA = outbox.SendPendingAsync(Token, Ct);
        var roundB = outbox.SendPendingAsync(Token, Ct);
        await _host.FirstSendStarted.Task.WaitAsync(Limit, Ct);
        hold.SetResult();
        var reports = await Task.WhenAll(roundA, roundB).WaitAsync(Limit, Ct);

        Assert.Equal(items.Select(i => i.IdempotencyKey), _host.Sent.Select(s => s.Request.IdempotencyKey));
        Assert.Equal(items, reports.SelectMany(r => r.Sent).Select(s => s.Item).OrderBy(i => i.Sequence));
        Assert.Empty(_store.Pending());
    }

    [Fact]
    public async Task A_cancelled_round_throws_and_keeps_the_submission()
    {
        var outbox = Outbox();
        var item = outbox.Enqueue(1, "a");
        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => outbox.SendPendingAsync(Token, cancel.Token));
        Assert.Equal([item], _store.Pending());
    }

    // ---- doubles -------------------------------------------------------------------------------------

    private sealed class Clock(DateTime now) : TimeProvider
    {
        public DateTime Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => new(Now, TimeSpan.Zero);
    }

    private sealed class MemoryStore : IOutboxStore
    {
        private readonly List<QueuedSubmission> _items = [];
        public bool FailAdd { get; set; }

        public void Add(QueuedSubmission item)
        {
            if (FailAdd) throw new IOException("disk full");
            lock (_items) _items.Add(item);
        }

        public void Remove(long sequence)
        {
            lock (_items) _items.RemoveAll(i => i.Sequence == sequence);
        }

        public IReadOnlyList<QueuedSubmission> Pending()
        {
            lock (_items) return [.. _items.OrderBy(i => i.Sequence)];
        }
    }

    /// <summary>A host that takes every submission unless scripted otherwise; records what was sent, in order.</summary>
    private sealed class FakeHost : IHostClient
    {
        private readonly Queue<HostCallError?> _script = new();
        private int _number;

        public List<(string Token, SubmitRequest Request)> Sent { get; } = [];
        public List<SubmissionReceipt> Receipts { get; } = [];
        public string? RefusalMessage { get; set; }
        public string? RefusalCode { get; set; }
        public Action? OnSend { get; set; }
        public Task? Hold { get; set; }
        public TaskCompletionSource FirstSendStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>The next answers in order (null = take it); after the script, every send is taken.</summary>
        public void Script(params HostCallError?[] answers)
        {
            foreach (var a in answers) _script.Enqueue(a);
        }

        public async Task<HostCallResult<SubmissionReceipt>> SubmitAsync(string token, SubmitRequest request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            lock (Sent) Sent.Add((token, request));
            FirstSendStarted.TrySetResult();
            if (Hold is { } hold) await hold.WaitAsync(Limit, cancellationToken);
            OnSend?.Invoke();
            var answer = _script.Count > 0 ? _script.Dequeue() : null;
            if (answer is { } error)
                return HostCallResult<SubmissionReceipt>.Fail(error, error == HostCallError.Refused ? RefusalMessage : null,
                    error == HostCallError.Refused ? RefusalCode : null);
            var receipt = new SubmissionReceipt(1000 + ++_number, _number, T0);
            Receipts.Add(receipt);
            return HostCallResult<SubmissionReceipt>.Ok(receipt);
        }

        public Task<HostCallResult<PingResponse>> PingAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<HostCallResult<SignInResponse>> SignInAsync(SignInRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<HostCallResult<MyAssessmentsResponse>> MyAssessmentsAsync(string token, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<HostCallResult<AttemptResponse>> StartAttemptAsync(string token, StartAttemptRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<HostCallResult<DraftSavedResponse>> SaveDraftAsync(string token, SaveDraftRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<HostCallResult<ResultsResponse>> ResultsAsync(string token, long attemptId, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
