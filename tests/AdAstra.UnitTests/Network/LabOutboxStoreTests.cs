using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using AdAstra.Application.Network;
using AdAstra.LabClient;
using Xunit;

namespace AdAstra.UnitTests.Network;

/// <summary>
/// P06-14 (s105): the lab PC keeps queued submissions (<see cref="SubmissionOutbox"/>) beside the drafts, encrypted with
/// the attempt's own key like them (P06-13, SECURITY.md §13), so a crash of the lab app loses nothing that was pressed.
/// Rules under test:
/// <list type="bullet">
/// <item>A queued submission reads back exactly (question, code, key, time), also after the app is opened again.</item>
/// <item>Nothing readable on disk: not the code, not the idempotency key.</item>
/// <item>Oldest first by number (10 after 2, not before).</item>
/// <item>A wrong key, a renamed file or a file moved to another attempt reads as nothing, never as someone else's submission.</item>
/// <item>Wipe (hand-in) removes drafts but NOT submissions still waiting for the host; the sweep treats them like drafts.</item>
/// </list>
/// </summary>
[Trait("Category", "Fast")]
public sealed class LabOutboxStoreTests : IDisposable
{
    private const string Host = "ABCD-EFGH-JKMN-PQRS";
    private static readonly DateTime T0 = new(2026, 12, 16, 9, 0, 0, DateTimeKind.Utc);
    private const string Code = "print(\"héllo ✓\")\r\nprint(2)\n";

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "adastra-outbox-" + Guid.NewGuid().ToString("N"));
    private readonly Clock _clock = new(T0);
    private readonly LabDraftStore _store;

    public LabOutboxStoreTests() => _store = new LabDraftStore(_folder, _clock);

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private static string NewKey() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    private AttemptDrafts Open(long attempt, string key, DateTime? deadline = null) => _store.Open(Host, attempt, key, deadline ?? T0.AddHours(2));

    private string[] Files() => Directory.Exists(_folder) ? Directory.GetFiles(_folder, "*", SearchOption.AllDirectories) : [];

    private static QueuedSubmission Item(long sequence, int position = 1, string code = Code) =>
        new(sequence, position, code, Guid.NewGuid(), T0.AddSeconds(sequence));

    [Fact]
    public void A_queued_submission_reads_back_exactly_also_after_the_app_is_opened_again()
    {
        var key = NewKey();
        var item = Item(1, position: 3);
        using (var drafts = Open(7, key)) drafts.Add(item);

        using var reopened = Open(7, key);
        Assert.Equal([item], reopened.Pending());
    }

    [Fact]
    public void Nothing_readable_is_written_not_the_code_and_not_the_key()
    {
        var item = Item(1, code: "SECRET_CODE_TEXT");
        using (var drafts = Open(7, NewKey())) drafts.Add(item);

        var bytes = File.ReadAllBytes(Assert.Single(Files()));
        foreach (var plain in new[] { "SECRET_CODE_TEXT", item.IdempotencyKey.ToString(), item.IdempotencyKey.ToString("N") })
        {
            Assert.DoesNotContain(plain, Encoding.UTF8.GetString(bytes), StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(plain, Encoding.Unicode.GetString(bytes), StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void Pending_is_oldest_first_by_number_not_by_name()
    {
        using var drafts = Open(7, NewKey());
        var ten = Item(10);
        var two = Item(2);
        var one = Item(1);
        drafts.Add(ten);
        drafts.Add(two);
        drafts.Add(one);

        Assert.Equal([one, two, ten], drafts.Pending());
    }

    [Fact]
    public void Remove_forgets_only_that_one()
    {
        using var drafts = Open(7, NewKey());
        var a = Item(1);
        var b = Item(2);
        drafts.Add(a);
        drafts.Add(b);

        drafts.Remove(1);
        drafts.Remove(99);   // not there: nothing happens

        Assert.Equal([b], drafts.Pending());
        Assert.Single(Files());
    }

    [Fact]
    public void Another_key_reads_nothing()
    {
        using (var drafts = Open(7, NewKey())) drafts.Add(Item(1));
        using var stranger = Open(7, NewKey());
        Assert.Empty(stranger.Pending());
    }

    [Fact]
    public void A_file_renamed_to_another_number_or_moved_to_another_attempt_reads_as_nothing()
    {
        var key = NewKey();
        using (var drafts = Open(7, key)) drafts.Add(Item(1));
        var file = Assert.Single(Files());
        File.Move(file, Path.Combine(Path.GetDirectoryName(file)!, "2" + Path.GetExtension(file)));

        using (var same = Open(7, key)) Assert.Empty(same.Pending());

        var moved = Assert.Single(Files());
        var other = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(moved))!, "8");
        Directory.CreateDirectory(other);
        File.Move(moved, Path.Combine(other, "1" + Path.GetExtension(moved)));
        using var attempt8 = Open(8, key);   // the same key on purpose: only the binding can refuse it
        Assert.Empty(attempt8.Pending());
    }

    [Fact]
    public void Queued_submissions_are_not_drafts_and_drafts_are_not_queued_submissions()
    {
        using var drafts = Open(7, NewKey());
        drafts.Save(1, "draft");
        drafts.Add(Item(1, code: "queued"));

        Assert.Equal(new Dictionary<int, string> { [1] = "draft" }, drafts.ReadAll());
        Assert.Equal("queued", Assert.Single(drafts.Pending()).Code);
    }

    [Fact]
    public void Wipe_at_hand_in_removes_the_drafts_but_keeps_what_still_waits_for_the_host()
    {
        var key = NewKey();
        var item = Item(1);
        using (var drafts = Open(7, key))
        {
            drafts.Save(1, "draft");
            drafts.Add(item);
            drafts.Wipe();
            Assert.Null(drafts.Read(1));
        }

        using var reopened = Open(7, key);
        Assert.Equal([item], reopened.Pending());
        Assert.Single(Files());
    }

    [Fact]
    public void Wipe_with_nothing_waiting_leaves_no_folder_behind()
    {
        using var drafts = Open(7, NewKey());
        drafts.Save(1, "draft");
        drafts.Add(Item(1));
        drafts.Remove(1);

        drafts.Wipe();

        Assert.Empty(Files());
        Assert.DoesNotContain(Directory.GetDirectories(_folder, "*", SearchOption.AllDirectories), d => Path.GetFileName(d) == "7");
    }

    [Fact]
    public void The_sweep_keeps_a_waiting_submission_until_the_deadline_and_margin_and_removes_it_after()
    {
        using (var drafts = Open(7, NewKey(), deadline: T0.AddHours(1))) drafts.Add(Item(1));

        _clock.Now = T0.AddHours(1) + LabDraftStore.KeepAfterDeadline - TimeSpan.FromTicks(1);
        Assert.Equal(0, _store.Sweep());
        Assert.Single(Files());

        _clock.Now = T0.AddHours(1) + LabDraftStore.KeepAfterDeadline;
        Assert.Equal(1, _store.Sweep());
        Assert.Empty(Files());
    }

    /// <summary>P06-22 (s108): a submission queued while the cable was out survives a restart on a lab PC whose clock runs ahead.</summary>
    [Fact]
    public void A_lab_pc_whose_clock_runs_ahead_keeps_a_queued_submission_at_start_up()
    {
        var key = NewKey();
        _clock.Now = T0.AddHours(5);
        using (var drafts = Open(7, key, deadline: T0.AddHours(1))) drafts.Add(Item(1));

        Assert.Equal(0, _store.Sweep());

        using var again = Open(7, key, deadline: T0.AddHours(1));
        Assert.Equal(1, Assert.Single(again.Pending()).Sequence);
    }

    [Fact]
    public void The_sweep_removes_a_queued_file_it_cannot_read_and_a_leftover_temporary_one()
    {
        using (var drafts = Open(7, NewKey())) drafts.Add(Item(1));
        var kept = Assert.Single(Files());
        var dir = Path.GetDirectoryName(kept)!;
        var extension = Path.GetExtension(kept);
        File.WriteAllBytes(Path.Combine(dir, "2" + extension), [1, 2, 3]);
        File.Copy(kept, Path.Combine(dir, "3" + extension + ".tmp"));

        Assert.Equal(2, _store.Sweep());
        Assert.Equal([kept], Files());
    }

    [Fact]
    public void A_closed_store_refuses_queue_work()
    {
        var drafts = Open(7, NewKey());
        drafts.Dispose();
        Assert.Throws<ObjectDisposedException>(() => drafts.Add(Item(1)));
        Assert.Throws<ObjectDisposedException>(() => drafts.Pending());
        Assert.Throws<ObjectDisposedException>(() => drafts.Remove(1));
    }

    [Fact]
    public async Task The_outbox_over_the_real_store_continues_its_numbers_after_a_restart()
    {
        var key = NewKey();
        using (var drafts = Open(7, key))
            new SubmissionOutbox(new UnusedHost(), 7, drafts, _clock).Enqueue(1, "first");

        using var reopened = Open(7, key);
        var outbox = new SubmissionOutbox(new UnusedHost(), 7, reopened, _clock);
        var second = outbox.Enqueue(2, "second");

        Assert.Equal(2, second.Sequence);
        Assert.Equal(["first", "second"], reopened.Pending().Select(i => i.Code));
        await Task.CompletedTask;
    }

    private sealed class Clock(DateTime now) : TimeProvider
    {
        public DateTime Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => new(Now, TimeSpan.Zero);
    }

    private sealed class UnusedHost : IHostClient
    {
        public Task<HostCallResult<PingResponse>> PingAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<HostCallResult<SignInResponse>> SignInAsync(SignInRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<HostCallResult<MyAssessmentsResponse>> MyAssessmentsAsync(string token, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<HostCallResult<AttemptResponse>> StartAttemptAsync(string token, StartAttemptRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<HostCallResult<DraftSavedResponse>> SaveDraftAsync(string token, SaveDraftRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<HostCallResult<SubmissionReceipt>> SubmitAsync(string token, SubmitRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<HostCallResult<ResultsResponse>> ResultsAsync(string token, long attemptId, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
