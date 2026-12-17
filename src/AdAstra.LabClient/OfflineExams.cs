using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Application.Network;

namespace AdAstra.LabClient;

/// <summary>Why an offline exam did not start.</summary>
public enum OfflineStartError
{
    /// <summary>Not an Ad Astra package (<see cref="PackageOpenError.NotAPackage"/>).</summary>
    NotAPackage,

    /// <summary>A package of a version this app does not read.</summary>
    UnsupportedVersion,

    /// <summary>A package of another kind (a results package, P06-18).</summary>
    WrongKind,

    /// <summary>Larger than any package this app writes.</summary>
    TooLarge,

    /// <summary>The passphrase is wrong, or the file was changed. The two cannot be told apart.</summary>
    WrongPassphraseOrDamaged,

    /// <summary>The username does not follow <see cref="UsernameRule"/>; checked before the passphrase.</summary>
    InvalidUsername,

    /// <summary>The class's window has not opened yet (lab PC clock).</summary>
    NotOpenYet,

    /// <summary>The window has closed, or this student's attempt has reached its deadline (lab PC clock).</summary>
    Ended,
}

/// <summary>The offline exam, or why it did not start.</summary>
public sealed record OfflineStartResult(OfflineExam? Exam, OfflineStartError? Error)
{
    public bool Started => Error is null;
}

/// <summary>Why a draft or a submission was not kept. The host's answers for the same cases (SaveDraftResult, SubmitResult).</summary>
public enum OfflineWriteError
{
    /// <summary>The package has no question at that position.</summary>
    NoSuchQuestion,

    /// <summary>Longer than <see cref="QuestionRules.MaxCodeLength"/> characters.</summary>
    CodeTooLong,

    /// <summary>The deadline has passed (lab PC clock); no grace period (owner, s105).</summary>
    Ended,

    /// <summary>The question's submission limit is used up (<see cref="SubmissionRules.CheckNext"/>).</summary>
    LimitReached,
}

/// <summary>A submission kept for the results package, with its number for this question; or why it was not.</summary>
public sealed record OfflineSubmitResult(QueuedSubmission? Queued, int? Number, OfflineWriteError? Error);

/// <summary>Why no results package was written (P06-18).</summary>
public enum ResultsExportError
{
    /// <summary>Not an Ad Astra package.</summary>
    NotAPackage,

    /// <summary>A package of a version this app does not read.</summary>
    UnsupportedVersion,

    /// <summary>Not an assessment package (e.g. a results package was picked).</summary>
    WrongKind,

    /// <summary>The assessment package is larger than any package this app writes.</summary>
    TooLarge,

    /// <summary>The passphrase is wrong, or the package file was changed.</summary>
    WrongPassphraseOrDamaged,

    /// <summary>No student took this package's exam on this lab PC (or their files are gone).</summary>
    NothingToExport,

    /// <summary>The results would be larger than the teacher's PC opens (<see cref="PackageFile.MaxFileBytes"/>).</summary>
    ResultsTooLarge,
}

/// <summary>The sealed results file and what it holds, or why there is none.</summary>
public sealed record ResultsExportResult(byte[]? File, int Students, int Submissions, ResultsExportError? Error)
{
    public bool Exported => Error is null;
}

