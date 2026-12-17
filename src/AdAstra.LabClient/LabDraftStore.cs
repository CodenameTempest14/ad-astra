using System.Buffers.Binary;
using System.Buffers.Text;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AdAstra.Application.Network;

namespace AdAstra.LabClient;

/// <summary>
/// The lab PC's encrypted drafts (P06-13, s103; key scope approved by the owner). Lab Windows accounts are pooled
/// (a student picks any numbered account), so nothing on the lab PC can tell one student from the next and DPAPI
/// "current user" would let the next student read the last one's drafts. The key therefore comes from the host: each
/// attempt has its own 32 random bytes (<see cref="Application.Network.AttemptResponse.DraftKey"/>), sent only to the
/// attempt's student, held only in memory here and never written to disk.
/// <para>Layout: <c>{folder}/{host tag}/{attempt id}/{question position}.draft</c>; the host tag is a hash of the
/// connection code, so the code itself is not in any path. A file is <c>version (1) | expires UTC ticks (8) | nonce (12)
/// | tag (16) | AES-256-GCM ciphertext</c>; the host, attempt, question, version and expiry are bound in as associated
/// data, so a file moved to another question, attempt or host, or with its expiry edited, does not open.</para>
/// <para>Beside the drafts: the attempt's queued submissions (P06-14, s105), <c>{sequence}.outbox</c>, the same file format
/// bound to host, attempt and number (<see cref="AttemptDrafts"/> as <see cref="IOutboxStore"/>).</para>
/// <para>Nothing else is written: no token, no password, no key, no file names that say who the student is.</para>
/// </summary>
public sealed class LabDraftStore(string folder, TimeProvider clock)
{
    /// <summary>How long a draft of an attempt without a deadline is kept after its last save.</summary>
    public static readonly TimeSpan KeepWithoutDeadline = TimeSpan.FromDays(30);

    /// <summary>
    /// How long a draft or queued submission is kept after the attempt's deadline (P06-22, s108). The deadline is the HOST's
    /// time and the sweep runs on the lab PC's clock, which may be hours or days off (no internet time server in a classroom;
    /// a wrong time zone alone moves UTC by up to 14 hours). Without this margin a lab PC whose clock runs ahead deleted a
    /// running attempt's work at start-up. The files stay unreadable without the attempt's key, so keeping them longer
    /// costs only disk space.
    /// </summary>
    public static readonly TimeSpan KeepAfterDeadline = TimeSpan.FromDays(7);

    internal const string Extension = ".draft";
    internal const string TempExtension = ".draft.tmp";
    internal const string OutboxExtension = ".outbox";
    internal const string OfflineExtension = ".offline";
    internal const string TempSuffix = ".tmp";

    public string Folder { get; } = folder;

    /// <summary>
    /// Opens one attempt's drafts with the key the host handed over. <paramref name="deadlineUtc"/> is the attempt's
    /// deadline (host time): drafts are swept a week after it (<see cref="KeepAfterDeadline"/>; none = 30 days after the last save).
    /// </summary>
    /// <exception cref="ArgumentException">The key is not 32 bytes of base64url, or the connection code is empty.</exception>
    public AttemptDrafts Open(string connectionCode, long attemptId, string draftKey, DateTime? deadlineUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionCode);
        ArgumentNullException.ThrowIfNull(draftKey);
        byte[] key;
        try
        {
            key = Base64Url.DecodeFromChars(draftKey);
        }
        catch (FormatException e)
        {
            throw new ArgumentException("The draft key is not base64url.", nameof(draftKey), e);
        }
        if (key.Length != DraftFile.KeyBytes)
        {
            CryptographicOperations.ZeroMemory(key);
            throw new ArgumentException($"The draft key must be {DraftFile.KeyBytes} bytes.", nameof(draftKey));
        }

