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
/// P06-20 (s109): one classroom exam from start to end. The teacher sets it up through the real services (Exam mode, two
/// questions, a 60-minute time limit, 15 extra minutes for one student). The host is made the way the app makes it
/// (<see cref="HostCertificateStore"/>, <see cref="HostRuntime"/>, the <see cref="GradingWorker"/> on the real engine).
/// THREE lab PCs, each with its own PC name, student, encrypted draft folder and engine, work AT THE SAME TIME through the
/// lab PC's real client stack: <see cref="HttpHostClient"/> pinned by the connection code, <see cref="LabDraftStore"/>,
/// <see cref="SubmissionOutbox"/>, <see cref="VisibleTestRunner"/>. Needs Python on the PATH, like the other real-engine tests.
/// <para>What one student alone (<see cref="HostEndToEndTests"/>) cannot show: every mark lands on the right student; one
/// attempt, deadline and key each; nobody reads another's marks or uses another's session from another PC; and the time
/// running out ends each student's exam at THEIR deadline.</para>
/// </summary>
[Trait("Category", "Integration")]
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public sealed class ClassroomExamEndToEndTests : IDisposable
{
    private const string Password = "Student-2026a";
    private const int TimeLimitMinutes = 60;
    private const int ExtraMinutes = 15;

    private const string SumRight = "a, b = map(int, input().split())\nprint(a + b)\n";
    private const string SumHalf = "a, b = map(int, input().split())\nprint(a + b if a > 0 else 99)\n";   // visible + 1 hidden of 3
    private const string ShoutRight = "print(input().upper())\n";
    private const string ShoutWrong = "print(input())\n";                                               // 0 of 2

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "adastra-it-classroom-" + Guid.NewGuid().ToString("N"));
    private readonly AcademicTestBed _bed = new();
    private readonly ConcurrencyLimitedExecutor _hostEngine;
    private readonly List<IDisposable> _owned = [];

    public ClassroomExamEndToEndTests() => _hostEngine = Engine("host-runs");

    public void Dispose()
    {
        foreach (var d in Enumerable.Reverse(_owned)) d.Dispose();
        _hostEngine.Dispose();
        _bed.Dispose();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A real engine (real Python, Job Object runner) whose run folders live under <paramref name="runs"/>.</summary>
    private ConcurrencyLimitedExecutor Engine(string runs)
    {
        var toolchains = new ToolchainService(new PathExecutableLocator(), new SystemProcessRunner(), new AppSettings());
        return new ConcurrencyLimitedExecutor(new LanguageExecutor(toolchains, new UntrustedProcessRunner(), [new PythonAdapter()], Path.Combine(_folder, runs)), 2);
    }

    private sealed record Student(long UserId, string UserName, string LabPc);

    /// <summary>
    /// The teacher's side, all through the real services: two ready questions, an Exam with 3 submissions per question and
    /// feedback at once, given to the class with a 60-minute limit (window open 3 hours), and 15 extra minutes for Cy.
    /// </summary>
    private async Task<(long Assessment, Student Ana, Student Ben, Student Cy)> ExamAsync()
    {
        var guard = new Guard(_bed.Factory, _bed.Clock);
        var questions = new QuestionService(_bed.Factory, guard, _bed.Clock);
        var tests = new TestCaseService(_bed.Factory, guard, _bed.Clock);
        var assessments = new AssessmentService(_bed.Factory, guard, _bed.Clock);
        var admin = _bed.Admin();
        var teacher = _bed.Teacher();
        var ids = await _bed.BuildBasicAsync(admin);
        Assert.True((await _bed.Service.AssignTeacherAsync(admin, ids.Section, teacher.UserId)).Succeeded);

        Student Enrolled(string labPc)
        {
            var actor = _bed.Student();
            Assert.True(_bed.Service.EnrolAsync(admin, ids.Section, actor.UserId).GetAwaiter().GetResult().Succeeded);
            HostTestServer.SetPassword(_bed.Factory, actor.UserId, Password);
            using var db = _bed.Factory.Create();
            return new Student(actor.UserId, db.Users.Single(u => u.Id == actor.UserId).Username, labPc);
        }
        var ana = Enrolled("LAB-01");
        var ben = Enrolled("LAB-02");
        var cy = Enrolled("LAB-03");

        var sum = (await questions.CreateAsync(teacher, new("Sum", "Read a and b, print a + b.", "# your code", "python", QuestionDifficulty.Easy, "", false,
            ScoringMode.PartialCredit, SumRight))).Id!.Value;
        Assert.True((await tests.AddAsync(teacher, sum, new("1 2", "3\n", false, ComparisonKind.Exact, 0, 0, 1m))).Succeeded);
        Assert.True((await tests.AddAsync(teacher, sum, new("40 2", "42\n", true, ComparisonKind.Exact, 0, 0, 1m))).Succeeded);
        Assert.True((await tests.AddAsync(teacher, sum, new("-5 5", "0\n", true, ComparisonKind.Exact, 0, 0, 1m))).Succeeded);
        var shout = (await questions.CreateAsync(teacher, new("Shout", "Print the line in capitals.", "# your code", "python", QuestionDifficulty.Easy, "", false,
            ScoringMode.PartialCredit, ShoutRight))).Id!.Value;
        Assert.True((await tests.AddAsync(teacher, shout, new("hi", "HI\n", false, ComparisonKind.Exact, 0, 0, 1m))).Succeeded);
        Assert.True((await tests.AddAsync(teacher, shout, new("Ad Astra", "AD ASTRA\n", true, ComparisonKind.Exact, 0, 0, 1m))).Succeeded);
        using (var db = _bed.Factory.Create())
        {
            foreach (var q in db.Questions.Where(q => q.Id == sum || q.Id == shout)) q.IsReady = true;
            db.SaveChanges();
        }

        var exam = await assessments.CreateAsync(teacher, new("Midterm", "Two short programs.", AssessmentMode.Exam, 3, 0m, FeedbackRelease.Immediately));
        Assert.True(exam.Succeeded, string.Join("; ", exam.Problems.Select(p => p.Message)));
        var assessment = exam.Id!.Value;
        Assert.True((await assessments.AddQuestionAsync(teacher, assessment, sum, 10m)).Succeeded);
        Assert.True((await assessments.AddQuestionAsync(teacher, assessment, shout, 10m)).Succeeded);
        var published = await assessments.PublishAsync(teacher, assessment);
        Assert.True(published.Succeeded, string.Join("; ", published.Problems.Select(p => p.Message)));
        var now = _bed.Clock.GetUtcNow().UtcDateTime;
        var schedule = await assessments.SetScheduleAsync(teacher, assessment, [new ScheduleEntry(ids.Section, null, now.AddHours(3), TimeLimitMinutes)]);
        Assert.True(schedule.Succeeded, string.Join("; ", schedule.Problems.Select(p => p.Message)));
        var extra = await assessments.SetAccommodationsAsync(teacher, assessment, [new AccommodationEntry(cy.UserId, ExtraMinutes, null, null)]);
        Assert.True(extra.Succeeded, string.Join("; ", extra.Problems.Select(p => p.Message)));
        return (assessment, ana, ben, cy);
    }

    /// <summary>One lab PC: its own client (its PC name), its own draft folder and clock, its own engine for Run.</summary>
    private sealed class LabPc(HttpHostClient client, string connectionCode, LabDraftStore store, FakeTimeProvider clock, VisibleTestRunner runner)
    {
        public HttpHostClient Client { get; } = client;
        public string ConnectionCode { get; } = connectionCode;
        public LabDraftStore Store { get; } = store;
        public FakeTimeProvider Clock { get; } = clock;
        public VisibleTestRunner Runner { get; } = runner;
        public string Token { get; set; } = "";
        public AttemptResponse Attempt { get; set; } = null!;
        public AttemptDrafts Drafts { get; set; } = null!;
        public SubmissionOutbox Outbox { get; set; } = null!;
    }

    private LabPc NewLabPc(Uri host, string code, Student student)
    {
        var client = new HttpHostClient(host, code, student.LabPc, TimeSpan.FromSeconds(30));
        _owned.Add(client);
        var engine = Engine("lab-runs-" + student.LabPc);
        _owned.Add(engine);
        // The lab PC's clock agrees with the teacher's PC here (P06-22 covers clocks that do not).
        var clock = new FakeTimeProvider(_bed.Clock.GetUtcNow());
        return new LabPc(client, code, new LabDraftStore(Path.Combine(_folder, "drafts-" + student.LabPc), clock), clock,
            new VisibleTestRunner(engine, NullLogger<VisibleTestRunner>.Instance));
    }

    /// <summary>What a student does first on any lab PC: connect, sign in, find the exam, start it, open the encrypted store.</summary>
    private static async Task<StudentAssessmentSummary> SignInAndStartAsync(LabPc lab, Student student, long assessment)
    {
        Assert.True((await lab.Client.PingAsync(Ct)).IsOk, $"{student.LabPc}: ping");
        var signIn = await lab.Client.SignInAsync(new SignInRequest(student.UserName, Password, student.LabPc), Ct);
        Assert.True(signIn.IsOk, $"{student.LabPc}: sign-in {signIn.Error} {signIn.Message}");
        lab.Token = signIn.Value!.Token;

        var mine = await lab.Client.MyAssessmentsAsync(lab.Token, Ct);
        Assert.True(mine.IsOk, $"{student.LabPc}: my assessments {mine.Error}");
        var listed = Assert.Single(mine.Value!.Assessments);
        Assert.Equal((assessment, "Midterm", AssessmentMode.Exam), (listed.AssessmentId, listed.Title, listed.Mode));

        var started = await lab.Client.StartAttemptAsync(lab.Token, new StartAttemptRequest(assessment), Ct);
        Assert.True(started.IsOk, $"{student.LabPc}: start {started.Error} {started.Message}");
        lab.Attempt = started.Value!;
        Assert.Equal([1, 2], lab.Attempt.Questions.Select(q => q.Position));
        lab.Drafts = lab.Store.Open(lab.ConnectionCode, lab.Attempt.AttemptId, lab.Attempt.DraftKey, lab.Attempt.DeadlineUtc);
        lab.Outbox = new SubmissionOutbox(lab.Client, lab.Attempt.AttemptId, lab.Drafts, lab.Clock);
        return listed;
    }

    /// <summary>The student types (draft kept on the lab PC AND on the host), then presses Submit (queued first, then sent).</summary>
    private static async Task<SubmissionReceipt> TypeAndSubmitAsync(LabPc lab, int position, string code)
    {
        lab.Drafts.Save(position, code);
        Assert.True((await lab.Client.SaveDraftAsync(lab.Token, new SaveDraftRequest(lab.Attempt.AttemptId, position, code), Ct)).IsOk);
        lab.Outbox.Enqueue(position, code);
        var report = await lab.Outbox.SendPendingAsync(lab.Token, Ct);
        Assert.Null(report.StoppedBy);
        Assert.Empty(report.Refused);
        Assert.Equal(0, lab.Outbox.Count);
        return Assert.Single(report.Sent).Receipt;
    }

    /// <summary>Asks the host for the student's marks until every question shows the expected submission number graded.</summary>
    private static async Task<ResultsResponse> MarksWhenGradedAsync(LabPc lab, params int?[] expectedNumbers)
    {
        for (var i = 0; i < 1200; i++)
        {
            var results = await lab.Client.ResultsAsync(lab.Token, lab.Attempt.AttemptId, Ct);
            Assert.True(results.IsOk, $"results: {results.Error} {results.Message}");
            if (results.Value!.Questions.Select(q => q.SubmissionNumber).SequenceEqual(expectedNumbers)) return results.Value;
            await Task.Delay(100, Ct);
        }
        throw new Xunit.Sdk.XunitException($"The marks for attempt {lab.Attempt.AttemptId} were not graded in time.");
    }

    /// <summary>The host's draft rows of one attempt, question 1 first.</summary>
    private List<string> HostDrafts(long attemptId)
    {
        using var db = _bed.Factory.Create();
        return [.. db.Drafts.Where(d => d.AttemptId == attemptId).OrderBy(d => d.AssessmentQuestionId).Select(d => d.Code)];
    }

    /// <summary>
    /// Exam time passes, five minutes at a time, on the teacher's PC and every lab PC alike. Each lab PC talks to the host at
    /// every step, as the workspace does while a student works (a session ends after 60 minutes with NO call, D-047; a
    /// 61-minute jump with every PC silent would sign everyone out, which a real exam never does).
    /// </summary>
    private async Task ExamMinutesPassAsync(int minutes, params LabPc[] labs)
    {
        for (var done = 0; done < minutes; done += 5)
        {
            var step = TimeSpan.FromMinutes(Math.Min(5, minutes - done));
            _bed.Clock.Advance(step);
            foreach (var lab in labs)
            {
                lab.Clock.Advance(step);
                Assert.True((await lab.Client.ResultsAsync(lab.Token, lab.Attempt.AttemptId, Ct)).IsOk, "the session must stay alive while the student works");
            }
        }
    }

    [Fact]
    public async Task Three_lab_pcs_take_an_exam_at_the_same_time_and_each_student_gets_only_their_own_marks_by_their_own_deadline()
    {
        var (assessment, ana, ben, cy) = await ExamAsync();

        // ---- the teacher's PC: certificate from its store, host + grading worker as the app starts them ----------------
        var found = new HostCertificateStore(Path.Combine(_folder, "host-certificate.dat"), "teacher-pc", TimeProvider.System).LoadOrCreate();
        using var certificate = found.Certificate!;
        var guard = new Guard(_bed.Factory, _bed.Clock);
        var auth = new AuthenticationService(_bed.Factory, HostTestServer.Hasher, _bed.Clock, guard);
        var services = new HostServices(new NetworkSessionService(_bed.Factory, auth, _bed.Clock), new MyAssessmentsService(_bed.Factory, guard, _bed.Clock),
            new AttemptService(_bed.Factory, guard, _bed.Clock));
        // The worker idles on the real clock (the exam's clock is the fake one, moved only on purpose below).
        var worker = new GradingWorker(new GradingService(_bed.Factory, new ExecutorHiddenTestRunner(_hostEngine), _bed.Clock, NullLogger<GradingService>.Instance),
            new GradingWorkerOptions(2, TimeSpan.FromMilliseconds(200), TimeSpan.FromSeconds(5)), TimeProvider.System, NullLogger<GradingWorker>.Instance);
        var started = await HostRuntime.StartAsync(certificate, System.Net.IPAddress.Loopback, 0, services, worker.RunAsync, NullLogger.Instance,
            TimeSpan.FromSeconds(10), Ct);
        Assert.Null(started.Problem);
        await using var host = started.Runtime!;

        // ---- each lab PC knows only the address and the connection code the teacher reads out -------------------------
        var address = new Uri($"https://127.0.0.1:{host.Port}");
        var code = ConnectionCode.For(certificate.RawData);
        var labA = NewLabPc(address, code, ana);
        var labB = NewLabPc(address, code, ben);
        var labC = NewLabPc(address, code, cy);
        var examStart = _bed.Clock.GetUtcNow().UtcDateTime;

        // ---- the exam: three students at the same time -----------------------------------------------------------------
        async Task<ResultsResponse> AnaAsync()
        {
            var listed = await SignInAndStartAsync(labA, ana, assessment);
            Assert.Equal(TimeLimitMinutes, listed.TimeLimitMinutes);
            // Run on her own PC first: the visible test passes; the two hidden ones are only a number.
            var run = await labA.Runner.RunAsync(labA.Attempt.Questions[0], SumRight, Ct);
            Assert.False(run.CouldNotRun, "the lab PC's engine could not run Python");
            Assert.Equal((1, 1, 2), (run.PassedCount, run.VisibleTotal, run.HiddenCount));
            await TypeAndSubmitAsync(labA, 1, SumRight);
            await TypeAndSubmitAsync(labA, 2, ShoutRight);
            return await MarksWhenGradedAsync(labA, 1, 1);
        }

        async Task<ResultsResponse> BenAsync()
        {
            await SignInAndStartAsync(labB, ben, assessment);
            Assert.Equal(1, (await TypeAndSubmitAsync(labB, 1, SumHalf)).SubmissionNumber);
            var half = await MarksWhenGradedAsync(labB, 1, null);
            Assert.Equal(6.67m, half.Questions[0].Score);
            Assert.Equal(2, (await TypeAndSubmitAsync(labB, 1, SumRight)).SubmissionNumber);   // the fix: submission 2 counts
            await TypeAndSubmitAsync(labB, 2, ShoutWrong);
            return await MarksWhenGradedAsync(labB, 2, 1);
        }

        async Task<ResultsResponse> CyAsync()
        {
            var listed = await SignInAndStartAsync(labC, cy, assessment);
            Assert.Equal(TimeLimitMinutes + ExtraMinutes, listed.TimeLimitMinutes);   // his accommodation, applied by the host
            await TypeAndSubmitAsync(labC, 1, SumRight);
            // Question 2 is still being typed: a draft only, on the lab PC and on the host.
            labC.Drafts.Save(2, "print(input()  # not done");
            Assert.True((await labC.Client.SaveDraftAsync(labC.Token, new SaveDraftRequest(labC.Attempt.AttemptId, 2, "print(input()  # not done"), Ct)).IsOk);
            return await MarksWhenGradedAsync(labC, 1, null);
        }

        var marks = await Task.WhenAll(AnaAsync(), BenAsync(), CyAsync());

        // ---- every mark on the right student (worked out by hand: 3 tests on Sum, 2 on Shout, 10 points each) ----------
        Assert.Equal([new(1, 10m, 1, 10m, 1, 1, 2, 2), new(2, 10m, 1, 10m, 1, 1, 1, 1)], marks[0].Questions);       // Ana 20
        Assert.Equal([new(1, 10m, 2, 10m, 1, 1, 2, 2), new(2, 10m, 1, 0m, 0, 1, 0, 1)], marks[1].Questions);        // Ben 10
        Assert.Equal([new(1, 10m, 1, 10m, 1, 1, 2, 2), new(2, 10m, null, null, 0, 1, null, 1)], marks[2].Questions); // Cy 10 so far

        // One attempt each, its own key, its own deadline: 60 minutes, 75 for Cy.
        var labs = new[] { labA, labB, labC };
        Assert.Equal(3, labs.Select(l => l.Attempt.AttemptId).Distinct().Count());
        Assert.Equal(3, labs.Select(l => l.Attempt.DraftKey).Distinct().Count());
        foreach (var lab in labs) Assert.Equal(examStart, lab.Attempt.StartedUtc);
        Assert.Equal(examStart.AddMinutes(TimeLimitMinutes), labA.Attempt.DeadlineUtc);
        Assert.Equal(examStart.AddMinutes(TimeLimitMinutes), labB.Attempt.DeadlineUtc);
        Assert.Equal(examStart.AddMinutes(TimeLimitMinutes + ExtraMinutes), labC.Attempt.DeadlineUtc);

        // ---- nobody reaches another student's work --------------------------------------------------------------------
        var anaReadsBen = await labA.Client.ResultsAsync(labA.Token, labB.Attempt.AttemptId, Ct);
        Assert.Equal((HostCallError.Refused, HostRefusalCodes.AttemptNotFound), (anaReadsBen.Error, anaReadsBen.RefusalCode));
        var anaSubmitsForBen = await labA.Client.SubmitAsync(labA.Token, new SubmitRequest(labB.Attempt.AttemptId, 2, ShoutRight, Guid.NewGuid()), Ct);
        Assert.Equal((HostCallError.Refused, HostRefusalCodes.AttemptNotFound), (anaSubmitsForBen.Error, anaSubmitsForBen.RefusalCode));
        // Ana's token carried to Ben's PC (copied) is not a session there, and the host ends it as stolen (s93): Ana's own PC
        // is signed out too, with an audit row. She signs in again on LAB-01 and gets the SAME attempt and key back.
        var anaOnLab02 = await labB.Client.ResultsAsync(labA.Token, labA.Attempt.AttemptId, Ct);
        Assert.Equal(HostCallError.SignedOut, anaOnLab02.Error);
        Assert.Equal(HostCallError.SignedOut, (await labA.Client.ResultsAsync(labA.Token, labA.Attempt.AttemptId, Ct)).Error);
        Assert.Single(_bed.Audits("SessionRefused"), a => a.Details!.Contains("LAB-01") && a.Details.Contains("LAB-02"));
        var before = labA.Attempt;
        labA.Drafts.Dispose();
        await SignInAndStartAsync(labA, ana, assessment);
        Assert.Equal((before.AttemptId, before.StartedUtc, before.DeadlineUtc, before.DraftKey),
            (labA.Attempt.AttemptId, labA.Attempt.StartedUtc, labA.Attempt.DeadlineUtc, labA.Attempt.DraftKey));
        Assert.Equal(ShoutRight, labA.Drafts.Read(2));   // her draft on LAB-01 opens with the same key

        // ---- the time runs out: at 61 minutes Ana and Ben are done; Cy still has his 15 extra minutes -------------------
        await ExamMinutesPassAsync(TimeLimitMinutes + 1, labs);
        labB.Outbox.Enqueue(2, ShoutRight);
        var late = await labB.Outbox.SendPendingAsync(labB.Token, Ct);
        Assert.Equal(HostRefusalCodes.AssessmentEnded, Assert.Single(late.Refused).RefusalCode);
        Assert.Equal(0, labB.Outbox.Count);   // a refusal for good is not kept

        // His draft is where he left it, on his PC and on the host.
        Assert.Equal("print(input()  # not done", labC.Drafts.Read(2));
        Assert.Equal(["print(input()  # not done"], HostDrafts(labC.Attempt.AttemptId).Skip(1));
        Assert.Equal(1, (await TypeAndSubmitAsync(labC, 2, ShoutRight)).SubmissionNumber);
        var cyFinal = await MarksWhenGradedAsync(labC, 1, 1);
        Assert.Equal([10m, 10m], cyFinal.Questions.Select(q => q.Score));

        // At 76 minutes Cy's time is over too.
        await ExamMinutesPassAsync(ExtraMinutes, labs);
        labC.Outbox.Enqueue(2, ShoutWrong);
        Assert.Equal(HostRefusalCodes.AssessmentEnded, Assert.Single((await labC.Outbox.SendPendingAsync(labC.Token, Ct)).Refused).RefusalCode);

        // ---- the host's own record of the exam --------------------------------------------------------------------------
        using var db = _bed.Factory.Create();
        var attempts = db.Attempts.Where(a => a.AssessmentId == assessment).ToList();
        Assert.Equal(new[] { ana.UserId, ben.UserId, cy.UserId }.Order(), attempts.Select(a => a.StudentUserId).Order());
        int Rows(LabPc lab) => db.Submissions.Count(s => s.AttemptId == lab.Attempt.AttemptId);
        Assert.Equal((2, 3, 2), (Rows(labA), Rows(labB), Rows(labC)));   // the late ones never became rows
        Assert.All(db.Submissions.ToList(), s => Assert.Equal(SubmissionStatus.Graded, s.Status));
        Assert.Equal(7, db.AuditEvents.Count(a => a.Action == GradingService.GradedAction));
        // The host keeps each student's latest code per question (one draft row each, replaced on every save).
        Assert.Equal([SumRight, ShoutRight], HostDrafts(labA.Attempt.AttemptId));
        Assert.Equal([SumRight, ShoutWrong], HostDrafts(labB.Attempt.AttemptId));
        Assert.Equal([SumRight, ShoutRight], HostDrafts(labC.Attempt.AttemptId));
        // Each student's sessions name their own lab PC; Ana's first one was ended by the copied token, her second is live.
        var sessions = db.ClientSessions.Join(db.LabPcs, s => s.LabPcId, p => p.Id, (s, p) => new { s.UserId, p.Name, Ended = s.EndedUtc != null })
            .OrderBy(x => x.UserId).ThenBy(x => x.Ended ? 0 : 1).ToList();
        Assert.Equal([(ana.UserId, "LAB-01", true), (ana.UserId, "LAB-01", false), (ben.UserId, "LAB-02", false), (cy.UserId, "LAB-03", false)],
            sessions.Select(x => (x.UserId, x.Name, x.Ended)));
    }
}