/// <summary>
/// The exam taken on a lab PC with no network, from the teacher's assessment package on a USB stick (F-PLT-03, D-050,
/// P06-17, s114). The student types the class passphrase and their username; there is no password, because lab PCs hold
/// no password data (D-047) and with no network there is nothing to check one against (owner's answer (b), s114). The
/// teacher's import (P06-19) matches the username to the class.
/// <para>Rules, the host's own (<c>AttemptService</c>), on the lab PC's clock:</para>
/// <list type="bullet">
/// <item>The username first (<see cref="UsernameRule"/>, trimmed, matched without case like the host's NOCASE column),
/// then the package (<see cref="PackageFile.OpenAssessment(byte[], string, out PackageSecret?)"/>).</item>
/// <item>One attempt per student and package. A first start needs the window open (not before it opens; the closing
/// moment counts as ended) and fixes the deadline: the earlier of start + time limit and the closing time. Starting again
/// resumes it with the FIRST start and deadline, from a record kept on the disk, so a restart does not reset the clock;
/// a resumed attempt past its deadline does not start.</item>
/// </list>
/// <para>What is on the disk: the record, the drafts and the Submit presses, in the lab store (<see cref="LabDraftStore"/>),
/// encrypted with a key derived from the package passphrase and the username (<see cref="PackageSecret"/>, label
/// <c>ad-astra/offline/v1/drafts</c>). The folder is named by a keyed hash of package id and username, so neither appears in
/// any path. Nothing is wiped when the exam ends: the Submit presses wait for the results package (P06-18), and the lab
/// sweep removes everything a week after the deadline (<see cref="LabDraftStore.KeepAfterDeadline"/>).</para>
/// <para>Honest limits (owner-accepted with (b)): anyone who knows the class passphrase and types a classmate's username
/// on the same lab PC opens and continues that classmate's attempt; deleting or damaging the record starts a new attempt
/// with a new start time; the lab PC's clock decides the deadline. The teacher sees the lab times at import, and the
/// teacher's review stays the control (D-010).</para>
/// </summary>
public sealed class OfflineExams(LabDraftStore store, TimeProvider clock)
{
    internal const string DraftsLabel = "ad-astra/offline/v1/drafts";
    internal const string FolderLabel = "ad-astra/offline/v1/folder";
    internal const string IndexLabel = "ad-astra/offline/v1/index";

    /// <summary>Opens the package and starts or resumes this student's attempt. Never throws for a bad file or input.</summary>
    public OfflineStartResult Start(byte[] packageFile, string passphrase, string username)
    {
        ArgumentNullException.ThrowIfNull(packageFile);
        var name = username?.Trim() ?? "";
        if (!UsernameRule.IsValid(name)) return Refused(OfflineStartError.InvalidUsername);
        name = name.ToLowerInvariant();

        var opened = PackageFile.OpenAssessment(packageFile, passphrase ?? "", out var secret);
        if (opened.Error is { } error) return Refused(Map(error));
        var package = opened.Content!;

        string host, key, indexHost, indexKey;
        using (secret)
        {
            (host, key) = StudentKeys(package.PackageId, name, secret!);
            (indexHost, indexKey) = IndexKeys(package.PackageId, secret!);
        }

        var now = clock.GetUtcNow().UtcDateTime;
        Record? record;
        using (var probe = store.Open(host, AttemptId, key, null))
            record = Read(probe.ReadRecord(), package.PackageId, name);

        var resumed = record is not null;
        if (record is null)
        {
            if (package.OpensUtc is { } opens && now < opens) return Refused(OfflineStartError.NotOpenYet);
            if (package.ClosesUtc is { } closes && now >= closes) return Refused(OfflineStartError.Ended);
            record = new Record(package.PackageId, name, now, DeadlineOf(now, package));
        }
        if (record.DeadlineUtc is { } deadline && now >= deadline) return Refused(OfflineStartError.Ended);

        // The list first: a crash between the two writes leaves a listed student without a record (exported, flagged),
        // never a record nobody can find (P06-18).
        EnsureListed(indexHost, indexKey, package.PackageId, name, record.DeadlineUtc);
        var drafts = store.Open(host, AttemptId, key, record.DeadlineUtc);
        if (!resumed) drafts.SaveRecord(JsonSerializer.Serialize(record));
        return new OfflineStartResult(new OfflineExam(package, record, resumed, drafts, clock), null);
    }