        var host = connectionCode.Trim().ToUpperInvariant();
        var directory = Path.Combine(Folder, HostTag(host), attemptId.ToString(CultureInfo.InvariantCulture));
        return new AttemptDrafts(directory, host, attemptId, key, deadlineUtc, clock);
    }

    /// <summary>
    /// Deletes every draft whose expiry has passed, every file it cannot read the header of, and leftover temporary
    /// files; then empty folders. Needs no key (the expiry is outside the ciphertext, bound in as associated data).
    /// Returns how many files were deleted.
    /// </summary>
    public int Sweep()
    {
        if (!Directory.Exists(Folder)) return 0;
        var now = clock.GetUtcNow().UtcDateTime;
        var deleted = 0;
        foreach (var file in Directory.EnumerateFiles(Folder, "*", SearchOption.AllDirectories).ToList())
        {
            var keep = (file.EndsWith(Extension, StringComparison.OrdinalIgnoreCase)
                        || file.EndsWith(OutboxExtension, StringComparison.OrdinalIgnoreCase)
                        || file.EndsWith(OfflineExtension, StringComparison.OrdinalIgnoreCase))
                       && DraftFile.ExpiresUtc(file) is { } expires && now < expires;
            if (keep) continue;
            File.Delete(file);
            deleted++;
        }

        foreach (var dir in Directory.EnumerateDirectories(Folder, "*", SearchOption.AllDirectories)
                     .OrderByDescending(d => d.Length).ToList())
            if (!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir);
        return deleted;
    }

    private static string HostTag(string host) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(host)))[..16].ToLowerInvariant();
}

/// <summary>One attempt's drafts, opened with the attempt's key. Dispose clears the key from memory.</summary>
public sealed class AttemptDrafts : IOutboxStore, IDisposable
{
    private readonly string _directory;
    private readonly string _host;
    private readonly long _attemptId;
    private readonly byte[] _key;
    private readonly DateTime? _deadlineUtc;
    private readonly TimeProvider _clock;
    private bool _disposed;

    internal AttemptDrafts(string directory, string host, long attemptId, byte[] key, DateTime? deadlineUtc, TimeProvider clock)
    {
        _directory = directory;
        _host = host;
        _attemptId = attemptId;
        _key = key;
        _deadlineUtc = deadlineUtc;
        _clock = clock;
    }

    /// <summary>Encrypts and keeps one question's code, replacing the earlier draft in one step (write, then move).</summary>
    public void Save(int questionPosition, string code)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(code);
        var expires = ExpiresUtc();
        var bytes = DraftFile.Seal(_key, Bound(questionPosition), expires, code);

