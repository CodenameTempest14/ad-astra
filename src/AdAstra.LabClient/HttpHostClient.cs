using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Authentication;
using System.Text.Json;
using AdAstra.Application.Network;

namespace AdAstra.LabClient;

/// <summary>
/// The lab PC's way to the host (P06-13, D-045..D-048): <see cref="IHostClient"/> over HTTPS, pinned to the host's certificate
/// by the connection code (<see cref="PinnedHostHandler"/>). One instance talks to one host as one lab PC.
/// <para>What an answer becomes (tested in <c>HttpHostClientAnswerTests</c> and, over the real link, <c>HttpHostClientTests</c>):</para>
/// <list type="bullet">
/// <item>2xx with a body that reads as the expected response: the value.</item>
/// <item>No answer, a timeout, a 5xx, or a 2xx whose body cannot be read: <see cref="HostCallError.Unreachable"/>. All of
/// these are safe to try again later (a submission carries its idempotency key, D-048).</item>
/// <item>A certificate the pin refused: <see cref="HostCallError.WrongHost"/>. Nothing was sent: the handshake failed first.</item>
/// <item>401: <see cref="HostCallError.SignedOut"/>, unless the host's body names another reason (a failed sign-in is a
/// refusal the student must read).</item>
/// <item>Any other 4xx: <see cref="HostCallError.Refused"/> with the host's code and sentence, or <see cref="UnexplainedRefusal"/>
/// and no code when the body is not the host's <see cref="HostRefusal"/>.</item>
/// </list>
/// Network trouble never throws. The caller's own cancel does (<see cref="OperationCanceledException"/>): it is not trouble.
/// The token lives only in memory, in the caller's hands; nothing here writes to disk (D-047).
/// </summary>
public sealed class HttpHostClient : IHostClient, IDisposable
{
    /// <summary>How long one call may take before it counts as unreachable. A grading result is never waited for here.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(15);

    /// <summary>What a student reads for a refusal that came without the host's own sentence (another program, a version mismatch).</summary>
    public const string UnexplainedRefusal = "The teacher's PC refused the request. Ask your teacher.";