    /// <summary>
    /// Writes this lab PC's results package for one assessment package (P06-18, s115): every student on the list of that
    /// package, with their record's start and deadline (both null when the record is gone, s114 decision 8), their
    /// latest drafts and every Submit press, sealed with <see cref="PackageFile.SealResults"/>. Whoever collects the results
    /// (normally the teacher, at the end) picks the same package and types the class passphrase. Deletes nothing: a lost
    /// stick can be exported again, and the import counts each press once by its idempotency key. Works while a student is
    /// still working (what is there so far). Never throws for a bad file or passphrase.
    /// </summary>
    /// <param name="labPc">This lab PC's name for the teacher (normally the Windows computer name); trimmed.</param>
    /// <exception cref="ArgumentException"><paramref name="labPc"/> is empty.</exception>
    public ResultsExportResult ExportResults(byte[] packageFile, string passphrase, string labPc)
    {
        ArgumentNullException.ThrowIfNull(packageFile);
        var pc = labPc?.Trim();
        if (string.IsNullOrEmpty(pc)) throw new ArgumentException("The lab PC's name is required.", nameof(labPc));

        var opened = PackageFile.OpenAssessment(packageFile, passphrase ?? "", out var secret);
        if (opened.Error is { } error) return new(null, 0, 0, MapExport(error));
        var package = opened.Content!;

        using (secret)
        {
            var (indexHost, indexKey) = IndexKeys(package.PackageId, secret!);
            IReadOnlyList<string> names;
            using (var index = store.Open(indexHost, AttemptId, indexKey, null))
                names = ReadIndex(index.ReadIndex(), package.PackageId)?.Usernames ?? [];

            var attempts = new List<OfflineAttemptResult>();
            foreach (var name in names.Order(StringComparer.Ordinal))
            {
                var (host, key) = StudentKeys(package.PackageId, name, secret!);
                using var drafts = store.Open(host, AttemptId, key, null);
                var record = Read(drafts.ReadRecord(), package.PackageId, name);
                var saved = drafts.ReadAll();
                var presses = drafts.Pending();
                if (record is null && saved.Count == 0 && presses.Count == 0) continue;   // nothing of theirs is left
                attempts.Add(new OfflineAttemptResult(name, record?.StartedUtc, record?.DeadlineUtc,
                    [.. saved.Select(d => new OfflineDraft(d.Key, d.Value))],
                    [.. presses.Select(p => new OfflineSubmission(p.Sequence, p.QuestionPosition, p.Code, p.IdempotencyKey, p.QueuedUtc))]));
            }
            if (attempts.Count == 0) return new(null, 0, 0, ResultsExportError.NothingToExport);

            var results = new ResultsPackage(Guid.NewGuid(), package.PackageId, package.AssessmentId, package.SectionId, pc,
                clock.GetUtcNow().UtcDateTime, attempts);
            var file = PackageFile.SealResults(results, secret!);
            if (file.Length > MaxResultsBytes) return new(null, 0, 0, ResultsExportError.ResultsTooLarge);
            return new(file, attempts.Count, attempts.Sum(a => a.Submissions.Count), null);
        }
    }

    /// <summary>The highest size of a results file; the teacher's PC opens nothing larger. Lowered only by tests.</summary>
    internal int MaxResultsBytes { get; init; } = PackageFile.MaxFileBytes;

    /// <summary>The attempt id in the store's paths and bindings; the package and the student are in the host part.</summary>
    private const long AttemptId = 0;

    /// <summary>One student's store "host" (a keyed hash, so a path names neither student nor package) and key.</summary>
    private static (string Host, string Key) StudentKeys(Guid packageId, string username, PackageSecret secret) =>
        ("OFFLINE-" + FolderTag(secret, packageId.ToString("N") + "\0" + username), KeyOf(secret, DraftsLabel + "\0" + username));

    /// <summary>The package's list of students: its own folder (another keyed hash) and its own key.</summary>
    private static (string Host, string Key) IndexKeys(Guid packageId, PackageSecret secret) =>
        ("OFFLINE-INDEX-" + FolderTag(secret, packageId.ToString("N")), KeyOf(secret, IndexLabel));

    private static string FolderTag(PackageSecret secret, string text)
    {
        var folderKey = secret.DeriveKey(FolderLabel);
        try
        {
            return Convert.ToHexString(HMACSHA256.HashData(folderKey, Encoding.UTF8.GetBytes(text)));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(folderKey);
        }
    }