        Directory.CreateDirectory(_directory);
        var path = PathOf(questionPosition);
        var temp = path[..^LabDraftStore.Extension.Length] + LabDraftStore.TempExtension;
        File.WriteAllBytes(temp, bytes);
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>The question's draft, or null when there is none or it does not open with this attempt's key.</summary>
    public string? Read(int questionPosition)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var path = PathOf(questionPosition);
        if (!File.Exists(path)) return null;
        return DraftFile.Open(_key, Bound(questionPosition), File.ReadAllBytes(path));
    }

    /// <summary>Every draft of this attempt that opens with its key, by question position.</summary>
    public IReadOnlyDictionary<int, string> ReadAll()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var drafts = new SortedDictionary<int, string>();
        if (!Directory.Exists(_directory)) return drafts;
        foreach (var file in Directory.EnumerateFiles(_directory, "*" + LabDraftStore.Extension))
        {
            if (!int.TryParse(Path.GetFileNameWithoutExtension(file), NumberStyles.None, CultureInfo.InvariantCulture, out var position))
                continue;
            if (Read(position) is { } code) drafts[position] = code;
        }
        return drafts;
    }

    /// <summary>
    /// Deletes this attempt's drafts (handed in, or over). Queued submissions stay (P06-14, s105): they are work the student
    /// already handed in that has not reached the host yet; they leave when the host answers, or with the sweep.
    /// </summary>
    public void Wipe()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!Directory.Exists(_directory)) return;
        foreach (var file in Directory.EnumerateFiles(_directory).ToList())
            if (!file.EndsWith(LabDraftStore.OutboxExtension, StringComparison.OrdinalIgnoreCase)
                && !file.EndsWith(LabDraftStore.OfflineExtension, StringComparison.OrdinalIgnoreCase)) File.Delete(file);
        if (!Directory.EnumerateFileSystemEntries(_directory).Any()) Directory.Delete(_directory);
    }

    // ---- queued submissions (P06-14, s105): IOutboxStore --------------------------------------------------

    /// <summary>
    /// Keeps one queued submission, encrypted like a draft and bound to its number (<c>{sequence}.outbox</c>), so a file
    /// renamed to another number, moved to another attempt or host, or opened with another key reads as nothing.
    /// </summary>
    public void Add(QueuedSubmission item)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(item);
        var expires = ExpiresUtc();
        var payload = JsonSerializer.Serialize(new OutboxPayload(item.QuestionPosition, item.Code, item.IdempotencyKey, item.QueuedUtc));
        var bytes = DraftFile.Seal(_key, OutboxBound(item.Sequence), expires, payload);

        Directory.CreateDirectory(_directory);
        var path = OutboxPathOf(item.Sequence);
        var temp = path + LabDraftStore.TempSuffix;
        File.WriteAllBytes(temp, bytes);
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>Forgets one queued submission (the host has it, or refused it for good); nothing happens when it is not there.</summary>
    public void Remove(long sequence)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        File.Delete(OutboxPathOf(sequence));   // no error when the file does not exist
    }

    /// <summary>Every queued submission of this attempt that opens with its key, lowest number first.</summary>
    public IReadOnlyList<QueuedSubmission> Pending()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var items = new List<QueuedSubmission>();
        if (!Directory.Exists(_directory)) return items;
        foreach (var file in Directory.EnumerateFiles(_directory, "*" + LabDraftStore.OutboxExtension))
        {
            if (!long.TryParse(Path.GetFileNameWithoutExtension(file), NumberStyles.None, CultureInfo.InvariantCulture, out var sequence))
                continue;
            if (DraftFile.Open(_key, OutboxBound(sequence), File.ReadAllBytes(file)) is not { } json) continue;
            if (ReadPayload(json) is { } p)
                items.Add(new QueuedSubmission(sequence, p.Position, p.Code, p.Key, DateTime.SpecifyKind(p.QueuedUtc, DateTimeKind.Utc)));
        }
        items.Sort((a, b) => a.Sequence.CompareTo(b.Sequence));
        return items;
    }

    private static OutboxPayload? ReadPayload(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<OutboxPayload>(json) is { Code: not null } p ? p : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record OutboxPayload(int Position, string Code, Guid Key, DateTime QueuedUtc);

    private string OutboxPathOf(long sequence) =>
        Path.Combine(_directory, sequence.ToString(CultureInfo.InvariantCulture) + LabDraftStore.OutboxExtension);

    private string OutboxBound(long sequence) =>
        string.Create(CultureInfo.InvariantCulture, $"AdAstra.LabOutbox\0{_host}\0{_attemptId}\0{sequence}");

    // ---- the offline attempt's record (P06-17, s114) ------------------------------------------------------

    /// <summary>
    /// Keeps the offline attempt's record (<c>attempt.offline</c>: start time, deadline …) encrypted like a draft and bound
    /// to this host and attempt. Only an offline attempt has one: over the network the host keeps the attempt.
    /// </summary>
    internal void SaveRecord(string json)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var bytes = DraftFile.Seal(_key, RecordBound, ExpiresUtc(), json);
        Directory.CreateDirectory(_directory);
        var path = RecordPath;
        File.WriteAllBytes(path + LabDraftStore.TempSuffix, bytes);
        File.Move(path + LabDraftStore.TempSuffix, path, overwrite: true);
    }

    /// <summary>The record, or null when there is none or it does not open with this attempt's key and binding.</summary>
    internal string? ReadRecord()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return File.Exists(RecordPath) ? DraftFile.Open(_key, RecordBound, File.ReadAllBytes(RecordPath)) : null;
    }

    private string RecordPath => Path.Combine(_directory, "attempt" + LabDraftStore.OfflineExtension);

    private string RecordBound => string.Create(CultureInfo.InvariantCulture, $"AdAstra.OfflineAttempt\0{_host}\0{_attemptId}");

    // ---- the list of students of one offline package (P06-18, s115) -------------------------------------------

    /// <summary>
    /// Keeps the list of students who started one package's exam on this lab PC (<c>students.offline</c>), encrypted like
    /// a draft and bound to this host and attempt under its own name, so neither file opens as the other.
    /// </summary>
    internal void SaveIndex(string json)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var bytes = DraftFile.Seal(_key, IndexBound, ExpiresUtc(), json);
        Directory.CreateDirectory(_directory);
        File.WriteAllBytes(IndexPath + LabDraftStore.TempSuffix, bytes);
        File.Move(IndexPath + LabDraftStore.TempSuffix, IndexPath, overwrite: true);
    }

    /// <summary>The list, or null when there is none or it does not open with this key and binding.</summary>
    internal string? ReadIndex()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return File.Exists(IndexPath) ? DraftFile.Open(_key, IndexBound, File.ReadAllBytes(IndexPath)) : null;
    }

    private string IndexPath => Path.Combine(_directory, "students" + LabDraftStore.OfflineExtension);

    private string IndexBound => string.Create(CultureInfo.InvariantCulture, $"AdAstra.OfflineIndex\0{_host}\0{_attemptId}");

    public void Dispose()
    {
        if (_disposed) return;
        CryptographicOperations.ZeroMemory(_key);
        _disposed = true;
    }

    /// <summary>A week after the host's deadline (the lab PC's clock may be off, s108), or 30 days from now without one.</summary>
    private DateTime ExpiresUtc() =>
        _deadlineUtc is { } deadline ? deadline + LabDraftStore.KeepAfterDeadline : _clock.GetUtcNow().UtcDateTime + LabDraftStore.KeepWithoutDeadline;

    private string PathOf(int questionPosition) =>
        Path.Combine(_directory, questionPosition.ToString(CultureInfo.InvariantCulture) + LabDraftStore.Extension);

    /// <summary>What the file is bound to: host, attempt, question (the expiry and version are added by the file).</summary>
    private string Bound(int questionPosition) =>
        string.Create(CultureInfo.InvariantCulture, $"AdAstra.LabDraft\0{_host}\0{_attemptId}\0{questionPosition}");
}

