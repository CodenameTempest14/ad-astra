using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AdAstra.Application.Network;
using AdAstra.Domain;
using AdAstra.IntegrationTests.Academic;
using Xunit;

namespace AdAstra.IntegrationTests.Network;

/// <summary>
/// P6 plan step 5, first slice (s93): sign-in and sign-out over the real HTTPS host, called the way a lab PC calls it
/// (pinned certificate). Rules under test:
/// <list type="bullet">
/// <item>Sign-in answers 200 with a <see cref="SignInResponse"/> whose token works on the host; never cached.</item>
/// <item>Every refusal is one <see cref="HostRefusal"/> body: a code word and a sentence, nothing else. Every account
/// reason gets the SAME 401 body, byte for byte (D-042); the reset password (403) only after the right password.</item>
/// <item>A body that is not a sign-in gets 400, one over <see cref="HostApi.MaxSignInBodyBytes"/> gets 413; neither
/// reaches the account rules (no audit row).</item>
/// <item>Sign-out reads <c>Authorization: Bearer</c> and <see cref="HostApi.LabPcHeader"/>: 204 for its own session,
/// 401 <c>SignedOut</c> with <c>WWW-Authenticate: Bearer</c> for anything else, and that leaves the real session alone.</item>
/// </list>
/// Placeholder names only: no real student data.
/// </summary>
[Trait("Category", "Integration")]
public sealed class HostApiTests : IAsyncLifetime
{
    private const string Password = "Student-2026a";
    private const string Pc = HostTestServer.LabPc;

