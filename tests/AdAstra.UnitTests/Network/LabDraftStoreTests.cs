using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using AdAstra.LabClient;
using Xunit;

namespace AdAstra.UnitTests.Network;

/// <summary>
/// P06-13 (s103, owner-approved key scope): the lab PC keeps drafts encrypted at rest. Lab Windows accounts are pooled,
/// so the key is the attempt's own, handed over by the host and held only in memory. Rules under test:
/// <list type="bullet">
/// <item>A draft reads back exactly with its attempt's key; one file per host, attempt and question, overwritten.</item>
/// <item>Nothing readable is written: not the code, not the key, nothing but draft files in the store's folder.</item>
/// <item>A wrong key, a tampered file, or a file moved to another question, attempt or host reads as "no draft"
/// (null), never as someone else's code and never as an exception.</item>
/// <item>Wiped when the attempt is handed in or over; leftovers go a week after their deadline (the deadline is the host's
/// time, the lab PC's clock may be off: s108), or 30 days after the last save when the attempt has no deadline.</item>
/// </list>
/// </summary>
[Trait("Category", "Fast")]
public sealed class LabDraftStoreTests : IDisposable
{
    private const string HostA = "ABCD-EFGH-JKMN-PQRS";
    private const string HostB = "ZZZZ-YYYY-XXXX-WWWW";
    private static readonly DateTime T0 = new(2026, 12, 16, 8, 0, 0, DateTimeKind.Utc);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "adastra-drafts-" + Guid.NewGuid().ToString("N"));
    private readonly Clock _clock = new(T0);
    private readonly LabDraftStore _store;

    public LabDraftStoreTests() => _store = new LabDraftStore(_folder, _clock);

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private sealed class Clock(DateTime now) : TimeProvider
    {
        public DateTime Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => new(Now, TimeSpan.Zero);
    }

    private static string NewKey() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    private AttemptDrafts Open(long attempt, string key, DateTime? deadline = null, string host = HostA) =>
        _store.Open(host, attempt, key, deadline ?? T0.AddHours(2));

    private string[] Files() =>
        Directory.Exists(_folder) ? Directory.GetFiles(_folder, "*", SearchOption.AllDirectories) : [];

    private const string Code = "for i in range(3):\r\n    print(\"héllo ✓\", i)\n";

    // ---- round trip ----------------------------------------------------------------------------------

    [Fact]
    public void A_draft_reads_back_exactly_with_its_attempt_key()
    {
        var key = NewKey();
        using (var drafts = Open(7, key)) drafts.Save(1, Code);

        using var again = Open(7, key);
        Assert.Equal(Code, again.Read(1));
    }

    [Fact]
    public void Saving_again_overwrites_so_each_question_has_one_file()
    {
        using var drafts = Open(7, NewKey());
        drafts.Save(1, "first");
        drafts.Save(1, "second");
        drafts.Save(2, "other");

        Assert.Equal("second", drafts.Read(1));
        Assert.Equal(2, Files().Length);
        Assert.Equal(new Dictionary<int, string> { [1] = "second", [2] = "other" }, drafts.ReadAll());
    }

    [Fact]
    public void A_question_without_a_draft_reads_as_null()
    {
        using var drafts = Open(7, NewKey());
        Assert.Null(drafts.Read(3));
        Assert.Empty(drafts.ReadAll());
    }

    [Fact]
    public void An_empty_draft_is_kept_as_empty_not_as_missing()
    {
        using var drafts = Open(7, NewKey());
        drafts.Save(1, "");
        Assert.Equal("", drafts.Read(1));
    }

    // ---- nothing readable on disk ----------------------------------------------------------------------

    [Fact]
    public void Neither_the_code_nor_the_key_is_on_disk_and_nothing_but_draft_files_is_written()
    {
        var key = NewKey();
        var marker = "SENTINEL_" + Guid.NewGuid().ToString("N");
        using (var drafts = Open(7, key)) drafts.Save(1, "print('" + marker + "')");

        var files = Files();
        var file = Assert.Single(files);
        Assert.EndsWith(".draft", file, StringComparison.Ordinal);
        var bytes = File.ReadAllBytes(file);
        foreach (var needle in new[]
                 {
                     Encoding.UTF8.GetBytes(marker), Encoding.Unicode.GetBytes(marker), Encoding.UTF8.GetBytes(key),
                     Base64Url.DecodeFromChars(key), Encoding.UTF8.GetBytes(HostA),
                 })
            Assert.False(bytes.AsSpan().IndexOf(needle) >= 0, "a plain value was found in the draft file");
        Assert.DoesNotContain(files, f => f.Contains(HostA, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void The_same_code_saved_twice_gives_different_bytes()
    {
        var key = NewKey();
        using var drafts = Open(7, key);
        drafts.Save(1, Code);
        var first = File.ReadAllBytes(Assert.Single(Files()));
        drafts.Save(1, Code);
        var second = File.ReadAllBytes(Assert.Single(Files()));

        Assert.NotEqual(first, second);
    }

    // ---- refused files read as "no draft" --------------------------------------------------------------

    [Fact]
    public void Another_key_reads_nothing()
    {
        using (var drafts = Open(7, NewKey())) drafts.Save(1, Code);

        using var stranger = Open(7, NewKey());
        Assert.Null(stranger.Read(1));
        Assert.Empty(stranger.ReadAll());
    }

    [Fact]
    public void A_changed_byte_anywhere_in_the_file_reads_nothing()
    {
        var key = NewKey();
        using (var drafts = Open(7, key)) drafts.Save(1, Code);
        var file = Assert.Single(Files());
        var original = File.ReadAllBytes(file);

        for (var i = 0; i < original.Length; i++)
        {
            var bytes = (byte[])original.Clone();
            bytes[i] ^= 0x01;
            File.WriteAllBytes(file, bytes);
            using var drafts = Open(7, key);
            Assert.True(drafts.Read(1) is null, $"byte {i} changed and the draft still read");
        }
    }

    [Fact]
    public void A_cut_off_file_reads_nothing()
    {
        var key = NewKey();
        using (var drafts = Open(7, key)) drafts.Save(1, Code);
        var file = Assert.Single(Files());
        var bytes = File.ReadAllBytes(file);
        File.WriteAllBytes(file, bytes[..(bytes.Length / 2)]);

        using var again = Open(7, key);
        Assert.Null(again.Read(1));
    }

    [Fact]
    public void A_file_copied_to_another_question_reads_nothing()
    {
        var key = NewKey();
        using var drafts = Open(7, key);
        drafts.Save(1, Code);
        drafts.Save(2, "x");
        var files = Files().OrderBy(f => f, StringComparer.Ordinal).ToArray();
        var q1 = files.Single(f => Path.GetFileName(f).StartsWith("1", StringComparison.Ordinal));
        var q2 = files.Single(f => Path.GetFileName(f).StartsWith("2", StringComparison.Ordinal));
        File.Copy(q1, q2, overwrite: true);

        Assert.Null(drafts.Read(2));
    }

    [Fact]
    public void A_file_copied_to_another_attempt_or_host_with_the_same_key_reads_nothing()
    {
        var key = NewKey();
        using (var drafts = Open(7, key)) drafts.Save(1, Code);
        var source = Assert.Single(Files());
        using (var other = Open(8, key)) other.Save(1, "x");
        using (var otherHost = Open(7, key, host: HostB)) otherHost.Save(1, "x");
        foreach (var target in Files().Where(f => f != source)) File.Copy(source, target, overwrite: true);

        using var eight = Open(8, key);
        using var hostB = Open(7, key, host: HostB);
        Assert.Null(eight.Read(1));
        Assert.Null(hostB.Read(1));
    }

    [Fact]
    public void The_same_attempt_number_on_two_hosts_keeps_two_drafts()
    {
        var key = NewKey();
        using var a = Open(7, key);
        using var b = Open(7, key, host: HostB);
        a.Save(1, "on A");
        b.Save(1, "on B");

        Assert.Equal(("on A", "on B"), (a.Read(1), b.Read(1)));
    }

    // ---- the key ---------------------------------------------------------------------------------------

    [Theory]
    [InlineData("")]
    [InlineData("not base64url!")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]          // 30 bytes
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]  // 36 bytes
    public void A_key_that_is_not_32_bytes_is_refused(string key) =>
        Assert.ThrowsAny<ArgumentException>(() => _store.Open(HostA, 7, key, null));

    [Fact]
    public void After_dispose_the_drafts_can_no_longer_be_used()
    {
        var drafts = Open(7, NewKey());
        drafts.Dispose();

        Assert.Throws<ObjectDisposedException>(() => drafts.Save(1, Code));
        Assert.Throws<ObjectDisposedException>(() => drafts.Read(1));
    }

    // ---- wipe and sweep --------------------------------------------------------------------------------

    [Fact]
    public void Wipe_removes_this_attempts_drafts_and_leaves_other_attempts_alone()
    {
        var key = NewKey();
        using var mine = Open(7, key);
        using var other = Open(8, NewKey());
        mine.Save(1, "a");
        mine.Save(2, "b");
        other.Save(1, "c");

        mine.Wipe();

        Assert.Null(mine.Read(1));
        Assert.Equal("c", other.Read(1));
        Assert.Single(Files());
    }

    [Fact]
    public void Sweep_removes_drafts_once_their_deadline_and_the_margin_have_passed_and_keeps_the_rest()
    {
        using (var ended = Open(7, NewKey(), deadline: T0.AddHours(1))) ended.Save(1, "a");
        var key = NewKey();
        using (var running = Open(8, key, deadline: T0.AddHours(3))) running.Save(1, "b");

        _clock.Now = T0.AddHours(1) + LabDraftStore.KeepAfterDeadline;
        Assert.Equal(1, _store.Sweep());

        using var still = Open(8, key, deadline: T0.AddHours(3));
        Assert.Equal("b", still.Read(1));
        Assert.Single(Files());
    }

    [Fact]
    public void Sweep_keeps_a_draft_just_before_its_deadline_and_margin_end()
    {
        using (var d = Open(7, NewKey(), deadline: T0.AddHours(1))) d.Save(1, "a");

        _clock.Now = T0.AddHours(1) + LabDraftStore.KeepAfterDeadline - TimeSpan.FromTicks(1);
        Assert.Equal(0, _store.Sweep());
        Assert.Single(Files());
    }

    /// <summary>
    /// P06-22 (s108), clock differences: the deadline is the HOST's time, the sweep runs on the lab PC's clock. Classroom
    /// PCs have no internet time server, and a wrong time zone alone moves UTC by hours. A lab PC whose clock runs 5 hours
    /// ahead, restarted mid-exam, must not delete the drafts of an attempt that is still running on the teacher's PC.
    /// </summary>
    [Theory]
    [InlineData(5)]
    [InlineData(14)]   // the widest time-zone mistake: UTC+14 set where UTC is meant
    [InlineData(72)]   // a clock three days fast
    public void A_lab_pc_whose_clock_runs_ahead_keeps_a_running_attempts_drafts_at_start_up(int hoursAhead)
    {
        var key = NewKey();
        _clock.Now = T0.AddHours(hoursAhead);   // the host's time is T0; the deadline is an hour away there
        using (var d = Open(7, key, deadline: T0.AddHours(1))) d.Save(1, "work in progress");

        Assert.Equal(0, _store.Sweep());   // the app restarted on the lab PC

        using var again = Open(7, key, deadline: T0.AddHours(1));
        Assert.Equal("work in progress", again.Read(1));
    }

    [Fact]
    public void The_margin_after_the_deadline_is_a_week()
    {
        Assert.Equal(TimeSpan.FromDays(7), LabDraftStore.KeepAfterDeadline);
    }

    [Fact]
    public void Without_a_deadline_a_draft_is_kept_30_days_after_its_last_save()
    {
        var key = NewKey();
        using (var d = _store.Open(HostA, 7, key, null)) d.Save(1, "a");
        _clock.Now = T0.AddDays(20);
        using (var d = _store.Open(HostA, 7, key, null)) d.Save(1, "a again");

        _clock.Now = T0.AddDays(20) + LabDraftStore.KeepWithoutDeadline - TimeSpan.FromTicks(1);
        Assert.Equal(0, _store.Sweep());
        _clock.Now = T0.AddDays(20) + LabDraftStore.KeepWithoutDeadline;
        Assert.Equal(1, _store.Sweep());
        Assert.Empty(Files());
    }

    [Fact]
    public void Sweep_removes_files_it_cannot_read_and_leftover_temporary_files()
    {
        using (var d = Open(7, NewKey(), deadline: T0.AddHours(3))) d.Save(1, "kept");
        var kept = Assert.Single(Files());
        var dir = Path.GetDirectoryName(kept)!;
        File.WriteAllBytes(Path.Combine(dir, "2.draft"), [1, 2, 3]);
        File.Copy(kept, Path.Combine(dir, "3.draft.tmp"));   // a whole file left by a crash between write and move

        Assert.Equal(2, _store.Sweep());
        Assert.Single(Files());
    }

    [Fact]
    public void Sweep_on_a_store_that_has_no_folder_yet_does_nothing()
    {
        Assert.Equal(0, _store.Sweep());
        Assert.False(Directory.Exists(_folder));
    }
}