/// <summary>The bytes of one draft file.</summary>
internal static class DraftFile
{
    public const int KeyBytes = 32;
    private const byte Version = 1;
    private const int NonceBytes = 12;   // AesGcm.NonceByteSizes.MaxSize
    private const int TagBytes = 16;     // AesGcm.TagByteSizes.MaxSize
    private const int HeaderBytes = 1 + 8 + NonceBytes + TagBytes;

    public static byte[] Seal(byte[] key, string bound, DateTime expiresUtc, string code)
    {
        var plain = Encoding.UTF8.GetBytes(code);
        var file = new byte[HeaderBytes + plain.Length];
        file[0] = Version;
        BinaryPrimitives.WriteInt64LittleEndian(file.AsSpan(1, 8), expiresUtc.Ticks);
        var nonce = file.AsSpan(9, NonceBytes);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(key, TagBytes);
        aes.Encrypt(nonce, plain, file.AsSpan(HeaderBytes), file.AsSpan(9 + NonceBytes, TagBytes), Associated(bound, file));
        CryptographicOperations.ZeroMemory(plain);
        return file;
    }

    /// <summary>The code, or null for a file that is too short, of another version, or does not authenticate.</summary>
    public static string? Open(byte[] key, string bound, byte[] file)
    {
        if (file.Length < HeaderBytes || file[0] != Version) return null;
        var plain = new byte[file.Length - HeaderBytes];
        try
        {
            using var aes = new AesGcm(key, TagBytes);
            aes.Decrypt(file.AsSpan(9, NonceBytes), file.AsSpan(HeaderBytes), file.AsSpan(9 + NonceBytes, TagBytes), plain,
                Associated(bound, file));
            return Encoding.UTF8.GetString(plain);
        }
        catch (AuthenticationTagMismatchException)
        {
            return null;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    /// <summary>The expiry written in a draft file's header, or null when the header cannot be read.</summary>
    public static DateTime? ExpiresUtc(string path)
    {
        Span<byte> head = stackalloc byte[9];
        using (var stream = File.OpenRead(path))
        {
            if (stream.Length < HeaderBytes || stream.ReadAtLeast(head, 9, throwOnEndOfStream: false) < 9) return null;
        }
        if (head[0] != Version) return null;
        var ticks = BinaryPrimitives.ReadInt64LittleEndian(head[1..]);
        return ticks is < 0 or > 3155378975999999999 ? null : new DateTime(ticks, DateTimeKind.Utc);
    }

    /// <summary>Host, attempt, question, then the file's version and expiry bytes.</summary>
    private static byte[] Associated(string bound, byte[] file) => [.. Encoding.UTF8.GetBytes(bound), .. file.AsSpan(0, 9)];
}
