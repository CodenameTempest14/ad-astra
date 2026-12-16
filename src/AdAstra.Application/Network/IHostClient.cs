namespace AdAstra.Application.Network;

/// <summary>Why a call to the host did not give an answer the lab PC can use.</summary>
public enum HostCallError
{
    /// <summary>No answer: cable, Wi-Fi, host app closed, wrong address. The lab PC keeps working offline (D-048).</summary>
    Unreachable,

    /// <summary>Something answered, but its certificate does not match the connection code (D-046). Never retried silently.</summary>
    WrongHost,

    /// <summary>The session token is missing, expired or not for this lab PC (D-047): sign in again.</summary>
    SignedOut,

    /// <summary>The host said no (closed assessment, limit reached, wrong password …); <see cref="HostCallResult{T}.Message"/> says why.</summary>
    Refused,
}

/// <summary>
/// The outcome of one call to the host: a response, or why there is none. <typeparamref name="T"/> must be an
/// <see cref="IHostResponse"/>, so a client method can only hand back a type the contract test (D-049) checks.
/// </summary>
public sealed record HostCallResult<T> where T : class, IHostResponse
{
    private HostCallResult(T? value, HostCallError? error, string? message, string? refusalCode)
    {
        Value = value;
        Error = error;
        Message = message;
        RefusalCode = refusalCode;
    }

    public T? Value { get; }
    public HostCallError? Error { get; }

    /// <summary>Plain-language reason for <see cref="HostCallError.Refused"/> (from the host); null otherwise.</summary>
    public string? Message { get; }

    /// <summary>
    /// The host's code word for <see cref="HostCallError.Refused"/> (<see cref="HostRefusalCodes"/>), which the lab PC acts on
    /// (s102: for example <c>PasswordChangeRequired</c> or <c>SubmissionLimitReached</c>); null otherwise, and null when the
    /// refusal came without the host's body.
    /// </summary>
    public string? RefusalCode { get; }

    public bool IsOk => Error is null;

    public static HostCallResult<T> Ok(T value) => new(value ?? throw new ArgumentNullException(nameof(value)), null, null, null);

    public static HostCallResult<T> Fail(HostCallError error, string? message = null, string? refusalCode = null) => new(null, error, message, refusalCode);
}

/// <summary>
/// The lab PC's way to the host (D-045..D-048). One instance talks to one host (address + connection code); the
/// HTTPS implementation pins the certificate (<c>PinnedHostHandler</c>). Every call except ping and sign-in carries
/// the session token. A call never throws for network trouble: it answers <see cref="HostCallError"/>.
/// </summary>
public interface IHostClient
{
    Task<HostCallResult<PingResponse>> PingAsync(CancellationToken cancellationToken);

    Task<HostCallResult<SignInResponse>> SignInAsync(SignInRequest request, CancellationToken cancellationToken);

    Task<HostCallResult<MyAssessmentsResponse>> MyAssessmentsAsync(string token, CancellationToken cancellationToken);

    Task<HostCallResult<AttemptResponse>> StartAttemptAsync(string token, StartAttemptRequest request, CancellationToken cancellationToken);

    Task<HostCallResult<DraftSavedResponse>> SaveDraftAsync(string token, SaveDraftRequest request, CancellationToken cancellationToken);

    Task<HostCallResult<SubmissionReceipt>> SubmitAsync(string token, SubmitRequest request, CancellationToken cancellationToken);

    Task<HostCallResult<ResultsResponse>> ResultsAsync(string token, long attemptId, CancellationToken cancellationToken);
}
