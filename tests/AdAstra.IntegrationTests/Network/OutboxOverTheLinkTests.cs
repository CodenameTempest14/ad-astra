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
/// P06-14 (s105): reconnect, retry, and queued submissions sent when the link returns, against a REAL host over the pinned
/// HTTPS link, with the lab PC's real client (<see cref="HttpHostClient"/>), its real encrypted store (<see cref="AttemptDrafts"/>),
/// <see cref="SubmissionOutbox"/> and <see cref="HostLink"/>. What the host's table must show afterwards is the point:
/// every queued submission exactly once, in the order the student pressed Submit.
/// </summary>
[Trait("Category", "Integration")]
public sealed class OutboxOverTheLinkTests : IDisposable
{
    private const string Password = "Student-2026a";
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);

    private readonly AcademicTestBed _bed = new();
    private readonly string _drafts = Path.Combine(Path.GetTempPath(), "adastra-outbox-link-" + Guid.NewGuid().ToString("N"));
    private readonly FakeTimeProvider _linkClock = new(DateTimeOffset.UtcNow);

    public void Dispose()
    {
        _bed.Dispose();
        if (Directory.Exists(_drafts)) Directory.Delete(_drafts, recursive: true);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task Eventually(Func<bool> condition, string what)
    {
        var until = DateTime.UtcNow + Limit;
        while (!condition())
        {
            if (DateTime.UtcNow > until) Assert.Fail(what + " did not happen within " + Limit);
            await Task.Delay(20, Ct);
        }
    }

    /// <summary>A published assessment with 5 submissions per question given to the student's class; the student's user name.</summary>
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
            db.AssessmentSections.Add(new AssessmentSection { AssessmentId = assessment, SectionId = ids.Section });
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

    /// <summary>The lab PC signs in, starts the attempt and opens its encrypted store with the attempt's key.</summary>
    private async Task<Lab> LabPcAsync(HostTestServer host, long assessment, string userName)
    {
        var client = new HttpHostClient(host.Address, host.Code, HostTestServer.LabPc, TimeSpan.FromSeconds(5));
        var token = (await client.SignInAsync(new SignInRequest(userName, Password, HostTestServer.LabPc), Ct)).Value!.Token;
        var attempt = (await client.StartAttemptAsync(token, new StartAttemptRequest(assessment), Ct)).Value!;
        var drafts = new LabDraftStore(_drafts, TimeProvider.System).Open(host.Code, attempt.AttemptId, attempt.DraftKey, attempt.DeadlineUtc);
        return new Lab(client, token, attempt, drafts, new SubmissionOutbox(client, attempt.AttemptId, drafts, TimeProvider.System));
    }

    private List<(int Number, string Code)> HostRows(long attemptId)
    {
        using var db = _bed.Factory.Create();
        return [.. db.Submissions.Where(s => s.AttemptId == attemptId).OrderBy(s => s.Id).AsEnumerable().Select(s => (s.Number, s.Code))];
    }

    [Fact]
    public async Task Cable_pulled_submissions_wait_on_the_lab_pc_and_reach_the_host_once_each_in_order_when_it_returns()
    {
        var (assessment, userName) = await AssessmentAsync();
        await using var host = await HostTestServer.StartAsync(_bed.Factory, _bed.Clock);
        using var lab = await LabPcAsync(host, assessment, userName);
        var reports = new List<OutboxReport>();
        HostLink? link = null;
        using var watch = new HostLink(lab.Client, _linkClock, async ct =>
        {
            var report = await lab.Outbox.SendPendingAsync(lab.Token, ct);
            lock (reports) reports.Add(report);
            link!.Observe(report.StoppedBy);
        });
        link = watch;

        // The teacher's PC goes away; the student presses Submit twice.
        await host.StopAsync();
        lab.Outbox.Enqueue(1, "print(3)");
        lab.Outbox.Enqueue(1, "print(1 + 2)");
        var offline = await lab.Outbox.SendPendingAsync(lab.Token, Ct);
        Assert.Equal((HostCallError.Unreachable, 2), (offline.StoppedBy, offline.StillQueued));
        link.Observe(offline.StoppedBy);
        Assert.Equal(HostLinkStatus.Reconnecting, link.Status);

        // A ping while the host is still away: no answer, still reconnecting, nothing reached the host.
        _linkClock.Advance(HostLink.RetryDelay(1));
        await Task.Delay(TimeSpan.FromSeconds(1), Ct);
        Assert.Equal(HostLinkStatus.Reconnecting, link.Status);
        Assert.Empty(HostRows(lab.Attempt.AttemptId));
        Assert.Equal(2, lab.Drafts.Pending().Count);   // kept, encrypted, on the lab PC

        // The host is back; the next ping finds it and the queue goes out.
        await host.StartAgainAsync();
        _linkClock.Advance(HostLink.RetryDelay(2));
        await Eventually(() => link.Status == HostLinkStatus.Online, "Back online");
        await link.Background.WaitAsync(Limit, Ct);

        Assert.Equal([(1, "print(3)"), (2, "print(1 + 2)")], HostRows(lab.Attempt.AttemptId));
        var back = Assert.Single(reports);
        Assert.Equal([1, 2], back.Sent.Select(s => s.Receipt.SubmissionNumber));
        Assert.Null(back.StoppedBy);
        Assert.Empty(lab.Drafts.Pending());
        Assert.Equal(HostLinkStatus.Online, link.Status);
    }

    [Fact]
    public async Task A_submission_whose_answer_was_lost_is_sent_again_and_the_host_keeps_one()
    {
        var (assessment, userName) = await AssessmentAsync();
        await using var host = await HostTestServer.StartAsync(_bed.Factory, _bed.Clock);
        using var lab = await LabPcAsync(host, assessment, userName);

        // It reached the host, but the lab PC never read the answer: still in its queue with the same key.
        var item = lab.Outbox.Enqueue(1, "print(3)");
        var first = (await lab.Client.SubmitAsync(lab.Token, new SubmitRequest(lab.Attempt.AttemptId, 1, "print(3)", item.IdempotencyKey), Ct)).Value!;

        var report = await lab.Outbox.SendPendingAsync(lab.Token, Ct);

        Assert.Equal(first, Assert.Single(report.Sent).Receipt);
        Assert.Equal([(1, "print(3)")], HostRows(lab.Attempt.AttemptId));
        Assert.Empty(lab.Drafts.Pending());
    }

    [Fact]
    public async Task A_lost_session_keeps_the_queue_and_after_signing_in_again_it_is_sent_with_the_same_key()
    {
        var (assessment, userName) = await AssessmentAsync();
        await using var host = await HostTestServer.StartAsync(_bed.Factory, _bed.Clock);
        using var lab = await LabPcAsync(host, assessment, userName);
        var item = lab.Outbox.Enqueue(1, "print(3)");

        var signedOut = await lab.Outbox.SendPendingAsync("not-a-session", Ct);
        Assert.Equal((HostCallError.SignedOut, 1), (signedOut.StoppedBy, signedOut.StillQueued));
        Assert.Empty(HostRows(lab.Attempt.AttemptId));

        var again = (await lab.Client.SignInAsync(new SignInRequest(userName, Password, HostTestServer.LabPc), Ct)).Value!.Token;
        var report = await lab.Outbox.SendPendingAsync(again, Ct);

        Assert.Equal(item, Assert.Single(report.Sent).Item);
        Assert.Equal([(1, "print(3)")], HostRows(lab.Attempt.AttemptId));
        using var db = _bed.Factory.Create();
        Assert.Equal(item.IdempotencyKey, db.Submissions.Single().IdempotencyKey);
    }

    [Fact]
    public async Task A_queued_submission_that_reaches_the_host_after_the_deadline_is_refused_there_and_reported()
    {
        var (assessment, userName) = await AssessmentAsync();
        using (var db = _bed.Factory.Create())
        {
            db.AssessmentSections.Single(s => s.AssessmentId == assessment).ClosesUtc = _bed.Clock.GetUtcNow().UtcDateTime.AddMinutes(30);
            db.SaveChanges();
        }
        await using var host = await HostTestServer.StartAsync(_bed.Factory, _bed.Clock);
        using var lab = await LabPcAsync(host, assessment, userName);
        await host.StopAsync();
        var item = lab.Outbox.Enqueue(1, "print(3)");   // pressed in time, but the host was away

        _bed.Clock.Advance(TimeSpan.FromMinutes(31));   // the host's clock decides
        await host.StartAgainAsync();
        var report = await lab.Outbox.SendPendingAsync(lab.Token, Ct);

        var refused = Assert.Single(report.Refused);
        Assert.Equal((item, HostRefusalCodes.AssessmentEnded), (refused.Item, refused.RefusalCode));
        Assert.Empty(HostRows(lab.Attempt.AttemptId));
        Assert.Empty(lab.Drafts.Pending());
    }
}