    private static string KeyOf(PackageSecret secret, string label)
    {
        var raw = secret.DeriveKey(label);
        try
        {
            return Base64Url.EncodeToString(raw);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(raw);
        }
    }

    /// <summary>
    /// Puts the student on the package's list when they are not on it yet. The list is kept as long as its latest student:
    /// its expiry is the latest deadline on it, or none (30 days from this save) as soon as one student has no deadline.
    /// </summary>
    private void EnsureListed(string indexHost, string indexKey, Guid packageId, string username, DateTime? deadlineUtc)
    {
        Index? index;
        using (var probe = store.Open(indexHost, AttemptId, indexKey, null))
            index = ReadIndex(probe.ReadIndex(), packageId);
        if (index is not null && index.Usernames.Contains(username, StringComparer.Ordinal)) return;

        var keepUntil = index is null ? deadlineUtc
            : index.DeadlineUtc is not { } kept || deadlineUtc is not { } mine ? null
            : kept > mine ? kept : mine;
        var updated = new Index(packageId, [.. index?.Usernames ?? [], username], keepUntil);
        using var list = store.Open(indexHost, AttemptId, indexKey, keepUntil);
        list.SaveIndex(JsonSerializer.Serialize(updated));
    }

    private static Index? ReadIndex(string? json, Guid packageId)
    {
        if (json is null) return null;
        try
        {
            return JsonSerializer.Deserialize<Index>(json) is { Usernames: not null } i && i.PackageId == packageId
                ? i with { DeadlineUtc = i.DeadlineUtc is { } d ? DateTime.SpecifyKind(d, DateTimeKind.Utc) : null }
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static ResultsExportError MapExport(PackageOpenError error) => error switch
    {
        PackageOpenError.NotAPackage => ResultsExportError.NotAPackage,
        PackageOpenError.UnsupportedVersion => ResultsExportError.UnsupportedVersion,
        PackageOpenError.WrongKind => ResultsExportError.WrongKind,
        PackageOpenError.TooLarge => ResultsExportError.TooLarge,
        _ => ResultsExportError.WrongPassphraseOrDamaged,
    };

    /// <summary>The students of one package on this lab PC, and the deadline the list is kept for (null: none).</summary>
    internal sealed record Index(Guid PackageId, IReadOnlyList<string> Usernames, DateTime? DeadlineUtc);

    /// <summary>The earlier of start + limit and the closing time; null when neither exists (AttemptService's rule).</summary>
    private static DateTime? DeadlineOf(DateTime start, AssessmentPackage package)
    {
        var byLimit = package.TimeLimitMinutes is { } minutes ? start.AddMinutes(minutes) : (DateTime?)null;
        var closes = package.ClosesUtc;
        if (byLimit is null) return closes;
        if (closes is null) return byLimit;
        return byLimit < closes ? byLimit : closes;
    }

    private static Record? Read(string? json, Guid packageId, string username)
    {
        if (json is null) return null;
        try
        {
            // The binding already ties the file to this folder; the fields are checked again as a second guard.
            return JsonSerializer.Deserialize<Record>(json) is { } r && r.PackageId == packageId && r.Username == username
                ? r with { StartedUtc = Utc(r.StartedUtc), DeadlineUtc = r.DeadlineUtc is { } d ? Utc(d) : null }
                : null;
        }
        catch (JsonException)
        {
            return null;
        }

        static DateTime Utc(DateTime t) => DateTime.SpecifyKind(t, DateTimeKind.Utc);
    }

    private static OfflineStartError Map(PackageOpenError error) => error switch
    {
        PackageOpenError.NotAPackage => OfflineStartError.NotAPackage,
        PackageOpenError.UnsupportedVersion => OfflineStartError.UnsupportedVersion,
        PackageOpenError.WrongKind => OfflineStartError.WrongKind,
        PackageOpenError.TooLarge => OfflineStartError.TooLarge,
        _ => OfflineStartError.WrongPassphraseOrDamaged,
    };

    private static OfflineStartResult Refused(OfflineStartError error) => new(null, error);

    internal sealed record Record(Guid PackageId, string Username, DateTime StartedUtc, DateTime? DeadlineUtc);
}

/// <summary>
/// One student's offline attempt on a lab PC (P06-17). Drafts and Submit presses are kept encrypted at once, so a crash
/// loses nothing; Dispose clears the key from memory. The lab PC's clock decides what is in time.
/// </summary>
public sealed class OfflineExam : IDisposable
{
    private readonly OfflineExams.Record _record;
    private readonly AttemptDrafts _drafts;
    private readonly TimeProvider _clock;
    private readonly object _gate = new();

    internal OfflineExam(AssessmentPackage package, OfflineExams.Record record, bool resumed, AttemptDrafts drafts, TimeProvider clock)
    {
        Package = package;
        _record = record;
        Resumed = resumed;
        _drafts = drafts;
        _clock = clock;
    }

    /// <summary>The exam as the package carries it (questions, visible tests, limits).</summary>
    public AssessmentPackage Package { get; }

    /// <summary>The username as typed, trimmed and in lower case.</summary>
    public string Username => _record.Username;

    /// <summary>When this student first started this package's exam on this lab PC (lab clock).</summary>
    public DateTime StartedUtc => _record.StartedUtc;

    /// <summary>The earlier of start + time limit and the closing time; null when the exam has neither.</summary>
    public DateTime? DeadlineUtc => _record.DeadlineUtc;

    /// <summary>True when this start found an earlier one and continued it.</summary>
    public bool Resumed { get; }

    /// <summary>Before the deadline (lab clock); always true without one.</summary>
    public bool IsRunning => _record.DeadlineUtc is not { } deadline || _clock.GetUtcNow().UtcDateTime < deadline;

    /// <summary>Keeps one question's code, replacing its earlier draft. Null when kept.</summary>
    public OfflineWriteError? SaveDraft(int questionPosition, string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        lock (_gate)
        {
            if (Check(questionPosition, code) is { } refused) return refused;
            _drafts.Save(questionPosition, code);
            return null;
        }
    }

    /// <summary>Every draft of this attempt, by question position.</summary>
    public IReadOnlyDictionary<int, string> Drafts()
    {
        lock (_gate) return _drafts.ReadAll();
    }

    /// <summary>
    /// Keeps a Submit press for the results package (P06-18): numbered per question, the limit counted
    /// (<see cref="SubmissionRules.CheckNext"/>), with its own idempotency key so an import that is run twice counts it once.
    /// </summary>
    public OfflineSubmitResult Submit(int questionPosition, string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        lock (_gate)
        {
            if (Check(questionPosition, code) is { } refused) return new(null, null, refused);
            var pending = _drafts.Pending();
            var made = pending.Count(s => s.QuestionPosition == questionPosition);
            var next = SubmissionRules.CheckNext(Package.MaxSubmissions, made);
            if (!next.Allowed) return new(null, null, OfflineWriteError.LimitReached);

            var sequence = pending.Count == 0 ? 1 : pending[^1].Sequence + 1;
            var item = new QueuedSubmission(sequence, questionPosition, code, Guid.NewGuid(), _clock.GetUtcNow().UtcDateTime);
            _drafts.Add(item);
            return new(item, next.SubmissionNumber, null);
        }
    }

    /// <summary>Every Submit press of this attempt, in order.</summary>
    public IReadOnlyList<QueuedSubmission> Submissions()
    {
        lock (_gate) return _drafts.Pending();
    }

    private OfflineWriteError? Check(int questionPosition, string code)
    {
        if (!Package.Questions.Any(q => q.Position == questionPosition)) return OfflineWriteError.NoSuchQuestion;
        if (!IsRunning) return OfflineWriteError.Ended;   // the host's order: ended before too long
        if (code.Length > QuestionRules.MaxCodeLength) return OfflineWriteError.CodeTooLong;
        return null;
    }

    public void Dispose() => _drafts.Dispose();
}
