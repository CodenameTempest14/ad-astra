namespace AdAstra.Application.Network;

/// <summary>
/// One submission waiting on the lab PC to reach the host (P06-14, D-048). The idempotency key is made once, when the
/// student presses Submit, and every send of this submission carries the same key, so a send whose answer was lost and is
/// tried again gets the first receipt back instead of a second submission (s97).
/// </summary>
/// <param name="Sequence">Order of Submit presses in this attempt, from 1; the queue is sent in this order.</param>
public sealed record QueuedSubmission(long Sequence, int QuestionPosition, string Code, Guid IdempotencyKey, DateTime QueuedUtc);

/// <summary>
/// Where one attempt's queued submissions are kept until the host has them. The lab PC's store encrypts them with the
/// attempt's key beside its drafts (<c>AttemptDrafts</c>), so a crash of the lab app loses nothing.
/// </summary>
public interface IOutboxStore
{
    /// <summary>Keeps <paramref name="item"/>; throws when it cannot (the student must then be told it was not queued).</summary>
    void Add(QueuedSubmission item);

    /// <summary>Forgets the submission with this sequence number (the host has it, or refused it for good).</summary>
    void Remove(long sequence);

    /// <summary>Every kept submission, oldest (lowest <see cref="QueuedSubmission.Sequence"/>) first.</summary>
    IReadOnlyList<QueuedSubmission> Pending();
}

/// <summary>A queued submission the host took, with its receipt.</summary>
public sealed record SentSubmission(QueuedSubmission Item, SubmissionReceipt Receipt);

/// <summary>A queued submission the host refused for good (time over, limit reached …), with the host's code and sentence.</summary>
public sealed record RefusedSubmission(QueuedSubmission Item, string Message, string? RefusalCode);

/// <summary>
/// What one <see cref="SubmissionOutbox.SendPendingAsync"/> did. <see cref="StoppedBy"/> is the trouble that stopped it
/// (<see cref="HostCallError.Unreachable"/>, <see cref="HostCallError.WrongHost"/> or <see cref="HostCallError.SignedOut"/>),
/// null when the queue was emptied.
/// </summary>
public sealed record OutboxReport(
    IReadOnlyList<SentSubmission> Sent,
    IReadOnlyList<RefusedSubmission> Refused,
    HostCallError? StoppedBy,
    int StillQueued);

/// <summary>
/// One attempt's submissions on their way to the host (P06-14, D-048). Rules:
/// <list type="bullet">
/// <item><see cref="Enqueue"/> keeps the submission in the store BEFORE anything is sent, so nothing typed is lost to a
/// dropped link or a crash.</item>
/// <item><see cref="SendPendingAsync"/> sends oldest first, one at a time, and never lets a later submission overtake an
/// earlier one: the first that cannot be delivered stops the round and stays, with every later one, for the next.</item>
/// <item>A receipt removes the submission. A host refusal (<see cref="HostCallError.Refused"/>: time over, limit reached,
/// the key used for other code …) removes it too and is reported: sending it again would get the same answer.</item>
/// <item>No answer, the wrong host or a lost session (<see cref="HostCallError.Unreachable"/>, <see cref="HostCallError.WrongHost"/>,
/// <see cref="HostCallError.SignedOut"/>) keep it; the next round sends it again with the SAME key.</item>
/// <item>Only one round runs at a time; a second call waits for the first and then sends whatever is left.</item>
/// </list>
/// The host's clock decides what is in time: a submission that reaches the host after the deadline is refused there.
/// </summary>
public sealed class SubmissionOutbox(IHostClient client, long attemptId, IOutboxStore store, TimeProvider clock)
{
    /// <summary>What a student reads when the host refused without its own sentence.</summary>
    public const string UnexplainedRefusal = "The teacher's PC refused the submission. Ask your teacher.";

    private readonly Lock _enqueueLock = new();
    private readonly SemaphoreSlim _round = new(1, 1);
    private long _lastSequence;

    public long AttemptId { get; } = attemptId;

    /// <summary>How many submissions are waiting for the host.</summary>
    public int Count => store.Pending().Count;

    /// <summary>Keeps one Submit press with a new idempotency key; sends nothing (call <see cref="SendPendingAsync"/>).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The question position is below 1.</exception>
    public QueuedSubmission Enqueue(int questionPosition, string code)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(questionPosition, 1);
        ArgumentNullException.ThrowIfNull(code);
        lock (_enqueueLock)
        {
            // After a restart the store may still hold submissions: continue after the highest, so order is kept.
            var highest = store.Pending().Select(i => i.Sequence).DefaultIfEmpty(0).Max();
            var item = new QueuedSubmission(Math.Max(highest, _lastSequence) + 1, questionPosition, code, Guid.NewGuid(),
                clock.GetUtcNow().UtcDateTime);
            store.Add(item);   // kept before anything is sent; a failure here reaches the caller
            _lastSequence = item.Sequence;
            return item;
        }
    }

    /// <summary>Sends what is waiting, oldest first, until the queue is empty or a send cannot be delivered.</summary>
    /// <exception cref="OperationCanceledException">The caller cancelled; what was not delivered stays queued.</exception>
    public async Task<OutboxReport> SendPendingAsync(string token, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(token);
        await _round.WaitAsync(cancellationToken);
        try
        {
            var sent = new List<SentSubmission>();
            var refused = new List<RefusedSubmission>();
            // Always the oldest still waiting, read again each time: a Submit pressed during the round joins it in order.
            while (store.Pending() is [var next, ..])
            {
                cancellationToken.ThrowIfCancellationRequested();
                var answer = await client.SubmitAsync(token,
                    new SubmitRequest(AttemptId, next.QuestionPosition, next.Code, next.IdempotencyKey), cancellationToken);

                if (answer.Value is { } receipt)
                {
                    store.Remove(next.Sequence);
                    sent.Add(new SentSubmission(next, receipt));
                }
                else if (answer.Error == HostCallError.Refused)
                {
                    store.Remove(next.Sequence);
                    refused.Add(new RefusedSubmission(next, answer.Message ?? UnexplainedRefusal, answer.RefusalCode));
                }
                else
                {
                    return new OutboxReport(sent, refused, answer.Error, store.Pending().Count);
                }
            }
            return new OutboxReport(sent, refused, null, 0);
        }
        finally
        {
            _round.Release();
        }
    }
}