    /// <summary>
    /// The web defaults the host writes with, read strictly: a missing constructor value or a null where the contract says
    /// "never null" is a body that cannot be read, not a half-filled record.
    /// </summary>
    private static readonly JsonSerializerOptions Strict = new(JsonSerializerOptions.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    private readonly HttpClient _http;
    private readonly string _labPcName;

    /// <param name="hostAddress">The teacher's PC, for example <c>https://192.168.1.10:47443</c>.</param>
    /// <param name="connectionCode">The code shown on the teacher's PC; a malformed one is refused here (<see cref="ArgumentException"/>).</param>
    /// <param name="labPcName">This PC's name, sent with every session call; the host binds the session to it.</param>
    public HttpHostClient(Uri hostAddress, string connectionCode, string labPcName, TimeSpan? timeout = null)
        : this(hostAddress, labPcName, PinnedHostHandler.Create(WellFormed(connectionCode)), timeout ?? DefaultTimeout)
    {
    }

    /// <summary>For tests: any handler (a stub that answers 500 or a broken body, which the real host never does).</summary>
    internal HttpHostClient(Uri hostAddress, string labPcName, HttpMessageHandler handler, TimeSpan timeout)
    {
        ArgumentNullException.ThrowIfNull(hostAddress);
        ArgumentException.ThrowIfNullOrWhiteSpace(labPcName);
        ArgumentNullException.ThrowIfNull(handler);
        _labPcName = labPcName;
        _http = new HttpClient(handler, disposeHandler: true) { BaseAddress = hostAddress, Timeout = timeout };
    }

    private static string WellFormed(string connectionCode) =>
        ConnectionCode.TryNormalize(connectionCode, out var code)
            ? code
            : throw new ArgumentException("The connection code is not 16 characters of the code alphabet.", nameof(connectionCode));

    public void Dispose() => _http.Dispose();

    public Task<HostCallResult<PingResponse>> PingAsync(CancellationToken cancellationToken) =>
        SendAsync<PingResponse>(HttpMethod.Get, HostApi.Ping, token: null, body: null, cancellationToken);

    public Task<HostCallResult<SignInResponse>> SignInAsync(SignInRequest request, CancellationToken cancellationToken) =>
        SendAsync<SignInResponse>(HttpMethod.Post, HostApi.SignIn, token: null, request ?? throw new ArgumentNullException(nameof(request)), cancellationToken);

    public Task<HostCallResult<MyAssessmentsResponse>> MyAssessmentsAsync(string token, CancellationToken cancellationToken) =>
        SendAsync<MyAssessmentsResponse>(HttpMethod.Get, HostApi.MyAssessments, token, body: null, cancellationToken);

    public Task<HostCallResult<AttemptResponse>> StartAttemptAsync(string token, StartAttemptRequest request, CancellationToken cancellationToken) =>
        SendAsync<AttemptResponse>(HttpMethod.Post, HostApi.Attempts, token, request ?? throw new ArgumentNullException(nameof(request)), cancellationToken);

    public Task<HostCallResult<DraftSavedResponse>> SaveDraftAsync(string token, SaveDraftRequest request, CancellationToken cancellationToken) =>
        SendAsync<DraftSavedResponse>(HttpMethod.Put, HostApi.Drafts, token, request ?? throw new ArgumentNullException(nameof(request)), cancellationToken);

    public Task<HostCallResult<SubmissionReceipt>> SubmitAsync(string token, SubmitRequest request, CancellationToken cancellationToken) =>
        SendAsync<SubmissionReceipt>(HttpMethod.Post, HostApi.Submissions, token, request ?? throw new ArgumentNullException(nameof(request)), cancellationToken);

    public Task<HostCallResult<ResultsResponse>> ResultsAsync(string token, long attemptId, CancellationToken cancellationToken) =>
        SendAsync<ResultsResponse>(HttpMethod.Get, HostApi.Results(attemptId), token, body: null, cancellationToken);

    private async Task<HostCallResult<T>> SendAsync<T>(HttpMethod method, string path, string? token, object? body, CancellationToken cancellationToken)
        where T : class, IHostResponse
    {
        using var request = new HttpRequestMessage(method, path);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.Add(HostApi.LabPcHeader, _labPcName);
        }
        if (body is not null) request.Content = JsonContent.Create(body, body.GetType(), options: JsonSerializerOptions.Web);

        try
        {
            using var response = await _http.SendAsync(request, cancellationToken);
            var text = await response.Content.ReadAsStringAsync(cancellationToken);

            if (response.IsSuccessStatusCode)
                return TryRead<T>(text) is { } value ? HostCallResult<T>.Ok(value) : HostCallResult<T>.Fail(HostCallError.Unreachable);
            if ((int)response.StatusCode >= 500)
                return HostCallResult<T>.Fail(HostCallError.Unreachable);

            var refusal = TryRead<HostRefusal>(text);
            if (response.StatusCode == HttpStatusCode.Unauthorized && (refusal is null || refusal.Code == HostRefusalCodes.SignedOut))
                return HostCallResult<T>.Fail(HostCallError.SignedOut);
            return refusal is null
                ? HostCallResult<T>.Fail(HostCallError.Refused, UnexplainedRefusal)
                : HostCallResult<T>.Fail(HostCallError.Refused, refusal.Message, refusal.Code);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return HostCallResult<T>.Fail(HostCallError.Unreachable);   // the timeout, not the caller
        }
        catch (HttpRequestException e) when (IsCertificateRefusal(e))
        {
            return HostCallResult<T>.Fail(HostCallError.WrongHost);
        }
        catch (HttpRequestException)
        {
            // Refused connection, no route, cut off mid-answer: HttpClient reads the whole body inside SendAsync and wraps a
            // break there in HttpRequestException too (s102 mutation C10: a separate IOException catch was never reached).
            return HostCallResult<T>.Fail(HostCallError.Unreachable);
        }
    }

    /// <summary>The TLS handshake failed: the pin (or TLS itself) refused what answered, so it is not our host.</summary>
    private static bool IsCertificateRefusal(HttpRequestException e)
    {
        for (Exception? inner = e; inner is not null; inner = inner.InnerException)
            if (inner is AuthenticationException) return true;
        return false;
    }

    private static T? TryRead<T>(string text) where T : class
    {
        try { return JsonSerializer.Deserialize<T>(text, Strict); }
        catch (JsonException) { return null; }
    }
}