    private readonly AcademicTestBed _bed = new();
    private HostTestServer _host = null!;
    private long _student;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _host = await HostTestServer.StartAsync(_bed.Factory, _bed.Clock);
        _student = AddAccount("student1", UserStatus.Active, Role.Student);
    }

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        _bed.Dispose();
    }

    private long AddAccount(string username, UserStatus status, params Role[] roles)
    {
        var id = _bed.AddUser(username, status, roles);
        HostTestServer.SetPassword(_bed.Factory, id, Password);
        return id;
    }

    private static async Task<HostRefusal> RefusalOf(HttpResponseMessage response)
    {
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        var refusal = await response.Content.ReadFromJsonAsync<HostRefusal>(JsonSerializerOptions.Web, Ct);
        Assert.NotNull(refusal);
        return refusal;
    }

    private Task<HttpResponseMessage> PostRaw(string path, string body) =>
        _host.Client.PostAsync(path, new StringContent(body, Encoding.UTF8, "application/json"), Ct);

    private int AuditRows()
    {
        using var db = _bed.Factory.Create();
        return db.AuditEvents.Count();
    }

    private void MustChangePassword(long userId)
    {
        using var db = _bed.Factory.Create();
        db.Users.Single(u => u.Id == userId).MustChangePassword = true;
        db.SaveChanges();
    }

    private async Task<string> SignedInToken()
    {
        using var response = await _host.SignInAsync("student1", Password);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<SignInResponse>(JsonSerializerOptions.Web, Ct))!.Token;
    }

    // ---- sign-in -----------------------------------------------------------------------------------------

    [Fact]
    public async Task A_student_signs_in_over_https_and_the_token_works_on_the_host()
    {
        using var response = await _host.SignInAsync("student1", Password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString() ?? "");   // a token must not sit in a cache
        var body = await response.Content.ReadFromJsonAsync<SignInResponse>(JsonSerializerOptions.Web, Ct);
        Assert.NotNull(body);
        Assert.Equal("Sample student1", body.DisplayName);
        Assert.Equal(AcademicTestBed.T0.UtcDateTime + NetworkSessionService.IdleTimeout, body.ExpiresUtc);

        var actor = await _host.Sessions.AuthenticateAsync(body.Token, Pc);
        Assert.Equal(_student, actor?.UserId);
    }

    public static TheoryData<string> AccountFailures() => ["unknown username", "deactivated", "locked", "teacher account"];

    [Theory]
    [MemberData(nameof(AccountFailures))]
    public async Task Every_account_failure_gets_401_and_the_same_body_as_a_wrong_password(string reason)
    {
        AddAccount("gone1", UserStatus.Deactivated, Role.Student);
        AddAccount("teacher1", UserStatus.Active, Role.Teacher);
        if (reason == "locked")
        {
            using var db = _bed.Factory.Create();
            db.Users.Single(u => u.Id == _student).LockedUntilUtc = AcademicTestBed.T0.UtcDateTime.AddMinutes(10);
            db.SaveChanges();
        }
        var username = reason switch
        {
            "unknown username" => "nobody1",
            "deactivated" => "gone1",
            "teacher account" => "teacher1",
            _ => "student1",
        };

        using var wrong = await _host.SignInAsync("student1", "Wrong-2026z");
        using var other = await _host.SignInAsync(username, Password);

        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, other.StatusCode);
        var wrongBody = await wrong.Content.ReadAsStringAsync(Ct);
        Assert.Equal(wrongBody, await other.Content.ReadAsStringAsync(Ct));   // byte for byte: nothing tells them apart
        var refusal = JsonSerializer.Deserialize<HostRefusal>(wrongBody, JsonSerializerOptions.Web)!;
        Assert.Equal(HostRefusalCodes.SignInFailed, refusal.Code);
        Assert.Equal("Sign-in failed. Check your username and password.", refusal.Message);   // the desktop's words (D-042)
        Assert.Equal(["code", "message"], JsonDocument.Parse(wrongBody).RootElement.EnumerateObject().Select(p => p.Name));
    }

    [Fact]
    public async Task A_blocked_lab_pc_gets_403_LabPcBlocked()
    {
        using (var db = _bed.Factory.Create())
        {
            db.LabPcs.Add(new LabPc { Name = Pc, RegisteredUtc = AcademicTestBed.T0.UtcDateTime, IsBlocked = true });
            db.SaveChanges();
        }

        using var response = await _host.SignInAsync("student1", Password);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var refusal = await RefusalOf(response);
        Assert.Equal(HostRefusalCodes.LabPcBlocked, refusal.Code);
        Assert.Contains("teacher", refusal.Message);
    }

    [Fact]
    public async Task An_invalid_lab_pc_name_gets_400_InvalidLabPc()
    {
        using var response = await _host.SignInAsync("student1", Password, labPc: "LAB 07");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(HostRefusalCodes.InvalidLabPc, (await RefusalOf(response)).Code);
    }

    [Fact]
    public async Task A_reset_password_gets_403_PasswordChangeRequired_but_only_with_the_right_password()
    {
        MustChangePassword(_student);

        using var wrong = await _host.SignInAsync("student1", "Wrong-2026z");
        using var right = await _host.SignInAsync("student1", Password);

        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        Assert.Equal(HostRefusalCodes.SignInFailed, (await RefusalOf(wrong)).Code);
        Assert.Equal(HttpStatusCode.Forbidden, right.StatusCode);
        var refusal = await RefusalOf(right);
        Assert.Equal(HostRefusalCodes.PasswordChangeRequired, refusal.Code);
        Assert.Contains("teacher's PC", refusal.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{\"userName\": 5, \"password\": \"x\", \"labPcName\": \"LAB-07\"}")]
    [InlineData("{\"userName\": \"student1\", \"password\": \"Student-2026a\", \"labPcName\": \"LAB-07\"")]
    public async Task A_body_that_is_not_a_sign_in_gets_400_and_reaches_no_account_rule(string body)
    {
        using var response = await PostRaw(HostApi.SignIn, body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(HostRefusalCodes.BadRequest, (await RefusalOf(response)).Code);
        Assert.Equal(0, AuditRows());
    }

    [Fact]
    public async Task A_body_over_the_limit_gets_413_and_reaches_no_account_rule()
    {
        var json = JsonSerializer.Serialize(new SignInRequest(new string('a', HostApi.MaxSignInBodyBytes), Password, Pc), JsonSerializerOptions.Web);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");   // sends a Content-Length

        using var response = await _host.Client.PostAsync(HostApi.SignIn, content, Ct);

        Assert.NotNull(content.Headers.ContentLength);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal(HostRefusalCodes.TooLarge, (await RefusalOf(response)).Code);
        Assert.Equal(0, AuditRows());
    }

    [Fact]
    public async Task A_body_over_the_limit_sent_without_a_length_also_gets_413()
    {
        // A chunked body has no Content-Length to check up front: the body limit must stop it while it is read.
        var json = JsonSerializer.Serialize(new SignInRequest(new string('a', HostApi.MaxSignInBodyBytes), Password, Pc), JsonSerializerOptions.Web);
        using var content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(json)));
        content.Headers.ContentType = new("application/json");
        using var request = new HttpRequestMessage(HttpMethod.Post, HostApi.SignIn) { Content = content };
        request.Headers.TransferEncodingChunked = true;

        using var response = await _host.Client.SendAsync(request, Ct);

        Assert.Null(request.Content.Headers.ContentLength);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal(HostRefusalCodes.TooLarge, (await RefusalOf(response)).Code);
        Assert.Equal(0, AuditRows());
    }

    // ---- sign-out: the first endpoint that reads the session headers -------------------------------------------

    [Fact]
    public async Task Sign_out_with_its_own_session_answers_204_and_ends_it()
    {
        var token = await SignedInToken();

        using var response = await _host.Client.SendAsync(HostTestServer.WithSession(HttpMethod.Post, HostApi.SignOut, token), Ct);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Null(await _host.Sessions.AuthenticateAsync(token, Pc));
    }

    public static TheoryData<string> BadSessions() => ["no token", "unknown token", "other lab PC", "no lab PC header", "not Bearer"];

    [Theory]
    [MemberData(nameof(BadSessions))]
    public async Task Sign_out_without_its_own_session_gets_401_SignedOut_and_leaves_the_session_alone(string how)
    {
        var token = await SignedInToken();
        using var request = how switch
        {
            "no token" => HostTestServer.WithSession(HttpMethod.Post, HostApi.SignOut, null),
            "unknown token" => HostTestServer.WithSession(HttpMethod.Post, HostApi.SignOut, token[..^1] + (token[^1] == 'A' ? 'B' : 'A')),
            "other lab PC" => HostTestServer.WithSession(HttpMethod.Post, HostApi.SignOut, token, "LAB-08"),
            "no lab PC header" => HostTestServer.WithSession(HttpMethod.Post, HostApi.SignOut, token, labPc: null),
            _ => HostTestServer.WithSession(HttpMethod.Post, HostApi.SignOut, null),
        };
        // "Digest " has the length of "Bearer ": only a check of the scheme itself, not of its length, refuses it (E10).
        if (how == "not Bearer") request.Headers.TryAddWithoutValidation("Authorization", "Digest " + token);

        using var response = await _host.Client.SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer", Assert.Single(response.Headers.WwwAuthenticate).Scheme);
        Assert.Equal(HostRefusalCodes.SignedOut, (await RefusalOf(response)).Code);
        Assert.Equal(_student, (await _host.Sessions.AuthenticateAsync(token, Pc))?.UserId);
    }

    // ---- my assessments (s94): the first endpoint behind the session check that returns a student's data ---------

    /// <summary>The student in a class of an active term, given one published assessment with a window; returns its id.</summary>
    private async Task<long> GiveStudentAnAssessmentAsync(string title, long? studentUserId = null, double opensInHours = -1, double closesInHours = 2)
    {
        var admin = _bed.Admin();
        var teacher = _bed.Teacher();
        var ids = await _bed.BuildBasicAsync(admin);
        Assert.True((await _bed.Service.EnrolAsync(admin, ids.Section, studentUserId ?? _student)).Succeeded);
        using var db = _bed.Factory.Create();
        var assessment = new Assessment
        {
            OwnerUserId = teacher.UserId, Title = title, Mode = AssessmentMode.Exam, Status = AssessmentStatus.Published,
            CreatedUtc = AcademicTestBed.T0.UtcDateTime, UpdatedUtc = AcademicTestBed.T0.UtcDateTime, PublishedUtc = AcademicTestBed.T0.UtcDateTime,
        };
        db.Assessments.Add(assessment);
        db.SaveChanges();
        db.AssessmentSections.Add(new AssessmentSection
        {
            AssessmentId = assessment.Id, SectionId = ids.Section,
            OpensUtc = AcademicTestBed.T0.UtcDateTime.AddHours(opensInHours), ClosesUtc = AcademicTestBed.T0.UtcDateTime.AddHours(closesInHours), TimeLimitMinutes = 45,
        });
        db.SaveChanges();
        return assessment.Id;
    }

    private Task<HttpResponseMessage> GetMyAssessments(string? token, string? labPc = Pc) =>
        _host.Client.SendAsync(HostTestServer.WithSession(HttpMethod.Get, HostApi.MyAssessments, token, labPc), Ct);

    [Fact]
    public async Task My_assessments_answers_200_with_the_students_own_list_never_cached()
    {
        var exam = await GiveStudentAnAssessmentAsync("Loops lab");
        var token = await SignedInToken();

        using var response = await GetMyAssessments(token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString() ?? "");
        var body = await response.Content.ReadFromJsonAsync<MyAssessmentsResponse>(JsonSerializerOptions.Web, Ct);
        Assert.NotNull(body);
        var t0 = AcademicTestBed.T0.UtcDateTime;
        Assert.Equal(new StudentAssessmentSummary(exam, "Loops lab", AssessmentMode.Exam, t0.AddHours(-1), t0.AddHours(2), 45),
            Assert.Single(body.Assessments));
    }

    [Fact]
    public async Task My_assessments_lists_only_the_signed_in_students_own_classes()
    {
        var classmate = AddAccount("student2", UserStatus.Active, Role.Student);
        await GiveStudentAnAssessmentAsync("Their lab", classmate);
        var token = await SignedInToken();                                   // student1, in no class

        using var response = await GetMyAssessments(token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<MyAssessmentsResponse>(JsonSerializerOptions.Web, Ct);
        Assert.Empty(body!.Assessments);
    }

    [Theory]
    [MemberData(nameof(BadSessions))]
    public async Task My_assessments_without_its_own_session_gets_401_SignedOut_and_no_list(string how)
    {
        await GiveStudentAnAssessmentAsync("Loops lab");
        var token = await SignedInToken();
        using var request = how switch
        {
            "no token" => HostTestServer.WithSession(HttpMethod.Get, HostApi.MyAssessments, null),
            "unknown token" => HostTestServer.WithSession(HttpMethod.Get, HostApi.MyAssessments, token[..^1] + (token[^1] == 'A' ? 'B' : 'A')),
            "other lab PC" => HostTestServer.WithSession(HttpMethod.Get, HostApi.MyAssessments, token, "LAB-08"),
            "no lab PC header" => HostTestServer.WithSession(HttpMethod.Get, HostApi.MyAssessments, token, labPc: null),
            _ => HostTestServer.WithSession(HttpMethod.Get, HostApi.MyAssessments, null),
        };
        if (how == "not Bearer") request.Headers.TryAddWithoutValidation("Authorization", "Digest " + token);

        using var response = await _host.Client.SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer", Assert.Single(response.Headers.WwwAuthenticate).Scheme);
        Assert.Equal(HostRefusalCodes.SignedOut, (await RefusalOf(response)).Code);
        Assert.DoesNotContain("Loops lab", await response.Content.ReadAsStringAsync(Ct));
        // Refused at the session check: the listing service was never asked (it would audit a refusal of its own).
        using var db = _bed.Factory.Create();
        Assert.DoesNotContain(db.AuditEvents.ToList(), e => e.Action == MyAssessmentsService.Action);
    }

    [Fact]
    public async Task My_assessments_after_sign_out_gets_401()
    {
        await GiveStudentAnAssessmentAsync("Loops lab");
        var token = await SignedInToken();
        using (var signOut = await _host.Client.SendAsync(HostTestServer.WithSession(HttpMethod.Post, HostApi.SignOut, token), Ct))
            Assert.Equal(HttpStatusCode.NoContent, signOut.StatusCode);

        using var response = await GetMyAssessments(token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(HostRefusalCodes.SignedOut, (await RefusalOf(response)).Code);
    }

    [Fact]
    public async Task My_assessments_of_a_student_deactivated_after_sign_in_gets_401()
    {
        await GiveStudentAnAssessmentAsync("Loops lab");
        var token = await SignedInToken();
        using (var db = _bed.Factory.Create())
        {
            db.Users.Single(u => u.Id == _student).Status = UserStatus.Deactivated;
            db.SaveChanges();
        }

        using var response = await GetMyAssessments(token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(HostRefusalCodes.SignedOut, (await RefusalOf(response)).Code);
    }

    // ---- start attempt (s95): the first endpoint that writes a student's data ----------------------------------

    private Task<HttpResponseMessage> PostStart(string? token, long assessmentId, string? labPc = Pc) =>
        PostStartRaw(token, JsonSerializer.Serialize(new StartAttemptRequest(assessmentId), JsonSerializerOptions.Web), labPc);

    private Task<HttpResponseMessage> PostStartRaw(string? token, string body, string? labPc = Pc)
    {
        var request = HostTestServer.WithSession(HttpMethod.Post, HostApi.Attempts, token, labPc);
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        return _host.Client.SendAsync(request, Ct);
    }

    private int Attempts()
    {
        using var db = _bed.Factory.Create();
        return db.Attempts.Count();
    }

    [Fact]
    public async Task Start_attempt_answers_200_with_the_attempt_never_cached_and_a_second_call_resumes_it()
    {
        var exam = await GiveStudentAnAssessmentAsync("Loops lab");
        var token = await SignedInToken();

        using var response = await PostStart(token, exam);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString() ?? "");
        var body = await response.Content.ReadFromJsonAsync<AttemptResponse>(JsonSerializerOptions.Web, Ct);
        Assert.NotNull(body);
        var t0 = AcademicTestBed.T0.UtcDateTime;
        Assert.Equal((exam, "Loops lab", t0, t0.AddMinutes(45)), (body.AssessmentId, body.Title, body.StartedUtc, body.DeadlineUtc));

        _bed.Clock.Advance(TimeSpan.FromMinutes(5));
        using var again = await PostStart(token, exam);
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        var resumed = await again.Content.ReadFromJsonAsync<AttemptResponse>(JsonSerializerOptions.Web, Ct);
        Assert.Equal((body.AttemptId, t0), (resumed!.AttemptId, resumed.StartedUtc));
        Assert.Equal(1, Attempts());
    }

    [Fact]
    public async Task Start_attempt_of_an_assessment_not_given_to_the_student_gets_404_AssessmentNotFound()
    {
        var classmate = AddAccount("student2", UserStatus.Active, Role.Student);
        var theirs = await GiveStudentAnAssessmentAsync("Their lab", classmate);
        var token = await SignedInToken();

        using var notMine = await PostStart(token, theirs);
        using var unknown = await PostStart(token, 999_999);

        Assert.Equal(HttpStatusCode.NotFound, notMine.StatusCode);
        Assert.Equal(new HostRefusal(HostRefusalCodes.AssessmentNotFound, "This assessment is not available to you."), await RefusalOf(notMine));
        // One answer for both: a student cannot tell another class's assessment from one that does not exist.
        Assert.Equal(await notMine.Content.ReadAsStringAsync(Ct), await unknown.Content.ReadAsStringAsync(Ct));
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(0, Attempts());
    }

    [Fact]
    public async Task Start_attempt_before_the_window_opens_gets_409_NotOpenYet()
    {
        var later = await GiveStudentAnAssessmentAsync("Later lab", opensInHours: 1, closesInHours: 3);
        var token = await SignedInToken();

        using var response = await PostStart(token, later);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(new HostRefusal(HostRefusalCodes.NotOpenYet, "This assessment has not opened yet."), await RefusalOf(response));
        Assert.Equal(0, Attempts());
    }

    [Fact]
    public async Task Start_attempt_after_the_window_ended_gets_409_AssessmentEnded()
    {
        var ended = await GiveStudentAnAssessmentAsync("Ended lab", opensInHours: -3, closesInHours: -1);
        var token = await SignedInToken();

        using var response = await PostStart(token, ended);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(new HostRefusal(HostRefusalCodes.AssessmentEnded, "This assessment has ended."), await RefusalOf(response));
        Assert.Equal(0, Attempts());
    }

    [Theory]
    [MemberData(nameof(BadSessions))]
    public async Task Start_attempt_without_its_own_session_gets_401_SignedOut_and_writes_nothing(string how)
    {
        var exam = await GiveStudentAnAssessmentAsync("Loops lab");
        var token = await SignedInToken();
        var body = JsonSerializer.Serialize(new StartAttemptRequest(exam), JsonSerializerOptions.Web);
        using var request = how switch
        {
            "no token" => HostTestServer.WithSession(HttpMethod.Post, HostApi.Attempts, null),
            "unknown token" => HostTestServer.WithSession(HttpMethod.Post, HostApi.Attempts, token[..^1] + (token[^1] == 'A' ? 'B' : 'A')),
            "other lab PC" => HostTestServer.WithSession(HttpMethod.Post, HostApi.Attempts, token, "LAB-08"),
            "no lab PC header" => HostTestServer.WithSession(HttpMethod.Post, HostApi.Attempts, token, labPc: null),
            _ => HostTestServer.WithSession(HttpMethod.Post, HostApi.Attempts, null),
        };
        if (how == "not Bearer") request.Headers.TryAddWithoutValidation("Authorization", "Digest " + token);
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");

        using var response = await _host.Client.SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer", Assert.Single(response.Headers.WwwAuthenticate).Scheme);
        Assert.Equal(HostRefusalCodes.SignedOut, (await RefusalOf(response)).Code);
        Assert.Equal(0, Attempts());
        // Refused at the session check: the service was never asked (it would audit a refusal of its own).
        using var db = _bed.Factory.Create();
        Assert.DoesNotContain(db.AuditEvents.ToList(), e => e.Action == AttemptService.StartAction);
    }

    [Fact]
    public async Task Start_attempt_checks_the_session_before_it_reads_the_body()
    {
        using var response = await PostStartRaw(null, "not json");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(HostRefusalCodes.SignedOut, (await RefusalOf(response)).Code);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{\"assessmentId\": \"one\"}")]
    public async Task Start_attempt_with_a_body_that_is_not_a_start_gets_400_and_writes_nothing(string body)
    {
        await GiveStudentAnAssessmentAsync("Loops lab");
        var token = await SignedInToken();

        using var response = await PostStartRaw(token, body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(HostRefusalCodes.BadRequest, (await RefusalOf(response)).Code);
        Assert.Equal(0, Attempts());
    }

    [Fact]
    public async Task Start_attempt_with_a_body_over_its_limit_gets_413_and_writes_nothing()
    {
        var exam = await GiveStudentAnAssessmentAsync("Loops lab");
        var token = await SignedInToken();
        // A valid start padded with spaces past the limit: only the size can refuse it.
        var body = JsonSerializer.Serialize(new StartAttemptRequest(exam), JsonSerializerOptions.Web) + new string(' ', HostApi.MaxStartAttemptBodyBytes);

        using var response = await PostStartRaw(token, body);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal(HostRefusalCodes.TooLarge, (await RefusalOf(response)).Code);
        Assert.Equal(0, Attempts());
    }

    [Fact]
    public async Task Start_attempt_of_a_student_deactivated_after_sign_in_gets_401()
    {
        var exam = await GiveStudentAnAssessmentAsync("Loops lab");
        var token = await SignedInToken();
        using (var db = _bed.Factory.Create())
        {
            db.Users.Single(u => u.Id == _student).Status = UserStatus.Deactivated;
            db.SaveChanges();
        }

        using var response = await PostStart(token, exam);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(HostRefusalCodes.SignedOut, (await RefusalOf(response)).Code);
        Assert.Equal(0, Attempts());
    }

    // ---- save draft (s96): the student's code kept on the host ------------------------------------------------

    /// <summary>Gives the assessment one frozen question at position 1 (written straight into the tables).</summary>
    private void AddQuestion(long assessmentId)
    {
        using var db = _bed.Factory.Create();
        var owner = db.Assessments.Single(a => a.Id == assessmentId).OwnerUserId;
        var t0 = AcademicTestBed.T0.UtcDateTime;
        var question = new Question { OwnerUserId = owner, Title = "Print one", Language = "python", CreatedUtc = t0, UpdatedUtc = t0 };
        db.Questions.Add(question);
        db.SaveChanges();
        db.AssessmentQuestions.Add(new AssessmentQuestion
        {
            AssessmentId = assessmentId, QuestionId = question.Id, Position = 1, Points = 1m,
            FrozenTitle = "Print one", FrozenStatement = "Print 1.", FrozenStarterCode = "", FrozenLanguage = "python", FrozenScoringMode = "PartialCredit",
        });
        db.SaveChanges();
    }

    /// <summary>student1 signed in with a started attempt (45-minute limit) at an assessment with one question.</summary>
    private async Task<(string Token, long AttemptId)> StartedAttemptAsync()
    {
        var exam = await GiveStudentAnAssessmentAsync("Loops lab");
        AddQuestion(exam);
        var token = await SignedInToken();
        using var response = await PostStart(token, exam);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (token, (await response.Content.ReadFromJsonAsync<AttemptResponse>(JsonSerializerOptions.Web, Ct))!.AttemptId);
    }

    private Task<HttpResponseMessage> PutDraft(string? token, long attemptId, int position, string code, string? labPc = Pc) =>
        PutDraftRaw(token, JsonSerializer.Serialize(new SaveDraftRequest(attemptId, position, code), JsonSerializerOptions.Web), labPc);

    private Task<HttpResponseMessage> PutDraftRaw(string? token, string body, string? labPc = Pc)
    {
        var request = HostTestServer.WithSession(HttpMethod.Put, HostApi.Drafts, token, labPc);
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        return _host.Client.SendAsync(request, Ct);
    }

    private List<Draft> Drafts()
    {
        using var db = _bed.Factory.Create();
        return db.Drafts.ToList();
    }

    [Fact]
    public async Task Save_draft_answers_200_with_the_hosts_time_never_cached_and_a_second_save_overwrites()
    {
        var (token, attempt) = await StartedAttemptAsync();
        _bed.Clock.Advance(TimeSpan.FromMinutes(2));

        using var response = await PutDraft(token, attempt, 1, "print(1)");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString() ?? "");
        var t0 = AcademicTestBed.T0.UtcDateTime;
        Assert.Equal(new DraftSavedResponse(t0.AddMinutes(2)), await response.Content.ReadFromJsonAsync<DraftSavedResponse>(JsonSerializerOptions.Web, Ct));

        _bed.Clock.Advance(TimeSpan.FromMinutes(1));
        using var again = await PutDraft(token, attempt, 1, "print(2)");
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        var row = Assert.Single(Drafts());
        Assert.Equal((attempt, "print(2)", t0.AddMinutes(3)), (row.AttemptId, row.Code, row.SavedUtc));
    }

    [Fact]
    public async Task Save_draft_of_another_students_attempt_or_an_unknown_question_gets_one_404_AttemptNotFound()
    {
        var (token, attempt) = await StartedAttemptAsync();

        using var unknownQuestion = await PutDraft(token, attempt, 2, "x");
        using var unknownAttempt = await PutDraft(token, attempt + 1000, 1, "x");

        Assert.Equal(HttpStatusCode.NotFound, unknownQuestion.StatusCode);
        Assert.Equal(new HostRefusal(HostRefusalCodes.AttemptNotFound, "This attempt is not available to you."), await RefusalOf(unknownQuestion));
        Assert.Equal(HttpStatusCode.NotFound, unknownAttempt.StatusCode);
        Assert.Equal(await unknownQuestion.Content.ReadAsStringAsync(Ct), await unknownAttempt.Content.ReadAsStringAsync(Ct));
        Assert.Empty(Drafts());
    }

    [Fact]
    public async Task Save_draft_into_a_classmates_attempt_gets_404_and_leaves_it_alone()
    {
        var (_, attempt) = await StartedAttemptAsync();                     // student1's attempt
        AddAccount("student2", UserStatus.Active, Role.Student);
        using var signIn = await _host.SignInAsync("student2", Password);
        var otherToken = (await signIn.Content.ReadFromJsonAsync<SignInResponse>(JsonSerializerOptions.Web, Ct))!.Token;

        using var response = await PutDraft(otherToken, attempt, 1, "not yours");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(HostRefusalCodes.AttemptNotFound, (await RefusalOf(response)).Code);
        Assert.Empty(Drafts());
    }

    [Fact]
    public async Task Save_draft_at_the_deadline_gets_409_AssessmentEnded()
    {
        var (token, attempt) = await StartedAttemptAsync();
        _bed.Clock.Advance(TimeSpan.FromMinutes(45));

        using var response = await PutDraft(token, attempt, 1, "too late");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(new HostRefusal(HostRefusalCodes.AssessmentEnded, "This assessment has ended."), await RefusalOf(response));
        Assert.Empty(Drafts());
    }

    [Fact]
    public async Task Save_draft_with_code_one_character_over_the_limit_gets_413_CodeTooLong()
    {
        var (token, attempt) = await StartedAttemptAsync();

        using var response = await PutDraft(token, attempt, 1, new string('a', 50_001));

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal(new HostRefusal(HostRefusalCodes.CodeTooLong, "Your code is too long: at most 50,000 characters."), await RefusalOf(response));
        Assert.Empty(Drafts());
    }

    [Fact]
    public async Task Save_draft_keeps_a_full_length_program_even_when_every_character_is_escaped_in_json()
    {
        var (token, attempt) = await StartedAttemptAsync();
        var code = new string('\u0001', 50_000);                              // sent as \u0001: six bytes each
        var body = JsonSerializer.Serialize(new SaveDraftRequest(attempt, 1, code), JsonSerializerOptions.Web);
        Assert.True(Encoding.UTF8.GetByteCount(body) > 300_000);

        using var response = await PutDraftRaw(token, body);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(code, Assert.Single(Drafts()).Code);
    }

    [Fact]
    public async Task Save_draft_with_a_body_over_its_limit_gets_413_TooLarge_and_writes_nothing()
    {
        var (token, attempt) = await StartedAttemptAsync();
        // A valid save padded with spaces past the limit: only the size can refuse it.
        var body = JsonSerializer.Serialize(new SaveDraftRequest(attempt, 1, "x"), JsonSerializerOptions.Web) + new string(' ', HostApi.MaxDraftBodyBytes);

        using var response = await PutDraftRaw(token, body);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal(HostRefusalCodes.TooLarge, (await RefusalOf(response)).Code);
        Assert.Empty(Drafts());
    }

    [Theory]
    [MemberData(nameof(BadSessions))]
    public async Task Save_draft_without_its_own_session_gets_401_SignedOut_and_writes_nothing(string how)
    {
        var (token, attempt) = await StartedAttemptAsync();
        var body = JsonSerializer.Serialize(new SaveDraftRequest(attempt, 1, "x"), JsonSerializerOptions.Web);
        using var request = how switch
        {
            "no token" => HostTestServer.WithSession(HttpMethod.Put, HostApi.Drafts, null),
            "unknown token" => HostTestServer.WithSession(HttpMethod.Put, HostApi.Drafts, token[..^1] + (token[^1] == 'A' ? 'B' : 'A')),
            "other lab PC" => HostTestServer.WithSession(HttpMethod.Put, HostApi.Drafts, token, "LAB-08"),
            "no lab PC header" => HostTestServer.WithSession(HttpMethod.Put, HostApi.Drafts, token, labPc: null),
            _ => HostTestServer.WithSession(HttpMethod.Put, HostApi.Drafts, null),
        };
        if (how == "not Bearer") request.Headers.TryAddWithoutValidation("Authorization", "Digest " + token);
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");

        using var response = await _host.Client.SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer", Assert.Single(response.Headers.WwwAuthenticate).Scheme);
        Assert.Equal(HostRefusalCodes.SignedOut, (await RefusalOf(response)).Code);
        Assert.Empty(Drafts());
        // Refused at the session check: the service was never asked (it would audit a refusal of its own).
        using var db = _bed.Factory.Create();
        Assert.DoesNotContain(db.AuditEvents.ToList(), e => e.Action == AttemptService.SaveDraftAction);
    }

    [Fact]
    public async Task Save_draft_checks_the_session_before_it_reads_the_body()
    {
        using var response = await PutDraftRaw(null, "not json");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(HostRefusalCodes.SignedOut, (await RefusalOf(response)).Code);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{\"attemptId\": 1, \"questionPosition\": 1}")]
    [InlineData("{\"attemptId\": 1, \"questionPosition\": 1, \"code\": null}")]
    [InlineData("{\"attemptId\": 1, \"questionPosition\": \"one\", \"code\": \"x\"}")]
    public async Task Save_draft_with_a_body_that_is_not_a_draft_gets_400_and_writes_nothing(string body)
    {
        var (token, _) = await StartedAttemptAsync();

        using var response = await PutDraftRaw(token, body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(HostRefusalCodes.BadRequest, (await RefusalOf(response)).Code);
        Assert.Empty(Drafts());
    }

    [Fact]
    public async Task Save_draft_of_a_student_deactivated_after_sign_in_gets_401()
    {
        var (token, attempt) = await StartedAttemptAsync();
        using (var db = _bed.Factory.Create())
        {
            db.Users.Single(u => u.Id == _student).Status = UserStatus.Deactivated;
            db.SaveChanges();
        }

        using var response = await PutDraft(token, attempt, 1, "x");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(HostRefusalCodes.SignedOut, (await RefusalOf(response)).Code);
        Assert.Empty(Drafts());
    }

    // ---- submit (s97): one question's code handed in, idempotent per attempt (D-048) ---------------------------

    private Task<HttpResponseMessage> PostSubmit(string? token, long attemptId, int position, string code, Guid key, string? labPc = Pc) =>
        PostSubmitRaw(token, JsonSerializer.Serialize(new SubmitRequest(attemptId, position, code, key), JsonSerializerOptions.Web), labPc);

    private Task<HttpResponseMessage> PostSubmitRaw(string? token, string body, string? labPc = Pc)
    {
        var request = HostTestServer.WithSession(HttpMethod.Post, HostApi.Submissions, token, labPc);
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        return _host.Client.SendAsync(request, Ct);
    }

    private List<Submission> Submissions()
    {
        using var db = _bed.Factory.Create();
        return db.Submissions.ToList();
    }

    private void LimitSubmissionsTo(long attemptId, int max)
    {
        using var db = _bed.Factory.Create();
        var assessment = db.Attempts.Single(a => a.Id == attemptId).AssessmentId;
        db.Assessments.Single(a => a.Id == assessment).MaxSubmissions = max;
        db.SaveChanges();
    }

    [Fact]
    public async Task Submit_answers_200_with_a_receipt_never_cached_and_the_same_key_again_gets_the_same_receipt()
    {
        var (token, attempt) = await StartedAttemptAsync();
        _bed.Clock.Advance(TimeSpan.FromMinutes(2));
        var key = Guid.NewGuid();

        using var response = await PostSubmit(token, attempt, 1, "print(1)", key);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString() ?? "");
        var row = Assert.Single(Submissions());
        var t0 = AcademicTestBed.T0.UtcDateTime;
        Assert.Equal(new SubmissionReceipt(row.Id, 1, t0.AddMinutes(2)), await response.Content.ReadFromJsonAsync<SubmissionReceipt>(JsonSerializerOptions.Web, Ct));
        Assert.Equal((attempt, "print(1)", key, SubmissionStatus.Queued), (row.AttemptId, row.Code, row.IdempotencyKey, row.Status));

        _bed.Clock.Advance(TimeSpan.FromMinutes(1));
        using var again = await PostSubmit(token, attempt, 1, "print(1)", key);
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal(await response.Content.ReadAsStringAsync(Ct), await again.Content.ReadAsStringAsync(Ct));
        Assert.Single(Submissions());
    }

    [Fact]
    public async Task Submit_to_another_students_attempt_or_an_unknown_question_gets_one_404_AttemptNotFound()
    {
        var (token, attempt) = await StartedAttemptAsync();
        AddAccount("student2", UserStatus.Active, Role.Student);
        using var signIn = await _host.SignInAsync("student2", Password);
        var otherToken = (await signIn.Content.ReadFromJsonAsync<SignInResponse>(JsonSerializerOptions.Web, Ct))!.Token;

        using var unknownQuestion = await PostSubmit(token, attempt, 2, "x", Guid.NewGuid());
        using var unknownAttempt = await PostSubmit(token, attempt + 1000, 1, "x", Guid.NewGuid());
        using var notYours = await PostSubmit(otherToken, attempt, 1, "x", Guid.NewGuid());

        Assert.Equal(HttpStatusCode.NotFound, unknownQuestion.StatusCode);
        Assert.Equal(new HostRefusal(HostRefusalCodes.AttemptNotFound, "This attempt is not available to you."), await RefusalOf(unknownQuestion));
        var body = await unknownQuestion.Content.ReadAsStringAsync(Ct);
        Assert.Equal((HttpStatusCode.NotFound, body), (unknownAttempt.StatusCode, await unknownAttempt.Content.ReadAsStringAsync(Ct)));
        Assert.Equal((HttpStatusCode.NotFound, body), (notYours.StatusCode, await notYours.Content.ReadAsStringAsync(Ct)));
        Assert.Empty(Submissions());
    }

    [Fact]
    public async Task Submit_at_the_deadline_gets_409_AssessmentEnded()
    {
        var (token, attempt) = await StartedAttemptAsync();
        _bed.Clock.Advance(TimeSpan.FromMinutes(45));

        using var response = await PostSubmit(token, attempt, 1, "too late", Guid.NewGuid());

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(new HostRefusal(HostRefusalCodes.AssessmentEnded, "This assessment has ended."), await RefusalOf(response));
        Assert.Empty(Submissions());
    }

    [Fact]
    public async Task Submit_over_the_limit_gets_409_SubmissionLimitReached()
    {
        var (token, attempt) = await StartedAttemptAsync();
        LimitSubmissionsTo(attempt, 1);
        using var first = await PostSubmit(token, attempt, 1, "a", Guid.NewGuid());
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        using var response = await PostSubmit(token, attempt, 1, "b", Guid.NewGuid());

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(new HostRefusal(HostRefusalCodes.SubmissionLimitReached, "You have used all your submissions for this question."), await RefusalOf(response));
        Assert.Single(Submissions());
    }

    [Fact]
    public async Task Submit_with_a_used_key_for_other_code_gets_409_IdempotencyKeyReused()
    {
        var (token, attempt) = await StartedAttemptAsync();
        var key = Guid.NewGuid();
        using var first = await PostSubmit(token, attempt, 1, "a", key);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        using var response = await PostSubmit(token, attempt, 1, "b", key);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(new HostRefusal(HostRefusalCodes.IdempotencyKeyReused, "This submission does not match the one sent before it. Submit again."), await RefusalOf(response));
        Assert.Equal("a", Assert.Single(Submissions()).Code);
    }

    [Fact]
    public async Task Submit_with_code_one_character_over_the_limit_gets_413_CodeTooLong()
    {
        var (token, attempt) = await StartedAttemptAsync();

        using var response = await PostSubmit(token, attempt, 1, new string('a', 50_001), Guid.NewGuid());

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal(new HostRefusal(HostRefusalCodes.CodeTooLong, "Your code is too long: at most 50,000 characters."), await RefusalOf(response));
        Assert.Empty(Submissions());
    }

    [Fact]
    public async Task Submit_receives_a_full_length_program_even_when_every_character_is_escaped_in_json()
    {
        var (token, attempt) = await StartedAttemptAsync();
        var code = new string('\u0001', 50_000);                              // sent as \u0001: six bytes each
        var body = JsonSerializer.Serialize(new SubmitRequest(attempt, 1, code, Guid.NewGuid()), JsonSerializerOptions.Web);
        Assert.True(Encoding.UTF8.GetByteCount(body) > 300_000);

        using var response = await PostSubmitRaw(token, body);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(code, Assert.Single(Submissions()).Code);
    }

    [Fact]
    public async Task Submit_with_a_body_over_its_limit_gets_413_TooLarge_and_writes_nothing()
    {
        var (token, attempt) = await StartedAttemptAsync();
        // A valid submission padded with spaces past the limit: only the size can refuse it.
        var body = JsonSerializer.Serialize(new SubmitRequest(attempt, 1, "x", Guid.NewGuid()), JsonSerializerOptions.Web) + new string(' ', HostApi.MaxSubmitBodyBytes);

        using var response = await PostSubmitRaw(token, body);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal(HostRefusalCodes.TooLarge, (await RefusalOf(response)).Code);
        Assert.Empty(Submissions());
    }

    [Theory]
    [MemberData(nameof(BadSessions))]
    public async Task Submit_without_its_own_session_gets_401_SignedOut_and_writes_nothing(string how)
    {
        var (token, attempt) = await StartedAttemptAsync();
        var body = JsonSerializer.Serialize(new SubmitRequest(attempt, 1, "x", Guid.NewGuid()), JsonSerializerOptions.Web);
        using var request = how switch
        {
            "no token" => HostTestServer.WithSession(HttpMethod.Post, HostApi.Submissions, null),
            "unknown token" => HostTestServer.WithSession(HttpMethod.Post, HostApi.Submissions, token[..^1] + (token[^1] == 'A' ? 'B' : 'A')),
            "other lab PC" => HostTestServer.WithSession(HttpMethod.Post, HostApi.Submissions, token, "LAB-08"),
            "no lab PC header" => HostTestServer.WithSession(HttpMethod.Post, HostApi.Submissions, token, labPc: null),
            _ => HostTestServer.WithSession(HttpMethod.Post, HostApi.Submissions, null),
        };
        if (how == "not Bearer") request.Headers.TryAddWithoutValidation("Authorization", "Digest " + token);
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");

        using var response = await _host.Client.SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer", Assert.Single(response.Headers.WwwAuthenticate).Scheme);
        Assert.Equal(HostRefusalCodes.SignedOut, (await RefusalOf(response)).Code);
        Assert.Empty(Submissions());
        // Refused at the session check: the service was never asked (it would audit a refusal of its own).
        using var db = _bed.Factory.Create();
        Assert.DoesNotContain(db.AuditEvents.ToList(), e => e.Action == AttemptService.SubmitAction);
    }

    [Fact]
    public async Task Submit_checks_the_session_before_it_reads_the_body()
    {
        using var response = await PostSubmitRaw(null, "not json");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(HostRefusalCodes.SignedOut, (await RefusalOf(response)).Code);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{\"attemptId\": 1, \"questionPosition\": 1, \"idempotencyKey\": \"6f1c2a52-8a43-4f55-9d0e-2f4b8f0f3c11\"}")]
    [InlineData("{\"attemptId\": 1, \"questionPosition\": 1, \"code\": null, \"idempotencyKey\": \"6f1c2a52-8a43-4f55-9d0e-2f4b8f0f3c11\"}")]
    [InlineData("{\"attemptId\": 1, \"questionPosition\": 1, \"code\": \"x\"}")]
    [InlineData("{\"attemptId\": 1, \"questionPosition\": 1, \"code\": \"x\", \"idempotencyKey\": \"00000000-0000-0000-0000-000000000000\"}")]
    [InlineData("{\"attemptId\": 1, \"questionPosition\": 1, \"code\": \"x\", \"idempotencyKey\": \"not a key\"}")]
    public async Task Submit_with_a_body_that_is_not_a_submission_gets_400_and_writes_nothing(string body)
    {
        var (token, _) = await StartedAttemptAsync();

        using var response = await PostSubmitRaw(token, body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(HostRefusalCodes.BadRequest, (await RefusalOf(response)).Code);
        Assert.Empty(Submissions());
    }

    [Fact]
    public async Task Submit_of_a_student_deactivated_after_sign_in_gets_401()
    {
        var (token, attempt) = await StartedAttemptAsync();
        using (var db = _bed.Factory.Create())
        {
            db.Users.Single(u => u.Id == _student).Status = UserStatus.Deactivated;
            db.SaveChanges();
        }

        using var response = await PostSubmit(token, attempt, 1, "x", Guid.NewGuid());

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(HostRefusalCodes.SignedOut, (await RefusalOf(response)).Code);
        Assert.Empty(Submissions());
    }

    // ---- results (s98): the student's permitted marks for their own attempt ------------------------------------

    private Task<HttpResponseMessage> GetResults(string? token, string path, string? labPc = Pc) =>
        _host.Client.SendAsync(HostTestServer.WithSession(HttpMethod.Get, path, token, labPc), Ct);

    /// <summary>A visible and a hidden frozen test on question 1, and one graded submission: visible passed, hidden failed, score 0.5.</summary>
    private async Task GradedOneAsync(string token, long attempt)
    {
        using (var submitted = await PostSubmit(token, attempt, 1, "print(1)", Guid.NewGuid()))
            Assert.Equal(HttpStatusCode.OK, submitted.StatusCode);
        using var db = _bed.Factory.Create();
        var submission = db.Submissions.Single();
        var visible = new AssessmentTestCase { AssessmentQuestionId = submission.AssessmentQuestionId, Position = 1, Input = "", ExpectedOutput = "1" };
        var hidden = new AssessmentTestCase { AssessmentQuestionId = submission.AssessmentQuestionId, Position = 2, Input = "h", ExpectedOutput = "2", IsHidden = true };
        db.AssessmentTestCases.AddRange(visible, hidden);
        db.SaveChanges();
        db.SubmissionResults.AddRange(
            new SubmissionResult { SubmissionId = submission.Id, AssessmentTestCaseId = visible.Id, Outcome = "Success", Verdict = "Passed" },
            new SubmissionResult { SubmissionId = submission.Id, AssessmentTestCaseId = hidden.Id, Outcome = "Success", Verdict = "Failed" });
        submission.Status = SubmissionStatus.Graded;
        submission.GradedUtc = AcademicTestBed.T0.UtcDateTime;
        submission.Score = 0.5m;
        db.SaveChanges();
    }

    [Fact]
    public async Task Results_answer_200_with_the_latest_graded_marks_never_cached()
    {
        var (token, attempt) = await StartedAttemptAsync();
        await GradedOneAsync(token, attempt);

        using var response = await GetResults(token, HostApi.Results(attempt));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString() ?? "");
        var results = (await response.Content.ReadFromJsonAsync<ResultsResponse>(JsonSerializerOptions.Web, Ct))!;
        Assert.Equal((attempt, true), (results.AttemptId, results.FeedbackReleased));
        Assert.Equal([new QuestionResult(1, 1m, 1, 0.5m, 1, 1, 0, 1)], results.Questions);
    }

    [Fact]
    public async Task Results_withheld_by_the_feedback_rule_travel_without_score_or_hidden_passes()
    {
        var (token, attempt) = await StartedAttemptAsync();
        await GradedOneAsync(token, attempt);
        using (var db = _bed.Factory.Create())
        {
            db.Assessments.Single().FeedbackRelease = FeedbackRelease.Never;
            db.SaveChanges();
        }

        using var response = await GetResults(token, HostApi.Results(attempt));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var results = (await response.Content.ReadFromJsonAsync<ResultsResponse>(JsonSerializerOptions.Web, Ct))!;
        Assert.False(results.FeedbackReleased);
        Assert.Equal([new QuestionResult(1, 1m, 1, null, 1, 1, null, 1)], results.Questions);
    }

    [Fact]
    public async Task Results_of_another_students_or_an_unknown_or_unreadable_attempt_get_one_404_AttemptNotFound()
    {
        var (token, attempt) = await StartedAttemptAsync();
        AddAccount("student2", UserStatus.Active, Role.Student);
        using var signIn = await _host.SignInAsync("student2", Password);
        var otherToken = (await signIn.Content.ReadFromJsonAsync<SignInResponse>(JsonSerializerOptions.Web, Ct))!.Token;

        using var notYours = await GetResults(otherToken, HostApi.Results(attempt));
        using var unknown = await GetResults(token, HostApi.Results(attempt + 1000));
        using var notANumber = await GetResults(token, "/api/attempts/abc/results");
        using var tooBig = await GetResults(token, "/api/attempts/99999999999999999999/results");

        Assert.Equal(HttpStatusCode.NotFound, notYours.StatusCode);
        Assert.Equal(new HostRefusal(HostRefusalCodes.AttemptNotFound, "This attempt is not available to you."), await RefusalOf(notYours));
        var body = await notYours.Content.ReadAsStringAsync(Ct);
        foreach (var other in new[] { unknown, notANumber, tooBig })
            Assert.Equal((HttpStatusCode.NotFound, body), (other.StatusCode, await other.Content.ReadAsStringAsync(Ct)));
    }

    [Theory]
    [MemberData(nameof(BadSessions))]
    public async Task Results_without_their_own_session_get_401_SignedOut(string how)
    {
        var (token, attempt) = await StartedAttemptAsync();
        var path = HostApi.Results(attempt);
        using var request = how switch
        {
            "no token" => HostTestServer.WithSession(HttpMethod.Get, path, null),
            "unknown token" => HostTestServer.WithSession(HttpMethod.Get, path, token[..^1] + (token[^1] == 'A' ? 'B' : 'A')),
            "other lab PC" => HostTestServer.WithSession(HttpMethod.Get, path, token, "LAB-08"),
            "no lab PC header" => HostTestServer.WithSession(HttpMethod.Get, path, token, labPc: null),
            _ => HostTestServer.WithSession(HttpMethod.Get, path, null),
        };
        if (how == "not Bearer") request.Headers.TryAddWithoutValidation("Authorization", "Digest " + token);

        using var response = await _host.Client.SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer", Assert.Single(response.Headers.WwwAuthenticate).Scheme);
        Assert.Equal(HostRefusalCodes.SignedOut, (await RefusalOf(response)).Code);
    }

    [Fact]
    public async Task Results_check_the_session_before_they_read_the_attempt_id()
    {
        using var response = await GetResults(null, "/api/attempts/abc/results");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(HostRefusalCodes.SignedOut, (await RefusalOf(response)).Code);
    }

    [Fact]
    public async Task Results_of_a_student_deactivated_after_sign_in_get_401()
    {
        var (token, attempt) = await StartedAttemptAsync();
        using (var db = _bed.Factory.Create())
        {
            db.Users.Single(u => u.Id == _student).Status = UserStatus.Deactivated;
            db.SaveChanges();
        }

        using var response = await GetResults(token, HostApi.Results(attempt));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(HostRefusalCodes.SignedOut, (await RefusalOf(response)).Code);
    }
}
