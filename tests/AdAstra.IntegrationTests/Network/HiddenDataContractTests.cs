using System.Net.Http.Json;
using System.Text.Json;
using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Application.Execution;
using AdAstra.Application.Network;
using AdAstra.Domain;
using AdAstra.IntegrationTests.Academic;
using Microsoft.EntityFrameworkCore;
using Xunit;
using QuestionResult = AdAstra.Application.Network.QuestionResult;

namespace AdAstra.IntegrationTests.Network;

/// <summary>
/// D-049, the sentinel half of the hidden-data contract (P06-09 grows from here). A published assessment is stored with
/// hidden tests and a reference solution made of sentinel strings; every response type the host can send is built
/// from that database the way the host builds it, turned into JSON, and searched: no sentinel may appear.
/// <para>Builders that read stored tests: <see cref="StudentProjection"/> (the attempt) and the results of
/// <c>AttemptService.ResultsAsync</c> (s98). Every response type is now a real call over the pinned HTTPS link (s93 to
/// s98: ping, sign-in, the refusal body, my assessments, start attempt, save draft, submit, results): the raw text as sent
/// and the audit rows are searched. Results are searched in their fullest form, graded against the sentinel hidden
/// tests with the feedback released. The USB assessment package (s113) is a real export opened with its passphrase,
/// and its file bytes are searched too. A new response type gets a real call here before its endpoint ships; the
/// completeness test below fails until it has one.</para>
/// <para>The shape half is <c>HostContractShapeTests</c> (unit tests). Both list the same response types, so a new
/// one fails until it has a case here.</para>
/// </summary>
[Trait("Category", "Integration")]
public sealed class HiddenDataContractTests : IDisposable
{
    // Distinct, unlikely strings: if one shows up in a response, it can only have come from the hidden data.
    private const string HiddenInput = "SENTINEL-HIDDEN-INPUT-5f1d";
    private const string HiddenExpected = "SENTINEL-HIDDEN-EXPECTED-c83a";
    private const string Solution = "print('SENTINEL-SOLUTION-0b77')";
    private static readonly string[] Sentinels = [HiddenInput, HiddenExpected, "SENTINEL-SOLUTION-0b77"];

    private const string VisibleInput = "visible-in-1 2";
    private const string VisibleExpected = "visible-out-3";

    private readonly AcademicTestBed _bed = new();
    private readonly QuestionService _questions;
    private readonly TestCaseService _tests;
    private readonly AssessmentService _assessments;

    public HiddenDataContractTests()
    {
        var guard = new Guard(_bed.Factory, _bed.Clock);
        _questions = new QuestionService(_bed.Factory, guard, _bed.Clock);
        _tests = new TestCaseService(_bed.Factory, guard, _bed.Clock);
        _assessments = new AssessmentService(_bed.Factory, guard, _bed.Clock);
    }

    public void Dispose() => _bed.Dispose();

    private static string Json(object value) => JsonSerializer.Serialize(value, value.GetType(), JsonSerializerOptions.Web);

    private static void AssertNoSentinel(string json, string what)
    {
        foreach (var s in Sentinels)
            Assert.False(json.Contains(s, StringComparison.Ordinal), $"{what} leaks hidden data ({s}):\n{json}");
    }

    /// <summary>A published assessment with two questions, each with a visible test and two hidden ones; the bank holds the solution.</summary>
    private async Task<long> PublishedWithSentinelsAsync(AssessmentStatus status = AssessmentStatus.Published)
    {
        var owner = _bed.Teacher();
        var assessment = (await _assessments.CreateAsync(owner, new("Contract quiz", "Answer all.", AssessmentMode.Exam, 3, 0m, FeedbackRelease.AfterClose))).Id!.Value;
        for (var n = 1; n <= 2; n++)
        {
            var q = (await _questions.CreateAsync(owner, new($"Q{n}", "Add two numbers.", "# starter", "python", QuestionDifficulty.Easy, "", false, ScoringMode.PartialCredit, Solution))).Id!.Value;
            Assert.True((await _tests.AddAsync(owner, q, new(VisibleInput, VisibleExpected, false, ComparisonKind.IgnoreTrailingWhitespace, 0, 0, 1m))).Succeeded);
            Assert.True((await _tests.AddAsync(owner, q, new(HiddenInput, HiddenExpected, true, ComparisonKind.Exact, 0, 0, 2m))).Succeeded);
            Assert.True((await _tests.AddAsync(owner, q, new(HiddenInput + "-b", HiddenExpected + "-b", true, ComparisonKind.NumericTolerance, 0.01, 0, 1m))).Succeeded);
            using (var db = _bed.Factory.Create()) { db.Questions.Single(x => x.Id == q).IsReady = true; db.SaveChanges(); }
            Assert.True((await _assessments.AddQuestionAsync(owner, assessment, q, 5m)).Succeeded);
        }
        Assert.True((await _assessments.PublishAsync(owner, assessment)).Succeeded);
        if (status != AssessmentStatus.Published)
        {
            using var db = _bed.Factory.Create();
            db.Assessments.Single(a => a.Id == assessment).Status = status;
            db.SaveChanges();
        }
        return assessment;
    }

