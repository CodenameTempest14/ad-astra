using System.Diagnostics;
using System.Globalization;
using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Application.Execution;
using AdAstra.Application.Network;
using AdAstra.Application.Settings;
using AdAstra.Domain;
using AdAstra.Execution.Languages;
using AdAstra.Execution.Running;
using AdAstra.Execution.Toolchains;
using AdAstra.Host;
using AdAstra.Infrastructure.Network;
using AdAstra.IntegrationTests.Academic;
using AdAstra.LabClient;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace AdAstra.IntegrationTests.Network;

/// <summary>
/// P06-21 (s110): a full classroom presses Submit at the same moment. 40 lab PCs (LAB-01..LAB-40), each with its own pinned
/// <see cref="HttpHostClient"/> (its own TLS connection), its own student and its own encrypted queue, sign in and start
/// first; then all 40 send through their <see cref="SubmissionOutbox"/> at once. The host is made the way the app makes it
/// (<see cref="HostRuntime"/>, the <see cref="GradingWorker"/> on the real engine, real Python). Half the class sends a right
/// program, half a half-right one, so each mark shows the row was graded on its OWN code.
/// <para>Required: every receipt inside one minute, exactly one row per student, the grading queue drains (nothing left
/// Queued or Grading), every mark right. The numbers (receipt times, time until the queue is empty, gradings per second)
/// go to the test output and, when <c>ADASTRA_LOAD_REPORT</c> names a file, to that file.</para>
/// </summary>
[Trait("Category", "Integration")]
[Trait("Category", "Load")]
[Collection(nameof(LoadCollection))]
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public sealed class ClassroomLoadTests : IDisposable
{
    public const int Students = 40;
    private const string Password = "Student-2026a";
    private const string SumRight = "a, b = map(int, input().split())\nprint(a + b)\n";
    private const string SumHalf = "a, b = map(int, input().split())\nprint(a + b if a > 0 else 99)\n";   // visible + 1 hidden of 3

    /// <summary>The requirement: every student's Submit is received within one minute.</summary>
    public static readonly TimeSpan ReceiptLimit = TimeSpan.FromMinutes(1);

    /// <summary>Upper bound for the queue to drain; generous on purpose, the real number is recorded.</summary>
    public static readonly TimeSpan DrainLimit = TimeSpan.FromMinutes(5);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "adastra-it-load-" + Guid.NewGuid().ToString("N"));
    private readonly AcademicTestBed _bed = new();
    private readonly List<IDisposable> _owned = [];

    public void Dispose()
    {
        foreach (var d in Enumerable.Reverse(_owned)) d.Dispose();
        _bed.Dispose();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>One Python question (1 visible, 2 hidden tests, 10 points), feedback at once, given to a class of 40.</summary>
    private async Task<(long Assessment, List<string> UserNames)> ClassAsync()
    {
        var guard = new Guard(_bed.Factory, _bed.Clock);
        var questions = new QuestionService(_bed.Factory, guard, _bed.Clock);
        var tests = new TestCaseService(_bed.Factory, guard, _bed.Clock);
        var assessments = new AssessmentService(_bed.Factory, guard, _bed.Clock);
        var admin = _bed.Admin();
        var teacher = _bed.Teacher();
        var ids = await _bed.BuildBasicAsync(admin);
        Assert.True((await _bed.Service.AssignTeacherAsync(admin, ids.Section, teacher.UserId)).Succeeded);

        var names = new List<string>();
        for (var i = 0; i < Students; i++)
        {
            var student = _bed.Student();
            Assert.True((await _bed.Service.EnrolAsync(admin, ids.Section, student.UserId)).Succeeded);
            HostTestServer.SetPassword(_bed.Factory, student.UserId, Password);
            using var db = _bed.Factory.Create();
            names.Add(db.Users.Single(u => u.Id == student.UserId).Username);
        }

        var question = (await questions.CreateAsync(teacher, new("Sum", "Read a and b, print a + b.", "# your code", "python", QuestionDifficulty.Easy, "", false,
            ScoringMode.PartialCredit, SumRight))).Id!.Value;
        Assert.True((await tests.AddAsync(teacher, question, new("1 2", "3\n", false, ComparisonKind.Exact, 0, 0, 1m))).Succeeded);
        Assert.True((await tests.AddAsync(teacher, question, new("40 2", "42\n", true, ComparisonKind.Exact, 0, 0, 1m))).Succeeded);
        Assert.True((await tests.AddAsync(teacher, question, new("-5 5", "0\n", true, ComparisonKind.Exact, 0, 0, 1m))).Succeeded);
        using (var db = _bed.Factory.Create()) { db.Questions.Single(q => q.Id == question).IsReady = true; db.SaveChanges(); }
        var assessment = (await assessments.CreateAsync(teacher, new("Quiz", "One program.", AssessmentMode.Assignment, null, 0m, FeedbackRelease.Immediately))).Id!.Value;
        Assert.True((await assessments.AddQuestionAsync(teacher, assessment, question, 10m)).Succeeded);
        Assert.True((await assessments.PublishAsync(teacher, assessment)).Succeeded);
        Assert.True((await assessments.SetScheduleAsync(teacher, assessment, [new ScheduleEntry(ids.Section, null, null, null)])).Succeeded);
        return (assessment, names);
    }

    private sealed record LabPc(int Index, string Name, HttpHostClient Client, string Token, long AttemptId, SubmissionOutbox Outbox);

    /// <param name="workers">Grading workers; 0 = the app's own default (<see cref="GradingWorkerOptions.Default"/>).</param>
    /// <param name="engineSlots">Programs run at once on the teacher's PC; 0 = the app's own default (one per core).</param>
    [Theory]
    [InlineData(0, 0)]   // the app's own set-up on this PC
    [InlineData(2, 2)]   // a small teacher PC
    public async Task Forty_lab_pcs_submit_at_the_same_moment_every_receipt_comes_within_a_minute_and_the_queue_drains_with_every_mark_right(
        int workers, int engineSlots)
    {
        var options = workers == 0 ? GradingWorkerOptions.Default : GradingWorkerOptions.Default with { Parallelism = workers };
        var slots = engineSlots == 0 ? ConcurrencyLimitedExecutor.DefaultLimit : engineSlots;
        var (assessment, userNames) = await ClassAsync();

        // ---- the teacher's PC, as the app starts it ----------------------------------------------------------------------
        var toolchains = new ToolchainService(new PathExecutableLocator(), new SystemProcessRunner(), new AppSettings());
        using var engine = new ConcurrencyLimitedExecutor(new LanguageExecutor(toolchains, new UntrustedProcessRunner(), [new PythonAdapter()], Path.Combine(_folder, "runs")), slots);
        var found = new HostCertificateStore(Path.Combine(_folder, "host-certificate.dat"), "teacher-pc", TimeProvider.System).LoadOrCreate();
        using var certificate = found.Certificate!;
        var guard = new Guard(_bed.Factory, _bed.Clock);
        var auth = new AuthenticationService(_bed.Factory, HostTestServer.Hasher, _bed.Clock, guard);
        var services = new HostServices(new NetworkSessionService(_bed.Factory, auth, _bed.Clock), new MyAssessmentsService(_bed.Factory, guard, _bed.Clock),
            new AttemptService(_bed.Factory, guard, _bed.Clock));
        var worker = new GradingWorker(new GradingService(_bed.Factory, new ExecutorHiddenTestRunner(engine), _bed.Clock, NullLogger<GradingService>.Instance),
            options, TimeProvider.System, NullLogger<GradingWorker>.Instance);
        var started = await HostRuntime.StartAsync(certificate, System.Net.IPAddress.Loopback, 0, services, worker.RunAsync, NullLogger.Instance,
            TimeSpan.FromSeconds(10), Ct);
        Assert.Null(started.Problem);
        await using var host = started.Runtime!;
        var address = new Uri($"https://127.0.0.1:{host.Port}");
        var code = ConnectionCode.For(certificate.RawData);

        // ---- 40 lab PCs sign in and start (before the minute that counts) -------------------------------------------------
        async Task<LabPc> ReadyAsync(int i)
        {
            var name = "LAB-" + (i + 1).ToString("00", CultureInfo.InvariantCulture);
            var client = new HttpHostClient(address, code, name, TimeSpan.FromSeconds(60));
            lock (_owned) _owned.Add(client);
            var signIn = await client.SignInAsync(new SignInRequest(userNames[i], Password, name), Ct);
            Assert.True(signIn.IsOk, $"{name}: sign-in {signIn.Error} {signIn.Message}");
            var attempt = await client.StartAttemptAsync(signIn.Value!.Token, new StartAttemptRequest(assessment), Ct);
            Assert.True(attempt.IsOk, $"{name}: start {attempt.Error} {attempt.Message}");
            var drafts = new LabDraftStore(Path.Combine(_folder, "drafts-" + name), new FakeTimeProvider(_bed.Clock.GetUtcNow()))
                .Open(code, attempt.Value!.AttemptId, attempt.Value.DraftKey, attempt.Value.DeadlineUtc);
            lock (_owned) _owned.Add(drafts);
            return new LabPc(i, name, client, signIn.Value.Token, attempt.Value.AttemptId,
                new SubmissionOutbox(client, attempt.Value.AttemptId, drafts, TimeProvider.System));
        }
        var labs = await Task.WhenAll(Enumerable.Range(0, Students).Select(ReadyAsync));

        // ---- the burst: all 40 press Submit at the same moment ------------------------------------------------------------
        var go = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var clock = Stopwatch.StartNew();
        async Task<(LabPc Lab, OutboxReport Report, TimeSpan Took)> SubmitAsync(LabPc lab)
        {
            await go.Task;   // every lab PC waits here; one signal lets all 40 press at once
            var pressed = clock.Elapsed;
            lab.Outbox.Enqueue(1, lab.Index % 2 == 0 ? SumRight : SumHalf);
            var report = await lab.Outbox.SendPendingAsync(lab.Token, Ct);
            return (lab, report, clock.Elapsed - pressed);
        }
        var pressing = labs.Select(l => Task.Run(() => SubmitAsync(l), Ct)).ToList();
        await Task.Delay(200, Ct);   // all 40 are waiting at the line
        var burstStart = clock.Elapsed;
        go.SetResult();
        var sends = await Task.WhenAll(pressing);
        var lastReceipt = clock.Elapsed - burstStart;

        foreach (var (lab, report, _) in sends)
        {
            Assert.True(report.StoppedBy is null && report.Refused.Count == 0, $"{lab.Name}: stopped by {report.StoppedBy}, refused {report.Refused.Count}");
            Assert.Equal(1, Assert.Single(report.Sent).Receipt.SubmissionNumber);
            Assert.Equal(0, lab.Outbox.Count);
        }
        var took = sends.Select(s => s.Took).Order().ToList();
        Assert.True(took[^1] < ReceiptLimit, $"slowest receipt {took[^1].TotalSeconds:0.0} s, limit {ReceiptLimit.TotalSeconds} s");

        // ---- the queue drains ---------------------------------------------------------------------------------------------
        var peakWaiting = 0;
        while (true)
        {
            int graded, waiting;
            using (var db = _bed.Factory.Create())
            {
                graded = db.Submissions.Count(s => s.Status == SubmissionStatus.Graded);
                waiting = db.Submissions.Count(s => s.Status != SubmissionStatus.Graded);
            }
            peakWaiting = Math.Max(peakWaiting, waiting);
            if (graded == Students && waiting == 0) break;
            Assert.True(clock.Elapsed - burstStart < DrainLimit, $"queue not drained after {DrainLimit.TotalMinutes} min: {graded} graded, {waiting} waiting");
            await Task.Delay(100, Ct);
        }
        var drained = clock.Elapsed - burstStart;

        // ---- every row once, every mark right ------------------------------------------------------------------------------
        using (var db = _bed.Factory.Create())
        {
            var rows = db.Submissions.ToList();
            Assert.Equal(Students, rows.Count);
            Assert.Equal(Students, rows.Select(r => r.AttemptId).Distinct().Count());
            Assert.Equal(Students, db.AuditEvents.Count(a => a.Action == GradingService.GradedAction));
        }
        foreach (var lab in labs)
        {
            var results = await lab.Client.ResultsAsync(lab.Token, lab.AttemptId, Ct);
            Assert.True(results.IsOk, $"{lab.Name}: results {results.Error}");
            var mark = Assert.Single(results.Value!.Questions);
            Assert.Equal((1, lab.Index % 2 == 0 ? 10m : 6.67m), (mark.SubmissionNumber, mark.Score));
        }

        // ---- the numbers ---------------------------------------------------------------------------------------------------
        static string S(TimeSpan t) => t.TotalSeconds.ToString("0.00", CultureInfo.InvariantCulture) + " s";
        var line = string.Create(CultureInfo.InvariantCulture,
            $"P06-21 load {DateTime.UtcNow:yyyy-MM-dd HH:mm}Z | cores {Environment.ProcessorCount} | workers {options.Parallelism} | engine slots {slots} | " +
            $"{Students} submits at once | receipt median {S(took[took.Count / 2])}, p95 {S(took[(int)Math.Ceiling(took.Count * 0.95) - 1])}, slowest {S(took[^1])}, " +
            $"all received {S(lastReceipt)} | peak waiting {peakWaiting} | queue empty {S(drained)} | {Students / drained.TotalSeconds:0.00} gradings/s");
        TestContext.Current.TestOutputHelper?.WriteLine(line);
        if (Environment.GetEnvironmentVariable("ADASTRA_LOAD_REPORT") is { Length: > 0 } reportFile) File.AppendAllText(reportFile, line + Environment.NewLine);
    }
}

/// <summary>
/// The load tests run ALONE, after every other test of this project (s110): 40 clients and the real engine at full speed
/// made other timing tests running beside them fail (a Phase 3 flood test, the grading worker's back-off), and those
/// would hide what they really measure.
/// </summary>
[CollectionDefinition(nameof(LoadCollection), DisableParallelization = true)]
public sealed class LoadCollection;
