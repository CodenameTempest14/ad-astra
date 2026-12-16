using System.Net;
using System.Net.Sockets;
using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Application.Execution;
using AdAstra.Application.Network;
using AdAstra.Domain;
using AdAstra.Infrastructure.Network;
using AdAstra.IntegrationTests.Academic;
using AdAstra.LabClient;
using Xunit;

namespace AdAstra.IntegrationTests.Network;

/// <summary>
/// P06-13 (s102): the lab PC's client (<see cref="HttpHostClient"/>) against a REAL host over the pinned HTTPS link: a student's
/// whole way through the API, the host's refusals as the lab PC receives them, and the three kinds of network trouble (another
/// certificate, nothing listening, a server that never answers). The answer mapping for what the real host never sends (500,
/// broken bodies) is in the unit tests (<c>HttpHostClientAnswerTests</c>).
/// </summary>
[Trait("Category", "Integration")]
public sealed class HttpHostClientTests : IDisposable
{
    private const string Password = "Student-2026a";
    private readonly AcademicTestBed _bed = new();

    public void Dispose() => _bed.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<(long Assessment, string UserName)> PublishedAssessmentForTheStudentAsync()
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

        var assessment = (await assessments.CreateAsync(teacher, new("Sums", "Add two numbers.", AssessmentMode.Assignment, 1, 0m, FeedbackRelease.Immediately))).Id!.Value;
        var question = (await questions.CreateAsync(teacher, new("Sum", "Read a and b, print a + b.", "# your code", "python", QuestionDifficulty.Easy, "", false,
            ScoringMode.PartialCredit, "a, b = map(int, input().split())\nprint(a + b)\n"))).Id!.Value;
        Assert.True((await tests.AddAsync(teacher, question, new("1 2", "3\n", false, ComparisonKind.Exact, 0, 0, 1m))).Succeeded);
        Assert.True((await tests.AddAsync(teacher, question, new("40 2", "42\n", true, ComparisonKind.Exact, 0, 0, 1m))).Succeeded);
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

    [Fact]
    public async Task A_student_goes_the_whole_way_through_the_api_with_the_lab_client()
    {
        var (assessment, userName) = await PublishedAssessmentForTheStudentAsync();
        await using var host = await HostTestServer.StartAsync(_bed.Factory, _bed.Clock);
        using var client = new HttpHostClient(host.Address, host.Code, HostTestServer.LabPc);

        Assert.True((await client.PingAsync(Ct)).IsOk);
        var signIn = (await client.SignInAsync(new SignInRequest(userName, Password, HostTestServer.LabPc), Ct)).Value!;
        var mine = (await client.MyAssessmentsAsync(signIn.Token, Ct)).Value!;
        Assert.Equal(assessment, Assert.Single(mine.Assessments).AssessmentId);
        var attempt = (await client.StartAttemptAsync(signIn.Token, new StartAttemptRequest(assessment), Ct)).Value!;
        Assert.Equal("Sum", Assert.Single(attempt.Questions).Title);
        Assert.True((await client.SaveDraftAsync(signIn.Token, new SaveDraftRequest(attempt.AttemptId, 1, "print(3)"), Ct)).IsOk);

        var key = Guid.NewGuid();
        var receipt = (await client.SubmitAsync(signIn.Token, new SubmitRequest(attempt.AttemptId, 1, "print(3)", key), Ct)).Value!;
        Assert.Equal(1, receipt.SubmissionNumber);
        // The same key again (a lab PC retrying after a lost answer) gets the first receipt back (D-048).
        Assert.Equal(receipt, (await client.SubmitAsync(signIn.Token, new SubmitRequest(attempt.AttemptId, 1, "print(3)", key), Ct)).Value);
        var results = (await client.ResultsAsync(signIn.Token, attempt.AttemptId, Ct)).Value!;
        Assert.Null(Assert.Single(results.Questions).SubmissionNumber);   // nothing graded: this host has no worker

        using var db = _bed.Factory.Create();
        Assert.Single(db.Submissions.ToList());
        Assert.Equal("print(3)", db.Drafts.Single().Code);
    }

