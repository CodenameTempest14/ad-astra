using System.Net.Http.Json;
using System.Text.Json;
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
using AdAstra.LabClient;
using AdAstra.IntegrationTests.Academic;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AdAstra.IntegrationTests.Network;

/// <summary>
/// P06-07, the first time the whole chain runs for real (s101): a student's code goes over pinned HTTPS to a host made the way the
/// app makes it (certificate from <see cref="HostCertificateStore"/>, <see cref="HostRuntime"/>, the grading worker) and is
/// graded by the REAL engine (real Python on this PC, Job Object runner, the shared <see cref="ConcurrencyLimitedExecutor"/>),
/// not a fake runner. A wrong answer gets a partial mark, a right one the full mark, and the student sees both only through the
/// host's results, with hidden tests counted and never shown. Needs Python on the PATH, like the other real-engine tests.
/// </summary>
[Trait("Category", "Integration")]
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public sealed class HostEndToEndTests : IDisposable
{
    private const string Password = "Student-2026a";

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "adastra-it-e2e-" + Guid.NewGuid().ToString("N"));
    private readonly AcademicTestBed _bed = new();
    private readonly ConcurrencyLimitedExecutor _engine;

    public HostEndToEndTests()
    {
        var toolchains = new ToolchainService(new PathExecutableLocator(), new SystemProcessRunner(), new AppSettings());
        _engine = new ConcurrencyLimitedExecutor(new LanguageExecutor(toolchains, new UntrustedProcessRunner(), [new PythonAdapter()], Path.Combine(_folder, "runs")), 4);
    }

    public void Dispose()
    {
        _engine.Dispose();
        _bed.Dispose();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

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

        var assessment = (await assessments.CreateAsync(teacher, new("Sums", "Add two numbers.", AssessmentMode.Assignment, null, 0m, FeedbackRelease.Immediately))).Id!.Value;
        var question = (await questions.CreateAsync(teacher, new("Sum", "Read a and b, print a + b.", "# your code", "python", QuestionDifficulty.Easy, "", false,
            ScoringMode.PartialCredit, "a, b = map(int, input().split())\nprint(a + b)\n"))).Id!.Value;
        Assert.True((await tests.AddAsync(teacher, question, new("1 2", "3\n", false, ComparisonKind.Exact, 0, 0, 1m))).Succeeded);
        Assert.True((await tests.AddAsync(teacher, question, new("40 2", "42\n", true, ComparisonKind.Exact, 0, 0, 1m))).Succeeded);
        Assert.True((await tests.AddAsync(teacher, question, new("-5 5", "0\n", true, ComparisonKind.Exact, 0, 0, 1m))).Succeeded);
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

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode}: {await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)}");
        return (await response.Content.ReadFromJsonAsync<T>(JsonSerializerOptions.Web, TestContext.Current.CancellationToken))!;
    }

    /// <summary>Waits for the worker; the fake clock (which the worker's idle delay reads) is moved on while waiting.</summary>
    private async Task<ResultsResponse> ResultsWhenGradedAsync(HttpClient client, string token, long attempt, int submissionNumber)
    {
        for (var i = 0; i < 600; i++)
        {
            var results = await ReadAsync<ResultsResponse>(await client.SendAsync(
                HostTestServer.WithSession(HttpMethod.Get, HostApi.Results(attempt), token), TestContext.Current.CancellationToken));
            if (results.Questions[0].SubmissionNumber == submissionNumber) return results;
            _bed.Clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
        throw new Xunit.Sdk.XunitException($"Submission {submissionNumber} was not graded in time.");
    }

    [Fact]
    public async Task A_students_code_goes_over_https_is_graded_by_the_real_engine_and_the_marks_come_back_with_hidden_tests_only_counted()
    {
        var (assessment, userName) = await PublishedAssessmentForTheStudentAsync();

        // The host, made the way the app makes it.
        var found = new HostCertificateStore(Path.Combine(_folder, "host-certificate.dat"), "teacher-pc", TimeProvider.System).LoadOrCreate();
        using var certificate = found.Certificate!;
        var guard = new Guard(_bed.Factory, _bed.Clock);
        var auth = new AuthenticationService(_bed.Factory, HostTestServer.Hasher, _bed.Clock, guard);
        var services = new HostServices(new NetworkSessionService(_bed.Factory, auth, _bed.Clock), new MyAssessmentsService(_bed.Factory, guard, _bed.Clock),
            new AttemptService(_bed.Factory, guard, _bed.Clock));
        var worker = new GradingWorker(new GradingService(_bed.Factory, new ExecutorHiddenTestRunner(_engine), _bed.Clock, NullLogger<GradingService>.Instance),
            new GradingWorkerOptions(2, TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(5)), _bed.Clock, NullLogger<GradingWorker>.Instance);
        var started = await HostRuntime.StartAsync(certificate, System.Net.IPAddress.Loopback, 0, services, worker.RunAsync, NullLogger.Instance,
            TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Null(started.Problem);
        await using var host = started.Runtime!;

        // The lab PC: the connection code is all it knows about the host.
        using var client = new HttpClient(PinnedHostHandler.Create(ConnectionCode.For(certificate.RawData)))
        { BaseAddress = new Uri($"https://127.0.0.1:{host.Port}"), Timeout = TimeSpan.FromSeconds(30) };
        var signIn = await ReadAsync<SignInResponse>(await client.PostAsJsonAsync(HostApi.SignIn, new SignInRequest(userName, Password, HostTestServer.LabPc), TestContext.Current.CancellationToken));
        using var start = HostTestServer.WithSession(HttpMethod.Post, HostApi.Attempts, signIn.Token);
        start.Content = JsonContent.Create(new StartAttemptRequest(assessment), options: JsonSerializerOptions.Web);
        var attempt = await ReadAsync<AttemptResponse>(await client.SendAsync(start, TestContext.Current.CancellationToken));

        async Task<SubmissionReceipt> SubmitAsync(string code)
        {
            using var request = HostTestServer.WithSession(HttpMethod.Post, HostApi.Submissions, signIn.Token);
            request.Content = JsonContent.Create(new SubmitRequest(attempt.AttemptId, 1, code, Guid.NewGuid()), options: JsonSerializerOptions.Web);
            return await ReadAsync<SubmissionReceipt>(await client.SendAsync(request, TestContext.Current.CancellationToken));
        }

        // Submission 1: right for a > 0, wrong (99) for a <= 0: passes the visible test and one hidden test of three.
        var first = await SubmitAsync("a, b = map(int, input().split())\nprint(a + b if a > 0 else 99)\n");
        Assert.Equal(1, first.SubmissionNumber);
        var afterFirst = await ResultsWhenGradedAsync(client, signIn.Token, attempt.AttemptId, 1);
        Assert.True(afterFirst.FeedbackReleased);
        Assert.Equal(new AdAstra.Application.Network.QuestionResult(1, 10m, 1, 6.67m, 1, 1, 1, 2), afterFirst.Questions[0]);

        // Submission 2: right. The latest graded submission counts.
        await SubmitAsync("a, b = map(int, input().split())\nprint(a + b)\n");
        var afterSecond = await ResultsWhenGradedAsync(client, signIn.Token, attempt.AttemptId, 2);
        Assert.Equal(new AdAstra.Application.Network.QuestionResult(1, 10m, 2, 10m, 1, 1, 2, 2), afterSecond.Questions[0]);

        // The marks are in the database too, with the host's own audit row; nothing was left in Grading.
        using var db = _bed.Factory.Create();
        Assert.All(db.Submissions.ToList(), s => Assert.Equal(SubmissionStatus.Graded, s.Status));
        Assert.Equal(2, db.AuditEvents.Count(a => a.Action == GradingService.GradedAction));
        Assert.Empty(Directory.Exists(Path.Combine(_folder, "runs")) ? Directory.EnumerateDirectories(Path.Combine(_folder, "runs")) : []);   // every run folder cleaned up
    }
}
