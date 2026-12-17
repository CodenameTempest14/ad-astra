using System.Text;
using AdAstra.Application.Assessments;
using AdAstra.Application.Execution;
using AdAstra.Application.Network;
using AdAstra.Domain;
using AdAstra.LabClient;
using Xunit;

namespace AdAstra.UnitTests.Network;

/// <summary>
/// P06-17 (s114, D-050; owner's answer (b), s114): a lab PC with no network opens the teacher's assessment package with
/// the class passphrase, the student types their username (no password: lab PCs hold no password data, D-047), and the
/// exam is taken offline. Rules under test:
/// <list type="bullet">
/// <item>The package errors pass through; a username must follow <see cref="AdAstra.Application.Accounts.UsernameRule"/>
/// (checked first, before any key is derived) and is matched without case, like the host's NOCASE column.</item>
/// <item>The host's window and deadline rules, on the lab PC's clock: not open yet, the closing moment counts as ended,
/// deadline = the earlier of start + time limit and the closing time; no grace period (owner, s105).</item>
/// <item>One attempt per student and package: starting again resumes it with the FIRST start time and deadline, even
/// from a new app (a new store object on the same folder); a resumed attempt past its deadline does not start.</item>
/// <item>Drafts and Submit presses are kept encrypted; another username on the same PC sees none of them; no file or
/// folder name holds the username, the package id or the code.</item>
/// <item>Submit: the question exists, the code fits, before the deadline, within the submission limit; numbered per
/// question, each with its own idempotency key, kept in order across a restart.</item>
/// </list>
/// Not <c>Fast</c>: every start derives the package key at the full PBKDF2 count.
/// </summary>
public sealed class OfflineExamsTests : IDisposable
{
    private const string Passphrase = "lab-room-3-friday";
    private static readonly DateTime T0 = new(2026, 12, 18, 1, 0, 0, DateTimeKind.Utc);   // the window opens here

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "adastra-offline-" + Guid.NewGuid().ToString("N"));
    private readonly Clock _clock = new(T0.AddMinutes(5));
    private readonly List<OfflineExam> _opened = [];

    public void Dispose()
    {
        foreach (var exam in _opened) exam.Dispose();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private sealed class Clock(DateTime now) : TimeProvider
    {
        public DateTime Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => new(Now, TimeSpan.Zero);
    }

    private static AssessmentPackage Package(
        Guid? id = null, DateTime? opens = null, DateTime? closes = null, int? limit = 60, int? maxSubmissions = 3, bool noWindow = false) => new(
        id ?? Guid.NewGuid(), T0.AddDays(-1), 7, 3, "CS101 BSIT-1A", "Loops quiz", "Answer both.", AssessmentMode.Exam,
        noWindow ? null : opens ?? T0, noWindow ? null : closes ?? T0.AddHours(2), limit, maxSubmissions, 10,
        [
            new AttemptQuestion(1, 5m, "Sum", "python", "<p>Add.</p>", "# start",
                new StudentTestView([new StudentTestCase(1, "1 2", "3", "Ignore trailing whitespace", ComparisonKind.IgnoreTrailingWhitespace, 0, 0)], 2)),
            new AttemptQuestion(2, 5m, "Shout", "c", "<p>Upper.</p>", "", new StudentTestView([], 1)),
        ]);

    private static byte[] Seal(AssessmentPackage p) => PackageFile.SealAssessment(p, Passphrase);

    /// <summary>A fresh store and service on the same folder, as after an app restart.</summary>
    private OfflineExams NewApp() => new(new LabDraftStore(_folder, _clock), _clock);

    private OfflineExam Started(byte[] file, string username = "jdoe", string passphrase = Passphrase)
    {
        var result = NewApp().Start(file, passphrase, username);
        Assert.True(result.Started, result.Error?.ToString());
        _opened.Add(result.Exam!);
        return result.Exam!;
    }

    private OfflineStartError? StartError(byte[] file, string username = "jdoe", string passphrase = Passphrase)
    {
        var result = NewApp().Start(file, passphrase, username);
        if (result.Exam is { } e) _opened.Add(e);
        return result.Error;
    }

    private string[] Files() =>
        Directory.Exists(_folder) ? Directory.GetFiles(_folder, "*", SearchOption.AllDirectories) : [];

    // ---- opening ------------------------------------------------------------------------------------

    [Fact]
    public void A_package_opens_with_the_passphrase_and_a_username_and_the_exam_starts_now()
    {
        var package = Package();

        var exam = Started(Seal(package));

        Assert.Equal(package.PackageId, exam.Package.PackageId);
        Assert.Equal(2, exam.Package.Questions.Count);
        Assert.Equal("jdoe", exam.Username);
        Assert.Equal(_clock.Now, exam.StartedUtc);
        Assert.False(exam.Resumed);
        Assert.True(exam.IsRunning);
    }

    [Fact]
    public void A_wrong_passphrase_does_not_start()
    {
        Assert.Equal(OfflineStartError.WrongPassphraseOrDamaged, StartError(Seal(Package()), passphrase: "another-passphrase"));
        Assert.Empty(Files());
    }

    [Fact]
    public void A_file_that_is_not_a_package_does_not_start()
    {
        Assert.Equal(OfflineStartError.NotAPackage, StartError(Encoding.UTF8.GetBytes("not a zip at all")));
    }

    [Fact]
    public void A_file_over_the_size_cap_does_not_start()
    {
        Assert.Equal(OfflineStartError.TooLarge, StartError(new byte[PackageFile.MaxFileBytes + 1]));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("j doe")]
    [InlineData("peña")]
    [InlineData("jd\toe")]
    [InlineData("a/b")]
    public void A_username_outside_the_account_rule_does_not_start(string username)
    {
        Assert.Equal(OfflineStartError.InvalidUsername, StartError(Seal(Package()), username));
    }

    [Fact]
    public void A_username_longer_than_the_account_column_does_not_start()
    {
        Assert.Equal(OfflineStartError.InvalidUsername, StartError(Seal(Package()), new string('a', 101)));
    }

    [Fact]
    public void The_username_is_checked_before_the_passphrase()
    {
        // Cheap check first: a bad username is answered without deriving a key, whatever the passphrase.
        Assert.Equal(OfflineStartError.InvalidUsername, StartError(Seal(Package()), "j doe", "wrong-passphrase!"));
    }

    [Fact]
    public void The_username_is_trimmed_and_matched_without_case()
    {
        var exam = Started(Seal(Package()), "  JDoe ");

        Assert.Equal("jdoe", exam.Username);
    }

    // ---- the window and the deadline (the host's rules, lab clock) -----------------------------------------

    [Fact]
    public void Before_the_window_opens_it_does_not_start()
    {
        _clock.Now = T0.AddTicks(-1);

        Assert.Equal(OfflineStartError.NotOpenYet, StartError(Seal(Package())));
        Assert.Empty(Files());
    }

    [Fact]
    public void At_the_closing_moment_it_does_not_start()
    {
        _clock.Now = T0.AddHours(2);

        Assert.Equal(OfflineStartError.Ended, StartError(Seal(Package())));
    }

    [Fact]
    public void One_tick_before_the_closing_moment_it_starts_with_the_closing_time_as_deadline()
    {
        _clock.Now = T0.AddHours(2).AddTicks(-1);

        var exam = Started(Seal(Package()));

        Assert.Equal(T0.AddHours(2), exam.DeadlineUtc);
    }

    [Fact]
    public void The_deadline_is_start_plus_the_time_limit_when_that_comes_first()
    {
        var exam = Started(Seal(Package(limit: 60)));

        Assert.Equal(_clock.Now.AddMinutes(60), exam.DeadlineUtc);
    }

    [Fact]
    public void The_deadline_is_the_closing_time_when_that_comes_first()
    {
        _clock.Now = T0.AddMinutes(90);

        var exam = Started(Seal(Package(limit: 60)));

        Assert.Equal(T0.AddHours(2), exam.DeadlineUtc);
    }

    [Fact]
    public void Without_a_window_or_a_time_limit_there_is_no_deadline()
    {
        var exam = Started(Seal(Package(limit: null, noWindow: true)));

        Assert.Null(exam.DeadlineUtc);
        Assert.True(exam.IsRunning);
    }

    [Fact]
    public void The_exam_stops_running_at_its_deadline()
    {
        var exam = Started(Seal(Package(limit: 60)));
        var deadline = exam.DeadlineUtc!.Value;

        _clock.Now = deadline.AddTicks(-1);
        Assert.True(exam.IsRunning);
        _clock.Now = deadline;
        Assert.False(exam.IsRunning);
    }

    // ---- one attempt per student and package: resume ---------------------------------------------------

    [Fact]
    public void Starting_again_after_a_restart_resumes_with_the_first_start_time_and_deadline()
    {
        var file = Seal(Package(limit: 60));
        var first = Started(file);
        var started = first.StartedUtc;
        var deadline = first.DeadlineUtc;
        first.Dispose();

        _clock.Now = _clock.Now.AddMinutes(20);
        var again = Started(file, "JDOE");

        Assert.True(again.Resumed);
        Assert.Equal(started, again.StartedUtc);
        Assert.Equal(deadline, again.DeadlineUtc);
        // Read back from the disk as UTC (DateTime equality ignores the kind; the results package writes these times).
        Assert.Equal(DateTimeKind.Utc, again.StartedUtc.Kind);
        Assert.Equal(DateTimeKind.Utc, again.DeadlineUtc!.Value.Kind);
    }

    [Fact]
    public void A_resumed_attempt_past_its_deadline_does_not_start_even_while_the_window_is_open()
    {
        var file = Seal(Package(limit: 30));
        Started(file).Dispose();

        _clock.Now = _clock.Now.AddMinutes(30);

        Assert.Equal(OfflineStartError.Ended, StartError(file));
    }

    [Fact]
    public void Another_student_on_the_same_PC_gets_their_own_attempt_and_sees_none_of_the_first_ones_work()
    {
        var file = Seal(Package());
        var a = Started(file, "jdoe");
        a.SaveDraft(1, "print('a')");
        Assert.Null(a.Submit(2, "int main(){}").Error);

        _clock.Now = _clock.Now.AddMinutes(10);
        var b = Started(file, "msmith");

        Assert.False(b.Resumed);
        Assert.Equal(_clock.Now, b.StartedUtc);
        Assert.Empty(b.Drafts());
        Assert.Empty(b.Submissions());
    }

    [Fact]
    public void Another_package_of_the_same_exam_is_a_new_attempt()
    {
        Started(Seal(Package())).Dispose();
        _clock.Now = _clock.Now.AddMinutes(10);

        var other = Started(Seal(Package()));   // a new export: a new package id

        Assert.False(other.Resumed);
        Assert.Equal(_clock.Now, other.StartedUtc);
    }

    [Fact]
    public void The_sweep_keeps_a_running_offline_attempt()
    {
        var file = Seal(Package());
        var exam = Started(file);
        exam.SaveDraft(1, "print(1)");
        var started = exam.StartedUtc;
        exam.Dispose();

        Assert.Equal(0, new LabDraftStore(_folder, _clock).Sweep());
        var again = Started(file);

        Assert.True(again.Resumed);
        Assert.Equal(started, again.StartedUtc);
        Assert.Equal("print(1)", again.Drafts()[1]);
    }

    [Fact]
    public void The_sweep_removes_an_offline_attempt_a_week_after_its_deadline()
    {
        var exam = Started(Seal(Package()));
        exam.SaveDraft(1, "print(1)");
        Assert.Null(exam.Submit(1, "print(1)").Error);
        var deadline = exam.DeadlineUtc!.Value;
        exam.Dispose();

        _clock.Now = deadline + LabDraftStore.KeepAfterDeadline;
        new LabDraftStore(_folder, _clock).Sweep();

        Assert.Empty(Files());
    }

    // ---- drafts -------------------------------------------------------------------------------------

    [Fact]
    public void Drafts_are_kept_across_a_restart()
    {
        var file = Seal(Package());
        var exam = Started(file);
        Assert.Null(exam.SaveDraft(1, "print('one')"));
        Assert.Null(exam.SaveDraft(2, "int main(){}"));
        Assert.Null(exam.SaveDraft(1, "print('one, again')"));
        exam.Dispose();

        var again = Started(file);

        Assert.Equal(new Dictionary<int, string> { [1] = "print('one, again')", [2] = "int main(){}" }, again.Drafts());
    }

    [Fact]
    public void A_draft_for_a_question_the_package_does_not_have_is_refused()
    {
        var exam = Started(Seal(Package()));

        Assert.Equal(OfflineWriteError.NoSuchQuestion, exam.SaveDraft(3, "x"));
        Assert.Equal(OfflineWriteError.NoSuchQuestion, exam.SaveDraft(0, "x"));
    }

    [Fact]
    public void A_draft_longer_than_a_question_allows_is_refused()
    {
        var exam = Started(Seal(Package()));

        Assert.Null(exam.SaveDraft(1, new string('x', QuestionRules.MaxCodeLength)));
        Assert.Equal(OfflineWriteError.CodeTooLong, exam.SaveDraft(1, new string('x', QuestionRules.MaxCodeLength + 1)));
    }

    [Fact]
    public void A_draft_at_the_deadline_is_refused()
    {
        var exam = Started(Seal(Package()));
        _clock.Now = exam.DeadlineUtc!.Value;

        Assert.Equal(OfflineWriteError.Ended, exam.SaveDraft(1, "late"));
        Assert.Empty(exam.Drafts());
    }

    // ---- submit -------------------------------------------------------------------------------------

    [Fact]
    public void A_submission_is_queued_with_its_number_its_own_key_and_the_lab_time()
    {
        var exam = Started(Seal(Package()));

        var first = exam.Submit(1, "print(3)");
        _clock.Now = _clock.Now.AddMinutes(1);
        var second = exam.Submit(1, "print(1 + 2)");
        var other = exam.Submit(2, "int main(){}");

        Assert.Null(first.Error);
        Assert.Equal(1, first.Number);
        Assert.Equal(2, second.Number);
        Assert.Equal(1, other.Number);   // numbered per question
        Assert.Equal([1L, 2L, 3L], exam.Submissions().Select(s => s.Sequence));
        Assert.Equal(T0.AddMinutes(5), first.Queued!.QueuedUtc);
        Assert.Equal("print(1 + 2)", second.Queued!.Code);
        var keys = exam.Submissions().Select(s => s.IdempotencyKey).ToList();
        Assert.DoesNotContain(Guid.Empty, keys);
        Assert.Equal(3, keys.Distinct().Count());
    }

    [Fact]
    public void Submissions_are_kept_in_order_across_a_restart()
    {
        var file = Seal(Package());
        var exam = Started(file);
        exam.Submit(1, "a");
        exam.Submit(2, "b");
        var before = exam.Submissions();
        exam.Dispose();

        var again = Started(file);
        var next = again.Submit(1, "c");

        Assert.Equal(before.Select(s => (s.Sequence, s.QuestionPosition, s.Code, s.IdempotencyKey)),
            again.Submissions().Take(2).Select(s => (s.Sequence, s.QuestionPosition, s.Code, s.IdempotencyKey)));
        Assert.Equal(3, next.Queued!.Sequence);
        Assert.Equal(2, next.Number);
    }

    [Fact]
    public void The_submission_limit_counts_per_question()
    {
        var exam = Started(Seal(Package(maxSubmissions: 2)));

        exam.Submit(1, "a");
        exam.Submit(1, "b");
        var third = exam.Submit(1, "c");

        Assert.Equal(OfflineWriteError.LimitReached, third.Error);
        Assert.Null(third.Queued);
        Assert.Null(exam.Submit(2, "d").Error);
        Assert.Equal(3, exam.Submissions().Count);
    }

    [Fact]
    public void Without_a_submission_limit_every_submission_is_queued()
    {
        var exam = Started(Seal(Package(maxSubmissions: null)));

        for (var i = 0; i < 12; i++) Assert.Null(exam.Submit(1, $"v{i}").Error);
        Assert.Equal(12, exam.Submissions().Count);
    }

    [Fact]
    public void A_submission_one_tick_before_the_deadline_is_queued_and_at_the_deadline_is_refused()
    {
        var exam = Started(Seal(Package()));
        var deadline = exam.DeadlineUtc!.Value;

        _clock.Now = deadline.AddTicks(-1);
        Assert.Null(exam.Submit(1, "in time").Error);
        _clock.Now = deadline;
        var late = exam.Submit(1, "late");

        Assert.Equal(OfflineWriteError.Ended, late.Error);
        Assert.Single(exam.Submissions());
    }

    [Fact]
    public void A_submission_for_a_missing_question_or_too_long_is_refused_and_not_queued()
    {
        var exam = Started(Seal(Package()));

        Assert.Equal(OfflineWriteError.NoSuchQuestion, exam.Submit(9, "x").Error);
        Assert.Equal(OfflineWriteError.CodeTooLong, exam.Submit(1, new string('x', QuestionRules.MaxCodeLength + 1)).Error);
        Assert.Empty(exam.Submissions());
    }

    // ---- nothing readable on the disk ---------------------------------------------------------------------

    [Fact]
    public void No_file_or_folder_name_or_byte_on_the_disk_holds_the_username_the_package_id_or_the_code()
    {
        var package = Package();
        var exam = Started(Seal(package), "jdoe.secret-name");
        exam.SaveDraft(1, "print('UNIQUE-DRAFT-MARKER')");
        exam.Submit(2, "puts(\"UNIQUE-SUBMIT-MARKER\");");

        var files = Files();
        Assert.NotEmpty(files);
        var needles = new[] { "jdoe.secret-name", package.PackageId.ToString("N"), package.PackageId.ToString("D"), "UNIQUE-DRAFT-MARKER", "UNIQUE-SUBMIT-MARKER", "Loops quiz" };
        foreach (var path in files.Concat(Directory.GetDirectories(_folder, "*", SearchOption.AllDirectories)))
            foreach (var needle in needles)
                Assert.DoesNotContain(needle, path, StringComparison.OrdinalIgnoreCase);
        foreach (var path in files)
        {
            var bytes = File.ReadAllBytes(path);
            foreach (var needle in needles)
            {
                Assert.False(Contains(bytes, Encoding.UTF8.GetBytes(needle)), $"{needle} in {path}");
                Assert.False(Contains(bytes, Encoding.Unicode.GetBytes(needle)), $"{needle} (UTF-16) in {path}");
            }
        }
    }

    [Fact]
    public void A_damaged_attempt_record_does_not_open_as_someone_elses_attempt()
    {
        var file = Seal(Package());
        Started(file, "jdoe").Dispose();
        _clock.Now = _clock.Now.AddMinutes(10);

        // Another student's attempt must not pick up jdoe's record even if it were copied into their folder.
        var records = Files().Where(f => f.EndsWith(".offline", StringComparison.Ordinal)).ToList();
        Assert.Single(records);
        var b = Started(file, "msmith");
        b.Dispose();
        var bRecord = Files().Single(f => f.EndsWith(".offline", StringComparison.Ordinal) && f != records[0]);
        File.Copy(records[0], bRecord, overwrite: true);

        var again = Started(file, "msmith");

        Assert.False(again.Resumed);   // the copied record does not open in msmith's folder: a new attempt starts
        Assert.Equal(_clock.Now, again.StartedUtc);
    }

    private static bool Contains(byte[] haystack, byte[] needle) => haystack.AsSpan().IndexOf(needle) >= 0;
}