    [Fact]
    public async Task The_hosts_refusals_reach_the_lab_pc_with_their_code_and_sentence()
    {
        var (assessment, userName) = await PublishedAssessmentForTheStudentAsync();
        await using var host = await HostTestServer.StartAsync(_bed.Factory, _bed.Clock);
        using var client = new HttpHostClient(host.Address, host.Code, HostTestServer.LabPc);

        var wrong = await client.SignInAsync(new SignInRequest(userName, "not-the-password", HostTestServer.LabPc), Ct);
        Assert.Equal((HostCallError.Refused, HostRefusalCodes.SignInFailed, "Sign-in failed. Check your username and password."),
            (wrong.Error!.Value, wrong.RefusalCode, wrong.Message));

        var token = (await client.SignInAsync(new SignInRequest(userName, Password, HostTestServer.LabPc), Ct)).Value!.Token;
        var notGiven = await client.StartAttemptAsync(token, new StartAttemptRequest(assessment + 1000), Ct);
        Assert.Equal((HostCallError.Refused, HostRefusalCodes.AssessmentNotFound), (notGiven.Error!.Value, notGiven.RefusalCode));

        var attempt = (await client.StartAttemptAsync(token, new StartAttemptRequest(assessment), Ct)).Value!;
        Assert.True((await client.SubmitAsync(token, new SubmitRequest(attempt.AttemptId, 1, "print(3)", Guid.NewGuid()), Ct)).IsOk);
        var overLimit = await client.SubmitAsync(token, new SubmitRequest(attempt.AttemptId, 1, "print(3)", Guid.NewGuid()), Ct);   // the assessment allows 1
        Assert.Equal((HostCallError.Refused, HostRefusalCodes.SubmissionLimitReached), (overLimit.Error!.Value, overLimit.RefusalCode));

        Assert.Equal(HostCallError.SignedOut, (await client.MyAssessmentsAsync("not-a-session", Ct)).Error);
        // The session is bound to the lab PC: the same token from a client with another lab PC name is signed out.
        using var otherPc = new HttpHostClient(host.Address, host.Code, "LAB-99");
        Assert.Equal(HostCallError.SignedOut, (await otherPc.MyAssessmentsAsync(token, Ct)).Error);
    }

    [Fact]
    public async Task A_host_with_another_certificate_is_the_wrong_host_and_is_never_sent_the_password()
    {
        var (_, userName) = await PublishedAssessmentForTheStudentAsync();
        await using var host = await HostTestServer.StartAsync(_bed.Factory, _bed.Clock);
        using var other = HostCertificate.Create("someone-else", DateTimeOffset.UtcNow);
        using var client = new HttpHostClient(host.Address, ConnectionCode.For(other.RawData), HostTestServer.LabPc);
        var auditRowsBefore = _bed.Count(db => db.AuditEvents);

        Assert.Equal(HostCallError.WrongHost, (await client.PingAsync(Ct)).Error);
        Assert.Equal(HostCallError.WrongHost, (await client.SignInAsync(new SignInRequest(userName, Password, HostTestServer.LabPc), Ct)).Error);
        Assert.Equal(auditRowsBefore, _bed.Count(db => db.AuditEvents));   // the TLS handshake failed: the host never saw a sign-in, right or wrong
    }

    [Fact]
    public async Task Nothing_listening_is_unreachable()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();   // the port was free a moment ago and nothing listens on it now

        using var client = new HttpHostClient(new Uri($"https://127.0.0.1:{port}"), ConnectionCode.For(new byte[] { 1, 2, 3 }), HostTestServer.LabPc);
        Assert.Equal(HostCallError.Unreachable, (await client.PingAsync(Ct)).Error);
    }

    [Fact]
    public async Task A_server_that_accepts_and_never_answers_is_unreachable_after_the_timeout()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            using var accepted = new CancellationTokenSource();
            var silent = listener.AcceptTcpClientAsync(accepted.Token).AsTask();   // accepts, then says nothing (no TLS handshake)
            using var client = new HttpHostClient(new Uri($"https://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}"),
                ConnectionCode.For(new byte[] { 1, 2, 3 }), HostTestServer.LabPc, TimeSpan.FromSeconds(1));
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Assert.Equal(HostCallError.Unreachable, (await client.PingAsync(Ct)).Error);
            Assert.InRange(watch.Elapsed, TimeSpan.FromMilliseconds(900), TimeSpan.FromSeconds(10));
            await accepted.CancelAsync();
            try { (await silent).Dispose(); } catch (OperationCanceledException) { }
        }
        finally
        {
            listener.Stop();
        }
    }
}