    /// <summary>Builds the attempt the way the host will: the stored rows, read fresh, through the one projection.</summary>
    private AttemptResponse AttemptFromDatabase(long assessmentId)
    {
        using var db = _bed.Factory.Create();
        var a = db.Assessments.AsNoTracking().Single(x => x.Id == assessmentId);
        var rows = db.AssessmentQuestions.AsNoTracking().Where(r => r.AssessmentId == assessmentId).OrderBy(r => r.Position).ToList();
        var rowIds = rows.Select(r => r.Id).ToList();
        var tests = db.AssessmentTestCases.AsNoTracking().Where(t => rowIds.Contains(t.AssessmentQuestionId)).ToList().ToLookup(t => t.AssessmentQuestionId);
        var started = _bed.Clock.GetUtcNow().UtcDateTime;
        return StudentProjection.Attempt(a, attemptId: 42, started, started.AddMinutes(60), new byte[32], rows, tests);
    }

    [Fact]
    public async Task The_database_really_holds_the_sentinels_so_the_search_below_means_something()
    {
        var assessment = await PublishedWithSentinelsAsync();

        using var db = _bed.Factory.Create();
        var frozen = db.AssessmentTestCases.AsNoTracking().ToList();
        Assert.Contains(frozen, t => t.IsHidden && t.Input == HiddenInput && t.ExpectedOutput == HiddenExpected);
        Assert.Contains(db.Questions.AsNoTracking().ToList(), q => q.ReferenceSolution == Solution);
        Assert.True(db.AssessmentQuestions.Any(r => r.AssessmentId == assessment));
    }

    [Fact]
    public async Task An_attempt_shows_the_visible_tests_and_only_the_number_of_hidden_ones()
    {
        var attempt = AttemptFromDatabase(await PublishedWithSentinelsAsync());

        Assert.Equal(("Contract quiz", "Answer all.", AssessmentMode.Exam), (attempt.Title, attempt.Instructions, attempt.Mode));
        Assert.Equal([1, 2], attempt.Questions.Select(q => q.Position));
        foreach (var q in attempt.Questions)
        {
            Assert.Equal(("python", "# starter", 5m), (q.Language, q.StarterCode, q.Points));
            Assert.Contains("Add two numbers.", q.StatementHtml);
            var visible = Assert.Single(q.Tests.Visible);
            Assert.Equal((VisibleInput, VisibleExpected), (visible.Input, visible.ExpectedOutput));
            Assert.Equal(2, q.Tests.HiddenCount);
        }
        AssertNoSentinel(Json(attempt), nameof(AttemptResponse));
    }

    [Fact]
    public async Task A_closed_assessment_is_projected_the_same_way()
    {
        var attempt = AttemptFromDatabase(await PublishedWithSentinelsAsync(AssessmentStatus.Closed));

        Assert.All(attempt.Questions, q => Assert.Equal(2, q.Tests.HiddenCount));
        AssertNoSentinel(Json(attempt), nameof(AttemptResponse));
    }

    [Fact]
    public async Task A_draft_is_refused_because_it_has_no_frozen_copy()
    {
        var owner = _bed.Teacher();
        var draft = (await _assessments.CreateAsync(owner, new("Draft", "", AssessmentMode.Assignment, null, 0m, FeedbackRelease.Immediately))).Id!.Value;

        Assert.Throws<InvalidOperationException>(() => AttemptFromDatabase(draft));
    }

