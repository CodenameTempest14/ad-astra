using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Application.Execution;
using AdAstra.Application.Network;
using AdAstra.Domain;
using AdAstra.IntegrationTests.Academic;
using AdAstra.LabClient;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace AdAstra.IntegrationTests.Network;

/// <summary>
/// P06-22 (s108): failures mid-exam, against a REAL host over the pinned HTTPS link with the lab PC's real client and
/// its real encrypted store. Already covered elsewhere, and cited at the tick: the cable pulled with submissions queued
/// (<see cref="OutboxOverTheLinkTests"/>), Run with the host gone (<see cref="VisibleRunOfflineTests"/>), the wrong code
/// at connect time (<c>HostTransportTests</c>, <c>LabConnectOverTheLinkTests</c>). This file holds the rest:
/// <list type="bullet">
/// <item>the teacher's app restarted as a new process (nothing in memory survives);</item>
/// <item>the lab app restarted while the cable is out, on a lab PC whose clock runs ahead;</item>
/// <item>another host (another certificate) at the host's address mid-exam;</item>
/// <item>a lab PC clock outside the host certificate's dates.</item>
/// </list>
/// What the host's table shows afterwards is the point: every submission exactly once, in order, and nothing to the impostor.
/// </summary>
[Trait("Category", "Integration")]
public sealed class FailureOverTheLinkTests : IDisposable
{
    private const string Password = "Student-2026a";

