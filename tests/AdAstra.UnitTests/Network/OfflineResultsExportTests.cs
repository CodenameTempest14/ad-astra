using System.Text;
using AdAstra.Application.Assessments;
using AdAstra.Application.Execution;
using AdAstra.Application.Network;
using AdAstra.Domain;
using AdAstra.LabClient;
using Xunit;

namespace AdAstra.UnitTests.Network;

/// <summary>
/// P06-18 (s115, D-050): a lab PC exports the results of an offline exam for the teacher's PC. Whoever collects them (the
/// teacher, at the end) picks the assessment package and types the class passphrase; the lab PC writes ONE results file
/// holding every student who started that package's exam on it: username, first start and deadline (lab clock), latest
/// drafts and every Submit press with its idempotency key. Rules under test:
/// <list type="bullet">
/// <item>Every student of this package on this lab PC, once each, and no one from another package.</item>
/// <item>It opens on the teacher's side with the passphrase alone (<see cref="PackageFile.OpenResults"/>).</item>
/// <item>Nothing is deleted: a second export holds the same presses with the same keys (the import counts them once).</item>
/// <item>A student whose record was deleted is still exported, with no start time (s114 decision 8, owner (d) s115);
/// after a restart the earlier presses are dated before the new start, which the import can flag.</item>
/// <item>Refusals: the package's own errors, nobody to export, a file larger than the teacher's PC opens.</item>
/// </list>
/// Not <c>Fast</c>: every start and export derives the package key at the full PBKDF2 count.
/// </summary>
public sealed class OfflineResultsExportTests : IDisposable
{
    private const string Passphrase = "lab-room-3-friday";
    private static readonly DateTime T0 = new(2026, 12, 18, 1, 0, 0, DateTimeKind.Utc);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "adastra-results-" + Guid.NewGuid().ToString("N"));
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

    private static AssessmentPackage Package(int? limit = 60, int? maxSubmissions = 3) => new(
        Guid.NewGuid(), T0.AddDays(-1), 7, 3, "CS101 BSIT-1A", "Loops quiz", "Answer both.", AssessmentMode.Exam,
        T0, T0.AddHours(2), limit, maxSubmissions, 10,
        [
            new AttemptQuestion(1, 5m, "Sum", "python", "<p>Add.</p>", "# start",
                new StudentTestView([new StudentTestCase(1, "1 2", "3", "Exact", ComparisonKind.Exact, 0, 0)], 2)),
            new AttemptQuestion(2, 5m, "Shout", "c", "<p>Upper.</p>", "", new StudentTestView([], 1)),
        ]);

    private static byte[] Seal(AssessmentPackage p) => PackageFile.SealAssessment(p, Passphrase);

    /// <summary>A fresh store and service on the same folder, as after an app restart.</summary>
    private OfflineExams NewApp() => new(new LabDraftStore(_folder, _clock), _clock);

    private OfflineExam Started(byte[] file, string username)
    {
        var result = NewApp().Start(file, Passphrase, username);
        Assert.True(result.Started, result.Error?.ToString());
        _opened.Add(result.Exam!);
        return result.Exam!;
    }

    private ResultsExportResult Export(byte[] file, string passphrase = Passphrase, string labPc = "LAB-07") =>
        NewApp().ExportResults(file, passphrase, labPc);

    private static ResultsPackage OpenOnTeachersPc(ResultsExportResult export)
    {
        Assert.True(export.Exported, export.Error?.ToString());
        var opened = PackageFile.OpenResults(export.File!, Passphrase);
        Assert.True(opened.Opened, opened.Error?.ToString());
        return opened.Content!;
    }

    // ---- what is exported -----------------------------------------------------------------------------------

    [Fact]
    public void The_results_hold_every_student_of_this_package_on_this_lab_pc_with_drafts_and_presses()
    {
        var package = Package();
        var file = Seal(package);
        var jdoe = Started(file, "JDoe");
        var jdoeStart = _clock.Now;
        jdoe.SaveDraft(1, "print(1)");
        jdoe.SaveDraft(1, "print(3)");   // the latest draft counts
        _clock.Now = _clock.Now.AddMinutes(3);
        var p1 = jdoe.Submit(1, "print(3)").Queued!;
        _clock.Now = _clock.Now.AddMinutes(1);
        var p2 = jdoe.Submit(2, "puts(\"HI\");").Queued!;
        jdoe.Dispose();

        _clock.Now = _clock.Now.AddMinutes(10);
        var ana = Started(file, "ana");
        var anaStart = _clock.Now;
        var p3 = ana.Submit(1, "print(1+2)").Queued!;
        ana.Dispose();
        _clock.Now = _clock.Now.AddMinutes(30);

        var export = Export(file);
        var results = OpenOnTeachersPc(export);

        Assert.Equal(2, export.Students);
        Assert.Equal(3, export.Submissions);
        Assert.Equal(package.PackageId, results.AssessmentPackageId);
        Assert.Equal(package.AssessmentId, results.AssessmentId);
        Assert.Equal(package.SectionId, results.SectionId);
        Assert.Equal("LAB-07", results.LabPc);
        Assert.Equal(_clock.Now, results.ExportedUtc);
        Assert.NotEqual(Guid.Empty, results.ResultsId);

        Assert.Equal(["ana", "jdoe"], results.Attempts.Select(a => a.Username));
        var a = results.Attempts[0];
        Assert.Equal(anaStart, a.StartedUtc);
        Assert.Equal(anaStart.AddMinutes(60), a.DeadlineUtc);
        Assert.Empty(a.Drafts);
        Assert.Equal([new OfflineSubmission(1, 1, "print(1+2)", p3.IdempotencyKey, p3.QueuedUtc)], a.Submissions);

        var j = results.Attempts[1];
        Assert.Equal(jdoeStart, j.StartedUtc);
        Assert.Equal(jdoeStart.AddMinutes(60), j.DeadlineUtc);
        Assert.Equal([new OfflineDraft(1, "print(3)")], j.Drafts);
        Assert.Equal(
            [
                new OfflineSubmission(1, 1, "print(3)", p1.IdempotencyKey, p1.QueuedUtc),
                new OfflineSubmission(2, 2, "puts(\"HI\");", p2.IdempotencyKey, p2.QueuedUtc),
            ],
            j.Submissions);
    }

    [Fact]
    public void A_student_who_started_twice_is_exported_once()
    {
        var file = Seal(Package());
        Started(file, "jdoe").Dispose();
        _clock.Now = _clock.Now.AddMinutes(5);
        Started(file, "JDOE").Dispose();

        var results = OpenOnTeachersPc(Export(file));

        Assert.Equal(["jdoe"], results.Attempts.Select(a => a.Username));
    }

    [Fact]
    public void Students_of_another_package_on_the_same_lab_pc_are_not_exported()
    {
        var mine = Seal(Package());
        var other = Seal(Package());
        Started(mine, "jdoe").Dispose();
        Started(other, "ana").Submit(1, "print(OTHER)");

        var results = OpenOnTeachersPc(Export(mine));

        Assert.Equal(["jdoe"], results.Attempts.Select(a => a.Username));
    }

    [Fact]
    public void The_same_passphrase_on_another_export_of_the_exam_does_not_reach_this_exports_students()
    {
        // Two exports of the same exam (two package ids): each lab PC's results answer the package its students used.
        var package = Package();
        var first = Seal(package);
        var second = Seal(package with { PackageId = Guid.NewGuid() });
        Started(first, "jdoe").Dispose();

        Assert.Equal(ResultsExportError.NothingToExport, Export(second).Error);
    }

    [Fact]
    public void Exporting_deletes_nothing_and_a_second_export_holds_the_same_presses()
    {
        var file = Seal(Package());
        var exam = Started(file, "jdoe");
        exam.SaveDraft(1, "print(3)");
        exam.Submit(1, "print(3)");
        var before = Directory.GetFiles(_folder, "*", SearchOption.AllDirectories).Order().ToArray();

        var one = OpenOnTeachersPc(Export(file));
        var two = OpenOnTeachersPc(Export(file));

        Assert.Equal(before, Directory.GetFiles(_folder, "*", SearchOption.AllDirectories).Order().ToArray());
        Assert.NotEqual(one.ResultsId, two.ResultsId);
        Assert.Equal(one.Attempts[0].Submissions, two.Attempts[0].Submissions);
        Assert.Single(exam.Submissions());
        Assert.Equal("print(3)", exam.Drafts()[1]);
    }

    [Fact]
    public void Exporting_while_a_student_is_still_working_takes_what_is_there_so_far()
    {
        var file = Seal(Package());
        var exam = Started(file, "jdoe");
        exam.Submit(1, "print(1)");
        var early = OpenOnTeachersPc(Export(file));
        exam.Submit(1, "print(3)");
        var late = OpenOnTeachersPc(Export(file));

        Assert.Single(early.Attempts[0].Submissions);
        Assert.Equal(2, late.Attempts[0].Submissions.Count);
        Assert.Equal(early.Attempts[0].Submissions[0], late.Attempts[0].Submissions[0]);
    }

    // ---- a deleted record (s114 decision 8; owner (d), s115) ------------------------------------------------

    private void DeleteAttemptRecords()
    {
        foreach (var f in Directory.GetFiles(_folder, "attempt.offline", SearchOption.AllDirectories)) File.Delete(f);
    }

    [Fact]
    public void A_student_whose_record_was_deleted_is_still_exported_without_a_start_time()
    {
        var file = Seal(Package());
        var exam = Started(file, "jdoe");
        var press = exam.Submit(1, "print(3)").Queued!;
        exam.Dispose();
        DeleteAttemptRecords();

        var j = Assert.Single(OpenOnTeachersPc(Export(file)).Attempts);

        Assert.Equal("jdoe", j.Username);
        Assert.Null(j.StartedUtc);
        Assert.Null(j.DeadlineUtc);
        Assert.Equal(press.IdempotencyKey, Assert.Single(j.Submissions).IdempotencyKey);
    }

    [Fact]
    public void After_a_deleted_record_and_a_new_start_the_earlier_presses_are_dated_before_the_start()
    {
        var file = Seal(Package());
        var exam = Started(file, "jdoe");
        var early = exam.Submit(1, "print(1)").Queued!;
        exam.Dispose();
        DeleteAttemptRecords();
        _clock.Now = _clock.Now.AddMinutes(40);
        Started(file, "jdoe").Submit(1, "print(3)");

        var j = Assert.Single(OpenOnTeachersPc(Export(file)).Attempts);

        Assert.Equal(_clock.Now, j.StartedUtc);
        Assert.Equal(2, j.Submissions.Count);
        Assert.True(j.Submissions[0].SubmittedUtc < j.StartedUtc);   // what the import flags as "started again"
        Assert.Equal(early.IdempotencyKey, j.Submissions[0].IdempotencyKey);
    }

    [Fact]
    public void A_listed_student_with_nothing_left_on_the_disk_is_left_out()
    {
        var file = Seal(Package());
        Started(file, "jdoe").Dispose();
        var ana = Started(file, "ana");
        ana.Submit(1, "print(3)");
        ana.Dispose();
        DeleteAttemptRecords();   // jdoe had only the record; ana keeps her press

        var results = OpenOnTeachersPc(Export(file));

        Assert.Equal(["ana"], results.Attempts.Select(a => a.Username));
    }

    // ---- refusals ---------------------------------------------------------------------------------------------

    [Fact]
    public void Nobody_on_this_lab_pc_is_nothing_to_export()
    {
        var export = Export(Seal(Package()));

        Assert.Equal(ResultsExportError.NothingToExport, export.Error);
        Assert.Null(export.File);
    }

    [Fact]
    public void A_wrong_passphrase_exports_nothing()
    {
        var file = Seal(Package());
        Started(file, "jdoe").Dispose();

        var export = Export(file, passphrase: "another-passphrase");

        Assert.Equal(ResultsExportError.WrongPassphraseOrDamaged, export.Error);
        Assert.Null(export.File);
    }

    [Fact]
    public void A_file_that_is_not_a_package_exports_nothing()
    {
        Assert.Equal(ResultsExportError.NotAPackage, Export(Encoding.UTF8.GetBytes("not a zip")).Error);
    }

    [Fact]
    public void A_results_file_picked_instead_of_the_assessment_package_is_the_wrong_kind()
    {
        var file = Seal(Package());
        Started(file, "jdoe").Submit(1, "print(3)");
        var results = Export(file).File!;

        Assert.Equal(ResultsExportError.WrongKind, Export(results).Error);
    }

    [Fact]
    public void Results_larger_than_the_teachers_pc_opens_are_refused()
    {
        var file = Seal(Package(maxSubmissions: null));
        var exam = Started(file, "jdoe");
        for (var i = 0; i < 4; i++) exam.Submit(1, new string('x', 2000));

        var app = new OfflineExams(new LabDraftStore(_folder, _clock), _clock) { MaxResultsBytes = 4000 };
        var export = app.ExportResults(file, Passphrase, "LAB-07");

        Assert.Equal(ResultsExportError.ResultsTooLarge, export.Error);
        Assert.Null(export.File);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void A_lab_pc_name_is_required(string labPc)
    {
        Assert.Throws<ArgumentException>(() => Export(Seal(Package()), labPc: labPc));
    }

    [Fact]
    public void The_lab_pc_name_is_trimmed()
    {
        var file = Seal(Package());
        Started(file, "jdoe").Dispose();

        Assert.Equal("LAB-07", OpenOnTeachersPc(Export(file, labPc: "  LAB-07 ")).LabPc);
    }

    // ---- the list of students on the disk ----------------------------------------------------------------------

    [Fact]
    public void The_list_of_students_names_no_one_on_the_disk()
    {
        var file = Seal(Package());
        Started(file, "jdoe.secret-name").Dispose();
        Started(file, "ana.other-name").Dispose();

        foreach (var path in Directory.GetFiles(_folder, "*", SearchOption.AllDirectories))
        {
            var bytes = File.ReadAllBytes(path);
            foreach (var needle in new[] { "jdoe.secret-name", "ana.other-name" })
            {
                Assert.DoesNotContain(needle, path, StringComparison.OrdinalIgnoreCase);
                Assert.True(bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes(needle)) < 0, $"{needle} in {path}");
            }
        }
    }

    [Fact]
    public void A_lab_clock_set_back_between_two_students_does_not_shorten_the_list()
    {
        // The list is kept for the LATEST deadline on it, not the newest student's (s108: lab clocks are wrong).
        var file = Seal(Package());
        _clock.Now = T0.AddMinutes(50);
        var jdoe = Started(file, "jdoe");               // deadline T0+110
        jdoe.Submit(1, "print(3)");
        var latest = jdoe.DeadlineUtc!.Value;
        jdoe.Dispose();
        _clock.Now = T0.AddMinutes(10);                 // someone set the clock back
        Started(file, "ana").Dispose();                 // deadline T0+70

        _clock.Now = latest + LabDraftStore.KeepAfterDeadline - TimeSpan.FromMinutes(1);
        new LabDraftStore(_folder, _clock).Sweep();

        Assert.Equal(["jdoe"], OpenOnTeachersPc(Export(file)).Attempts.Select(a => a.Username));
    }

    [Fact]
    public void The_sweep_keeps_the_list_until_its_last_student_expires_then_removes_it()
    {
        var file = Seal(Package());
        Started(file, "jdoe").Dispose();                // deadline T0+5+60
        _clock.Now = _clock.Now.AddMinutes(30);
        var ana = Started(file, "ana");                 // deadline T0+35+60
        ana.Submit(1, "print(3)");
        var last = ana.DeadlineUtc!.Value;
        ana.Dispose();

        _clock.Now = last + LabDraftStore.KeepAfterDeadline - TimeSpan.FromMinutes(1);
        new LabDraftStore(_folder, _clock).Sweep();
        Assert.Equal(["ana"], OpenOnTeachersPc(Export(file)).Attempts.Select(a => a.Username));

        _clock.Now = last + LabDraftStore.KeepAfterDeadline;
        new LabDraftStore(_folder, _clock).Sweep();
        Assert.Empty(Directory.Exists(_folder) ? Directory.GetFiles(_folder, "*", SearchOption.AllDirectories) : []);
    }
}