    /// <summary>
    /// One case per response type, each a real host answer (kind <c>Endpoint</c>). The completeness test below fails when
    /// a response type has no case, or when a case is anything but a real call (s98, P06-09).
    /// </summary>
    private async Task<IReadOnlyDictionary<Type, (string Kind, IHostResponse Value)>> CasesAsync()
    {
        var attempt = AttemptFromDatabase(await PublishedWithSentinelsAsync());
        var now = _bed.Clock.GetUtcNow().UtcDateTime;

        // Real endpoints (s93): called over the pinned HTTPS link from a database full of sentinels.
        var student = _bed.Student().UserId;
        HostTestServer.SetPassword(_bed.Factory, student, "Student-2026a");
        var username = UsernameOf(student);
        await using var host = await HostTestServer.StartAsync(_bed.Factory, _bed.Clock);
        var ping = await ReadAsync<PingResponse>(await host.Client.GetAsync(HostApi.Ping, TestContext.Current.CancellationToken));
        var signIn = await ReadAsync<SignInResponse>(await host.SignInAsync(username, "Student-2026a"));
        var refusal = await ReadAsync<HostRefusal>(await host.SignInAsync(username, "Wrong-2026z"));

        // s94: the student's class is given the sentinel assessment, so the list really holds it while it is searched.
        var admin = _bed.Admin();
        var ids = await _bed.BuildBasicAsync(admin);
        Assert.True((await _bed.Service.EnrolAsync(admin, ids.Section, student)).Succeeded);
        using (var db = _bed.Factory.Create())
        {
            db.AssessmentSections.Add(new AssessmentSection { AssessmentId = attempt.AssessmentId, SectionId = ids.Section, TimeLimitMinutes = 60 });
            db.SaveChanges();
        }
        var myAssessments = await ReadAsync<MyAssessmentsResponse>(await host.Client.SendAsync(
            HostTestServer.WithSession(HttpMethod.Get, HostApi.MyAssessments, signIn.Token), TestContext.Current.CancellationToken));
        Assert.Equal(attempt.AssessmentId, Assert.Single(myAssessments.Assessments).AssessmentId);

        // s113 (P06-16): the USB package, exported for real by the assessment's owner for that class, opened again with its
        // passphrase; the file's raw bytes are searched as well as the opened contents.
        long ownerId;
        using (var db = _bed.Factory.Create()) ownerId = db.Assessments.Single(a => a.Id == attempt.AssessmentId).OwnerUserId;
        var exported = await new PackageExportService(_bed.Factory, new Guard(_bed.Factory, _bed.Clock), _bed.Clock)
            .ExportAssessmentAsync(new Actor(ownerId, new HashSet<Role> { Role.Teacher }), attempt.AssessmentId, ids.Section, "contract-pass-2026");
        Assert.True(exported.Succeeded, exported.Error?.ToString());
        AssertNoSentinel(System.Text.Encoding.Latin1.GetString(exported.File!), "assessment package file");
        var package = PackageFile.OpenAssessment(exported.File!, "contract-pass-2026").Content!;
        Assert.All(package.Questions, q => Assert.Equal(2, q.Tests.HiddenCount));

        // s95: start attempt over the link, from the same sentinel database; its audit row is searched too.
        using var start = HostTestServer.WithSession(HttpMethod.Post, HostApi.Attempts, signIn.Token);
        start.Content = JsonContent.Create(new StartAttemptRequest(attempt.AssessmentId), options: JsonSerializerOptions.Web);
        var started = await ReadAsync<AttemptResponse>(await host.Client.SendAsync(start, TestContext.Current.CancellationToken));
        Assert.Equal(2, started.Questions.Count);
        Assert.All(started.Questions, q => Assert.Equal(2, q.Tests.HiddenCount));

        // s96: save draft over the link, into the sentinel attempt.
        using var save = HostTestServer.WithSession(HttpMethod.Put, HostApi.Drafts, signIn.Token);
        save.Content = JsonContent.Create(new SaveDraftRequest(started.AttemptId, started.Questions[0].Position, "print(1)"), options: JsonSerializerOptions.Web);
        var saved = await ReadAsync<DraftSavedResponse>(await host.Client.SendAsync(save, TestContext.Current.CancellationToken));
        Assert.Equal(now, saved.SavedUtc);

        // s97: submit over the link, into the sentinel attempt; its audit row is searched too.
        using var submit = HostTestServer.WithSession(HttpMethod.Post, HostApi.Submissions, signIn.Token);
        submit.Content = JsonContent.Create(new SubmitRequest(started.AttemptId, started.Questions[0].Position, "print(1)", Guid.NewGuid()), options: JsonSerializerOptions.Web);
        var receipt = await ReadAsync<SubmissionReceipt>(await host.Client.SendAsync(submit, TestContext.Current.CancellationToken));
        Assert.Equal((1, now), (receipt.SubmissionNumber, receipt.ReceivedUtc));

        // s98: results over the link, with the most a student can ever get: the submission graded against the sentinel
        // hidden tests (one passed, one failed) and the feedback released (the AfterClose assessment closed).
        using (var db = _bed.Factory.Create())
        {
            var row = db.Submissions.Single(s => s.Id == receipt.SubmissionId);
            var frozen = db.AssessmentTestCases.Where(t => t.AssessmentQuestionId == row.AssessmentQuestionId).OrderBy(t => t.Position).ToList();
            for (var i = 0; i < frozen.Count; i++)
                db.SubmissionResults.Add(new SubmissionResult
                {
                    SubmissionId = row.Id, AssessmentTestCaseId = frozen[i].Id, Outcome = "Success", Verdict = i == 2 ? "Failed" : "Passed",
                });
            row.Status = SubmissionStatus.Graded;
            row.GradedUtc = now;
            row.Score = 3m;
            db.Assessments.Single(a => a.Id == attempt.AssessmentId).Status = AssessmentStatus.Closed;
            db.SaveChanges();
        }
        var results = await ReadAsync<ResultsResponse>(await host.Client.SendAsync(
            HostTestServer.WithSession(HttpMethod.Get, HostApi.Results(started.AttemptId), signIn.Token), TestContext.Current.CancellationToken));
        Assert.True(results.FeedbackReleased);
        Assert.Equal(new QuestionResult(1, 5m, 1, 3m, 1, 1, 1, 2), results.Questions[0]);
        AssertNoSentinelInAudit();

        return new Dictionary<Type, (string, IHostResponse)>
        {
            [typeof(AttemptResponse)] = ("Endpoint", started),
            [typeof(PingResponse)] = ("Endpoint", ping),
            [typeof(SignInResponse)] = ("Endpoint", signIn),
            [typeof(HostRefusal)] = ("Endpoint", refusal),
            [typeof(MyAssessmentsResponse)] = ("Endpoint", myAssessments),
            [typeof(DraftSavedResponse)] = ("Endpoint", saved),
            [typeof(SubmissionReceipt)] = ("Endpoint", receipt),
            [typeof(ResultsResponse)] = ("Endpoint", results),
            [typeof(AssessmentPackage)] = ("Package", package),
        };
    }