    private readonly AcademicTestBed _bed = new();
    private readonly string _drafts = Path.Combine(Path.GetTempPath(), "adastra-failure-link-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        _bed.Dispose();
        if (Directory.Exists(_drafts)) Directory.Delete(_drafts, recursive: true);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// A published assessment (5 submissions per question) given to the student's class, closing 2 hours from the host's
    /// now, so the attempt has a deadline; the student's user name.
    /// </summary>
    private async Task<(long Assessment, string UserName)> AssessmentAsync()
    {
        var guard = new Guard(_bed.Factory, _bed.Clock);
        var questions = new QuestionService(_bed.Factory, guard, _bed.Clock);
        var tests = new TestCaseService(_bed.Factory, guard, _bed.Clock);
        var assessments = new AssessmentService(_bed.Factory, guard, _bed.Clock);
        var admin = _bed.Admin();
        var teacher = _bed.Teacher();
        var student = _bed.Student();
        var ids = await _bed.BuildBasicAsync(admin);
        Assert.True((await _bed.Service.AssignTeacherAsync(admin, ids.Section, teacher.UserId)).Succeeded);
        Assert.True((await _bed.Service.EnrolAsync(admin, ids.Section, student.UserId)).Succeeded);

        var assessment = (await assessments.CreateAsync(teacher, new("Sums", "Add two numbers.", AssessmentMode.Assignment, 5, 0m, FeedbackRelease.Immediately))).Id!.Value;
        var question = (await questions.CreateAsync(teacher, new("Sum", "Read a and b, print a + b.", "# your code", "python", QuestionDifficulty.Easy, "", false,
            ScoringMode.PartialCredit, "a, b = map(int, input().split())\nprint(a + b)\n"))).Id!.Value;
        Assert.True((await tests.AddAsync(teacher, question, new("1 2", "3\n", false, ComparisonKind.Exact, 0, 0, 1m))).Succeeded);
        using (var db = _bed.Factory.Create()) { db.Questions.Single(q => q.Id == question).IsReady = true; db.SaveChanges(); }
        Assert.True((await assessments.AddQuestionAsync(teacher, assessment, question, 10m)).Succeeded);
        Assert.True((await assessments.PublishAsync(teacher, assessment)).Succeeded);
        using (var db = _bed.Factory.Create())
        {
            db.AssessmentSections.Add(new AssessmentSection
            {
                AssessmentId = assessment,
                SectionId = ids.Section,
                ClosesUtc = _bed.Clock.GetUtcNow().UtcDateTime.AddHours(2),
            });
            db.SaveChanges();
        }
        HostTestServer.SetPassword(_bed.Factory, student.UserId, Password);
        using var read = _bed.Factory.Create();
        return (assessment, read.Users.Single(u => u.Id == student.UserId).Username);
    }

    private sealed record Lab(HttpHostClient Client, string Token, AttemptResponse Attempt, AttemptDrafts Drafts, SubmissionOutbox Outbox) : IDisposable
    {
        public void Dispose()
        {
            Drafts.Dispose();
            Client.Dispose();
        }
    }

    /// <summary>The lab PC signs in, starts (or resumes) the attempt and opens its encrypted store with the attempt's key.</summary>
    private async Task<Lab> LabPcAsync(HostTestServer host, long assessment, string userName, TimeProvider labClock)
    {
        var client = new HttpHostClient(host.Address, host.Code, HostTestServer.LabPc, TimeSpan.FromSeconds(5));
        var signIn = await client.SignInAsync(new SignInRequest(userName, Password, HostTestServer.LabPc), Ct);
        Assert.True(signIn.IsOk, $"sign-in: {signIn.Error} {signIn.Message}");
        var token = signIn.Value!.Token;
        var attempt = (await client.StartAttemptAsync(token, new StartAttemptRequest(assessment), Ct)).Value!;
        var drafts = new LabDraftStore(_drafts, labClock).Open(host.Code, attempt.AttemptId, attempt.DraftKey, attempt.DeadlineUtc);
        return new Lab(client, token, attempt, drafts, new SubmissionOutbox(client, attempt.AttemptId, drafts, labClock));
    }

    private List<(int Number, string Code)> HostRows(long attemptId)
    {
        using var db = _bed.Factory.Create();
        return [.. db.Submissions.Where(s => s.AttemptId == attemptId).OrderBy(s => s.Id).AsEnumerable().Select(s => (s.Number, s.Code))];
    }

    // ---- host restarted mid-exam ------------------------------------------------------------------------------------

    [Fact]
    public async Task The_teachers_app_restarted_mid_exam_keeps_the_session_and_the_attempt_and_takes_the_queue_once()
    {
        var (assessment, userName) = await AssessmentAsync();
        await using var host = await HostTestServer.StartAsync(_bed.Factory, _bed.Clock);
        using var lab = await LabPcAsync(host, assessment, userName, TimeProvider.System);
        var before = lab.Attempt;

        // The teacher's app closes; the student goes on and presses Submit; ten minutes later the app is open again.
        await host.StopAsync();
        lab.Outbox.Enqueue(1, "print(3)");
        Assert.Equal(HostCallError.Unreachable, (await lab.Outbox.SendPendingAsync(lab.Token, Ct)).StoppedBy);
        _bed.Clock.Advance(TimeSpan.FromMinutes(10));
        await host.RestartAsNewProcessAsync();

        // The session from before the restart still counts (sessions live in the database, D-047) ...
        var resumed = await lab.Client.StartAttemptAsync(lab.Token, new StartAttemptRequest(assessment), Ct);
        Assert.True(resumed.IsOk, $"resume with the old session: {resumed.Error} {resumed.Message}");
        // ... and the attempt is the same one: same start, same deadline (the restart gives no extra time), same draft key.
        Assert.Equal((before.AttemptId, before.StartedUtc, before.DeadlineUtc, before.DraftKey),
            (resumed.Value!.AttemptId, resumed.Value.StartedUtc, resumed.Value.DeadlineUtc, resumed.Value.DraftKey));

        var report = await lab.Outbox.SendPendingAsync(lab.Token, Ct);
        Assert.Null(report.StoppedBy);
        Assert.Equal([(1, "print(3)")], HostRows(before.AttemptId));

        // Sent again by mistake (an answer lost on the way back): still one row.
        await lab.Client.SubmitAsync(lab.Token, new SubmitRequest(before.AttemptId, 1, "print(3)", Assert.Single(report.Sent).Item.IdempotencyKey), Ct);
        Assert.Equal([(1, "print(3)")], HostRows(before.AttemptId));
    }

    // ---- lab app restarted while the cable is out, clock ahead ---------------------------------------------------------

    [Fact]
    public async Task The_lab_app_restarted_while_the_cable_is_out_on_a_pc_whose_clock_runs_ahead_loses_nothing()
    {
        var (assessment, userName) = await AssessmentAsync();
        // The lab PC's clock is 5 hours ahead of the teacher's PC: past the deadline by its own reckoning, not by the host's.
        var labClock = new FakeTimeProvider(_bed.Clock.GetUtcNow().AddHours(5));
        await using var host = await HostTestServer.StartAsync(_bed.Factory, _bed.Clock);
        long attemptId;
        string draftKey;
        using (var lab = await LabPcAsync(host, assessment, userName, labClock))
        {
            attemptId = lab.Attempt.AttemptId;
            draftKey = lab.Attempt.DraftKey;

            // Cable out: the student keeps typing and presses Submit twice; then the lab app crashes.
            await host.StopAsync();
            lab.Drafts.Save(1, "print(1 + 2)  # still typing");
            lab.Outbox.Enqueue(1, "print(3)");
            lab.Outbox.Enqueue(1, "print(1 + 2)");
            Assert.Equal(2, (await lab.Outbox.SendPendingAsync(lab.Token, Ct)).StillQueued);
        }

        // The lab app opens again: its start-up sweep must keep the running attempt's work.
        Assert.Equal(0, new LabDraftStore(_drafts, labClock).Sweep());

        // The host is back; the student signs in again (no password is kept on the lab PC) and resumes.
        await host.StartAgainAsync();
        using var again = await LabPcAsync(host, assessment, userName, labClock);
        Assert.Equal((attemptId, draftKey), (again.Attempt.AttemptId, again.Attempt.DraftKey));
        Assert.Equal("print(1 + 2)  # still typing", again.Drafts.Read(1));

        var report = await again.Outbox.SendPendingAsync(again.Token, Ct);
        Assert.Null(report.StoppedBy);
        Assert.Equal([(1, "print(3)"), (2, "print(1 + 2)")], HostRows(attemptId));
        Assert.Empty(again.Drafts.Pending());
    }

    // ---- the wrong host at the host's address --------------------------------------------------------------------------

    [Fact]
    public async Task Another_host_at_the_hosts_address_mid_exam_gets_nothing_and_the_queue_waits_for_the_real_one()
    {
        var (assessment, userName) = await AssessmentAsync();
        await using var host = await HostTestServer.StartAsync(_bed.Factory, _bed.Clock);
        using var lab = await LabPcAsync(host, assessment, userName, TimeProvider.System);
        using var link = new HostLink(lab.Client, new FakeTimeProvider(DateTimeOffset.UtcNow));

        // The teacher's app closes and ANOTHER Ad Astra host (its own certificate) takes the same address and port. It even
        // shares the database, so a submission it accepted would show in the host's table.
        await host.StopAsync();
        await using (var impostor = await HostTestServer.StartAsync(_bed.Factory, _bed.Clock, port: host.Port))
        {
            Assert.NotEqual(host.Code, impostor.Code);
            lab.Outbox.Enqueue(1, "print(3)");

            var report = await lab.Outbox.SendPendingAsync(lab.Token, Ct);
            Assert.Equal((HostCallError.WrongHost, 1), (report.StoppedBy, report.StillQueued));
            link.Observe(report.StoppedBy);
            Assert.Equal(HostLinkStatus.WrongHost, link.Status);
            Assert.Equal(HostCallError.WrongHost, (await lab.Client.PingAsync(Ct)).Error);
            Assert.Empty(HostRows(lab.Attempt.AttemptId));
            Assert.Single(lab.Drafts.Pending());   // kept on the lab PC, encrypted
        }

        // The real host is back on its address: the same queued submission goes, once.
        await host.StartAgainAsync();
        var back = await lab.Outbox.SendPendingAsync(lab.Token, Ct);
        Assert.Null(back.StoppedBy);
        Assert.Equal([(1, "print(3)")], HostRows(lab.Attempt.AttemptId));
        Assert.Empty(lab.Drafts.Pending());
    }

    // ---- clock differences and the certificate ------------------------------------------------------------------------

    /// <summary>
    /// The certificate is pinned, not date-checked (D-046): a lab PC whose clock is before the certificate's start (a dead
    /// clock battery, a PC set years back) or after its end still reaches its host, and only its host.
    /// </summary>
    [Theory]
    [InlineData(30)]       // certificate made 30 days in the lab PC's future: "not valid yet" by the lab PC's clock
    [InlineData(-4000)]    // made 11 years before the lab PC's now: "expired" by the lab PC's clock
    public async Task A_lab_pc_clock_outside_the_certificates_dates_still_reaches_its_host(int certificateMadeDaysFromNow)
    {
        var (assessment, userName) = await AssessmentAsync();
        await using var host = await HostTestServer.StartAsync(_bed.Factory, _bed.Clock, DateTimeOffset.UtcNow.AddDays(certificateMadeDaysFromNow));
        using var client = new HttpHostClient(host.Address, host.Code, HostTestServer.LabPc, TimeSpan.FromSeconds(5));

        var ping = await client.PingAsync(Ct);
        Assert.True(ping.IsOk, $"ping: {ping.Error}");
        var signIn = await client.SignInAsync(new SignInRequest(userName, Password, HostTestServer.LabPc), Ct);
        Assert.True(signIn.IsOk, $"sign-in: {signIn.Error}");
        Assert.True((await client.StartAttemptAsync(signIn.Value!.Token, new StartAttemptRequest(assessment), Ct)).IsOk);
    }
}
