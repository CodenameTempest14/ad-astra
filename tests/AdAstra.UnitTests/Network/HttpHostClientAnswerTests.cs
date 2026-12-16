using System.Net;
using System.Security.Authentication;
using System.Text;
using AdAstra.Application.Network;
using AdAstra.LabClient;
using Xunit;

namespace AdAstra.UnitTests.Network;

/// <summary>
/// P06-13 (s102): how the lab client turns what came back into a <see cref="HostCallResult{T}"/>. The real host never sends a
/// 500, a broken body or a refusal without its body, so those answers come from a stub handler here; the real pinned link is in
/// the integration tests (<c>HttpHostClientTests</c>). The rule: never throw for network trouble; retry-able trouble is
/// <see cref="HostCallError.Unreachable"/>, a wrong certificate is <see cref="HostCallError.WrongHost"/>, a 401 is
/// <see cref="HostCallError.SignedOut"/> unless the host named another reason, any other refusal is
/// <see cref="HostCallError.Refused"/> with the host's code and sentence.
/// </summary>
[Trait("Category", "Fast")]
public class HttpHostClientAnswerTests
{
    private const string LabPc = "LAB-07";
    private static readonly Uri Host = new("https://192.168.1.10:47443");

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> answer, TimeSpan delay) : HttpMessageHandler
    {
        public List<(HttpMethod Method, string Path, string? Authorization, string? LabPc, string? Body)> Seen { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Seen.Add((request.Method, request.RequestUri!.PathAndQuery, request.Headers.Authorization?.ToString(),
                request.Headers.TryGetValues(HostApi.LabPcHeader, out var v) ? string.Join("|", v) : null,
                request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken)));
            cancellationToken.ThrowIfCancellationRequested();
            if (delay > TimeSpan.Zero) await Task.Delay(delay, cancellationToken);   // a host that is slow to answer, as a socket waits
            return answer(request);
        }
    }

    private static HttpResponseMessage Answer(HttpStatusCode status, string? json) =>
        new(status) { Content = json is null ? null : new StringContent(json, Encoding.UTF8, "application/json") };

    private static (HttpHostClient Client, StubHandler Handler) ClientAnswering(Func<HttpRequestMessage, HttpResponseMessage> answer, TimeSpan? timeout = null, TimeSpan? delay = null)
    {
        var handler = new StubHandler(answer, delay ?? TimeSpan.Zero);
        return (new HttpHostClient(Host, LabPc, handler, timeout ?? TimeSpan.FromSeconds(5)), handler);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task A_server_error_is_unreachable_so_the_lab_pc_tries_again_later(HttpStatusCode status)
    {
        var (client, _) = ClientAnswering(_ => Answer(status, null));
        using (client)
        {
            var result = await client.SubmitAsync("tok", new SubmitRequest(1, 1, "x", Guid.NewGuid()), Ct);
            Assert.Equal(HostCallError.Unreachable, result.Error);
            Assert.Null(result.Value);
        }
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("")]
    [InlineData("{\"token\": 5")]
    public async Task A_success_whose_body_cannot_be_read_is_unreachable_never_a_crash(string body)
    {
        var (client, _) = ClientAnswering(_ => Answer(HttpStatusCode.OK, body));
        using (client)
            Assert.Equal(HostCallError.Unreachable, (await client.SignInAsync(new SignInRequest("ana", "pw", LabPc), Ct)).Error);
    }

    [Fact]
    public async Task A_refusal_carries_the_hosts_code_and_sentence()
    {
        var (client, _) = ClientAnswering(_ => Answer(HttpStatusCode.Conflict, "{\"code\":\"SubmissionLimitReached\",\"message\":\"You have used all your submissions for this question.\"}"));
        using (client)
        {
            var result = await client.SubmitAsync("tok", new SubmitRequest(1, 1, "x", Guid.NewGuid()), Ct);
            Assert.Equal(HostCallError.Refused, result.Error);
            Assert.Equal(HostRefusalCodes.SubmissionLimitReached, result.RefusalCode);
            Assert.Equal("You have used all your submissions for this question.", result.Message);
        }
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, null)]
    [InlineData(HttpStatusCode.BadRequest, "garbage")]
    [InlineData(HttpStatusCode.Forbidden, "{\"unexpected\":1}")]
    public async Task A_refusal_without_the_hosts_body_is_still_refused_with_a_plain_sentence_and_no_code(HttpStatusCode status, string? body)
    {
        var (client, _) = ClientAnswering(_ => Answer(status, body));
        using (client)
        {
            var result = await client.StartAttemptAsync("tok", new StartAttemptRequest(3), Ct);
            Assert.Equal(HostCallError.Refused, result.Error);
            Assert.Null(result.RefusalCode);
            Assert.Equal(HttpHostClient.UnexplainedRefusal, result.Message);
        }
    }

    [Theory]
    [InlineData("{\"code\":\"SignedOut\",\"message\":\"You are signed out. Sign in again.\"}")]
    [InlineData(null)]
    public async Task A_401_is_signed_out(string? body)
    {
        var (client, _) = ClientAnswering(_ => Answer(HttpStatusCode.Unauthorized, body));
        using (client)
        {
            var result = await client.MyAssessmentsAsync("tok", Ct);
            Assert.Equal(HostCallError.SignedOut, result.Error);
            Assert.Null(result.Value);
        }
    }

    [Fact]
    public async Task A_401_that_names_a_failed_sign_in_is_a_refusal_with_its_sentence()
    {
        var (client, _) = ClientAnswering(_ => Answer(HttpStatusCode.Unauthorized, "{\"code\":\"SignInFailed\",\"message\":\"Sign-in failed. Check your username and password.\"}"));
        using (client)
        {
            var result = await client.SignInAsync(new SignInRequest("ana", "wrong", LabPc), Ct);
            Assert.Equal(HostCallError.Refused, result.Error);
            Assert.Equal(HostRefusalCodes.SignInFailed, result.RefusalCode);
            Assert.Equal("Sign-in failed. Check your username and password.", result.Message);
        }
    }

    [Fact]
    public async Task A_certificate_refused_by_the_pin_is_the_wrong_host()
    {
        var (client, _) = ClientAnswering(_ => throw new HttpRequestException("SSL", new AuthenticationException("The remote certificate was rejected")));
        using (client)
            Assert.Equal(HostCallError.WrongHost, (await client.PingAsync(Ct)).Error);
    }

    [Fact]
    public async Task No_answer_at_all_is_unreachable()
    {
        var (client, _) = ClientAnswering(_ => throw new HttpRequestException("No connection could be made", new System.Net.Sockets.SocketException(10061)));
        using (client)
            Assert.Equal(HostCallError.Unreachable, (await client.PingAsync(Ct)).Error);
    }

    /// <summary>A body that breaks off while it is read, as when the cable is pulled mid-answer.</summary>
    private sealed class BrokenStream : MemoryStream
    {
        public override int Read(byte[] buffer, int offset, int count) => throw new IOException("The connection was cut.");
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => throw new IOException("The connection was cut.");
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => throw new IOException("The connection was cut.");
    }

    [Fact]
    public async Task An_answer_cut_off_midway_is_unreachable()
    {
        var (client, _) = ClientAnswering(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new BrokenStream()) });
        using (client)
            Assert.Equal(HostCallError.Unreachable, (await client.SubmitAsync("tok", new SubmitRequest(1, 1, "x", Guid.NewGuid()), Ct)).Error);
    }

    [Fact]
    public async Task A_host_too_slow_to_answer_is_unreachable_after_the_timeout()
    {
        var (client, _) = ClientAnswering(_ => Answer(HttpStatusCode.OK, "{\"service\":\"Ad Astra\"}"), timeout: TimeSpan.FromMilliseconds(200), delay: TimeSpan.FromSeconds(5));
        using (client)
            Assert.Equal(HostCallError.Unreachable, (await client.PingAsync(Ct)).Error);
    }

    [Fact]
    public async Task The_callers_own_cancel_is_not_network_trouble_it_cancels()
    {
        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();
        var (client, _) = ClientAnswering(_ => Answer(HttpStatusCode.OK, "{\"service\":\"Ad Astra\"}"));
        using (client)
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.PingAsync(cancel.Token));
    }

    [Fact]
    public async Task Each_call_goes_to_its_own_address_and_only_session_calls_carry_the_token_and_the_lab_pc()
    {
        var (client, handler) = ClientAnswering(r => r.RequestUri!.AbsolutePath switch
        {
            HostApi.Ping => Answer(HttpStatusCode.OK, "{\"service\":\"Ad Astra\"}"),
            HostApi.SignIn => Answer(HttpStatusCode.OK, "{\"token\":\"t0k\",\"displayName\":\"Ana\",\"expiresUtc\":\"2026-12-16T09:00:00Z\"}"),
            HostApi.MyAssessments => Answer(HttpStatusCode.OK, "{\"assessments\":[]}"),
            HostApi.Attempts => Answer(HttpStatusCode.OK, "{\"attemptId\":4,\"assessmentId\":3,\"title\":\"T\",\"instructions\":\"\",\"mode\":2,\"startedUtc\":\"2026-12-16T08:00:00Z\",\"deadlineUtc\":null,\"maxSubmissions\":null,\"maxRunsPerQuestion\":null,\"questions\":[],\"draftKey\":\"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA\"}"),
            HostApi.Drafts => Answer(HttpStatusCode.OK, "{\"savedUtc\":\"2026-12-16T08:01:00Z\"}"),
            HostApi.Submissions => Answer(HttpStatusCode.OK, "{\"submissionId\":9,\"submissionNumber\":1,\"receivedUtc\":\"2026-12-16T08:02:00Z\"}"),
            _ => Answer(HttpStatusCode.OK, "{\"attemptId\":4,\"feedbackReleased\":false,\"questions\":[]}"),
        });
        var key = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");
        using (client)
        {
            Assert.Equal("Ad Astra", (await client.PingAsync(Ct)).Value!.Service);
            Assert.Equal("t0k", (await client.SignInAsync(new SignInRequest("ana", "pw", LabPc), Ct)).Value!.Token);
            Assert.Empty((await client.MyAssessmentsAsync("t0k", Ct)).Value!.Assessments);
            Assert.Equal(4, (await client.StartAttemptAsync("t0k", new StartAttemptRequest(3), Ct)).Value!.AttemptId);
            Assert.Equal(new DateTime(2026, 12, 16, 8, 1, 0, DateTimeKind.Utc), (await client.SaveDraftAsync("t0k", new SaveDraftRequest(4, 1, "c"), Ct)).Value!.SavedUtc);
            Assert.Equal(9, (await client.SubmitAsync("t0k", new SubmitRequest(4, 1, "c", key), Ct)).Value!.SubmissionId);
            Assert.False((await client.ResultsAsync("t0k", 4, Ct)).Value!.FeedbackReleased);
        }

        Assert.Equal(
        [
            (HttpMethod.Get, HostApi.Ping, (string?)null, (string?)null, (string?)null),
            (HttpMethod.Post, HostApi.SignIn, null, null, "{\"userName\":\"ana\",\"password\":\"pw\",\"labPcName\":\"LAB-07\"}"),
            (HttpMethod.Get, HostApi.MyAssessments, "Bearer t0k", LabPc, null),
            (HttpMethod.Post, HostApi.Attempts, "Bearer t0k", LabPc, "{\"assessmentId\":3}"),
            (HttpMethod.Put, HostApi.Drafts, "Bearer t0k", LabPc, "{\"attemptId\":4,\"questionPosition\":1,\"code\":\"c\"}"),
            (HttpMethod.Post, HostApi.Submissions, "Bearer t0k", LabPc, "{\"attemptId\":4,\"questionPosition\":1,\"code\":\"c\",\"idempotencyKey\":\"0f8fad5b-d9cb-469f-a165-70867728950e\"}"),
            (HttpMethod.Get, HostApi.Results(4), "Bearer t0k", LabPc, null),
        ], handler.Seen);
    }

    [Theory]
    [InlineData("")]
    [InlineData("ABCD-EFGH")]
    [InlineData("not a code at all!")]
    public void A_malformed_connection_code_is_refused_when_the_client_is_made(string code)
        => Assert.Throws<ArgumentException>(() => new HttpHostClient(Host, code, LabPc));
}