    private string UsernameOf(long userId)
    {
        using var db = _bed.Factory.Create();
        return db.Users.Single(u => u.Id == userId).Username;
    }

    /// <summary>Reads a real host answer as the lab PC would; the raw text is searched before it is turned into a record.</summary>
    private static async Task<T> ReadAsync<T>(HttpResponseMessage response) where T : class, IHostResponse
    {
        using (response)
        {
            var raw = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            AssertNoSentinel(raw, $"{typeof(T).Name} ({(int)response.StatusCode}) as sent");
            return JsonSerializer.Deserialize<T>(raw, JsonSerializerOptions.Web)!;
        }
    }

    private void AssertNoSentinelInAudit()
    {
        using var db = _bed.Factory.Create();
        foreach (var row in db.AuditEvents.AsNoTracking().ToList())
            AssertNoSentinel($"{row.Action} {row.Details}", "audit row");
    }

    [Fact]
    public async Task Every_response_type_the_host_can_send_has_a_case_and_none_leaks()
    {
        var cases = await CasesAsync();
        var responseTypes = typeof(IHostResponse).Assembly.GetTypes()
            .Where(t => typeof(IHostResponse).IsAssignableFrom(t) && t is { IsInterface: false, IsAbstract: false }).ToList();

        Assert.NotEmpty(responseTypes);
        foreach (var t in responseTypes)
            Assert.True(cases.ContainsKey(t), $"{t.Name} has no case in HiddenDataContractTests (D-049): add one before its endpoint.");
        foreach (var (type, (kind, value)) in cases)
        {
            // P06-09 (s98): every case is a real call over the link; a hand-made sample proves the type, not the endpoint.
            // s113: the one exception is the USB package, which never travels over the link: its case is a real export, opened.
            Assert.True(kind == "Endpoint" || (kind == "Package" && type == typeof(AssessmentPackage)),
                $"{type.Name} is checked from a hand-made sample ({kind}), not a real host answer.");
            Assert.IsType(type, value);
            AssertNoSentinel(Json(value), type.Name);
        }
    }
}
