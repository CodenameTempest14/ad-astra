using System.Globalization;
using System.Text.Json;
using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Application.Network;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;

namespace AdAstra.Host;

/// <summary>The Application services the host serves to lab PCs. Each endpoint only translates HTTP to one service call.</summary>
public sealed record HostServices(NetworkSessionService Sessions, MyAssessmentsService MyAssessments, AttemptService Attempts);

/// <summary>
/// The student API (P6 plan step 5; s93: sign-in and sign-out; s94: my assessments; s95: start attempt; s96: save draft; s97: submit; s98: results). Every endpoint is a thin translation: read the
/// request, call ONE Application service (which holds every rule, D-047), write its answer. Rules of the translation:
/// <list type="bullet">
/// <item>Bodies are JSON with the web defaults (camelCase). Only <see cref="IHostResponse"/> types are written (D-049).</item>
/// <item>Every refusal is one <see cref="HostRefusal"/> with a fixed sentence per code, so no endpoint can put an
/// account detail, a typed value or an exception text into an answer (D-042). Every account reason is the same 401.</item>
/// <item>A body that cannot be read is 400 and one over its limit 413, before any service is called.</item>
/// <item>A call that needs a session reads <c>Authorization: Bearer</c> and <see cref="HostApi.LabPcHeader"/>; anything
/// missing or wrong is 401 <c>SignedOut</c> with <c>WWW-Authenticate: Bearer</c>.</item>
/// <item>No answer may be cached (<c>Cache-Control: no-store</c>): it can hold a token or a student's work.</item>
/// </list>
/// An unexpected exception is a 500 with an empty body (the empty builder adds no error page), never a stack trace.
/// </summary>
public static class HostEndpoints
{
    // The fixed sentences of each refusal: what a student reads on the lab PC.
    private static readonly HostRefusal SignInFailed = new(HostRefusalCodes.SignInFailed, "Sign-in failed. Check your username and password.");
    private static readonly HostRefusal PasswordChangeRequired = new(HostRefusalCodes.PasswordChangeRequired,
        "Your password was reset. Change it at the teacher's PC first, then sign in here.");
    private static readonly HostRefusal LabPcBlocked = new(HostRefusalCodes.LabPcBlocked, "This lab PC is blocked. Ask your teacher.");
    private static readonly HostRefusal InvalidLabPc = new(HostRefusalCodes.InvalidLabPc,
        "This lab PC's name cannot be used. Ask your teacher to check its setup.");
    private static readonly HostRefusal BadRequest = new(HostRefusalCodes.BadRequest, "The request could not be read.");
    private static readonly HostRefusal TooLarge = new(HostRefusalCodes.TooLarge, "The request is too large.");
    private static readonly HostRefusal SignedOut = new(HostRefusalCodes.SignedOut, "You are signed out. Sign in again.");
    private static readonly HostRefusal AssessmentNotFound = new(HostRefusalCodes.AssessmentNotFound, "This assessment is not available to you.");
    private static readonly HostRefusal NotOpenYet = new(HostRefusalCodes.NotOpenYet, "This assessment has not opened yet.");
    private static readonly HostRefusal AssessmentEnded = new(HostRefusalCodes.AssessmentEnded, "This assessment has ended.");
    private static readonly HostRefusal AttemptNotFound = new(HostRefusalCodes.AttemptNotFound, "This attempt is not available to you.");
    private static readonly HostRefusal CodeTooLong = new(HostRefusalCodes.CodeTooLong,
        string.Create(CultureInfo.InvariantCulture, $"Your code is too long: at most {QuestionRules.MaxCodeLength:N0} characters."));
    private static readonly HostRefusal SubmissionLimitReached = new(HostRefusalCodes.SubmissionLimitReached,
        "You have used all your submissions for this question.");
    private static readonly HostRefusal IdempotencyKeyReused = new(HostRefusalCodes.IdempotencyKeyReused,
        "This submission does not match the one sent before it. Submit again.");

    public static void Map(WebApplication app, HostServices services)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(services);

        // Cast to Delegate: a lambda taking only HttpContext would otherwise bind to RequestDelegate, which throws the
        // returned IResult away (analyzer ASP0016) and every answer would be an empty 200.
        app.MapPost(HostApi.SignIn, (Delegate)((HttpContext http) => SignInAsync(http, services)));
        app.MapPost(HostApi.SignOut, (Delegate)((HttpContext http) => SignOutAsync(http, services)));
        app.MapGet(HostApi.MyAssessments, (Delegate)((HttpContext http) => MyAssessmentsAsync(http, services)));
        app.MapPost(HostApi.Attempts, (Delegate)((HttpContext http) => StartAttemptAsync(http, services)));
        app.MapPut(HostApi.Drafts, (Delegate)((HttpContext http) => SaveDraftAsync(http, services)));
        app.MapPost(HostApi.Submissions, (Delegate)((HttpContext http) => SubmitAsync(http, services)));
        app.MapGet(HostApi.ResultsRoute, (Delegate)((HttpContext http) => ResultsAsync(http, services)));
    }

    /// <summary>
    /// s98: the student's permitted results for their own attempt. GET, no body. Session first; the id in the path is
    /// read only after it, and one that is not a whole number is the same 404 as an attempt that is not theirs (no route
    /// constraint, whose own 404 would answer before the session check and with another body).
    /// </summary>
    private static async Task<IResult> ResultsAsync(HttpContext http, HostServices services)
    {
        NoStore(http);
        var (token, labPc) = SessionOf(http.Request);
        var actor = await services.Sessions.AuthenticateAsync(token, labPc);
        if (actor is null) return NotSignedIn(http);

        if (!long.TryParse(http.Request.RouteValues["attemptId"] as string, NumberStyles.None, CultureInfo.InvariantCulture, out var attemptId))
            return Json(AttemptNotFound, StatusCodes.Status404NotFound);
        try
        {
            var result = await services.Attempts.ResultsAsync(actor, attemptId);
            return result.Error is null
                ? Json(result.Results!, StatusCodes.Status200OK)
                : Json(AttemptNotFound, StatusCodes.Status404NotFound);
        }
        catch (NotAuthorizedException)
        {
            return NotSignedIn(http);   // the account changed after the session check (see MyAssessmentsAsync)
        }
    }

    /// <summary>
    /// s97: hand in one question's code (D-048). POST, because each new key is a new submission; the same key again is
    /// safe and answers 200 with the FIRST receipt, so a lab PC retries until it has a 200 or a refusal. Session before
    /// body. 404 for anything that is not the student's own attempt or question (one answer); 409 when the attempt is
    /// over, the limit is used up, or the key was used for something else; 413 for code or body over its limit. A
    /// missing code or key (the empty key a missing field would read as) is 400: the service is not asked.
    /// </summary>
    private static async Task<IResult> SubmitAsync(HttpContext http, HostServices services)
    {
        NoStore(http);
        var (token, labPc) = SessionOf(http.Request);
        var actor = await services.Sessions.AuthenticateAsync(token, labPc);
        if (actor is null) return NotSignedIn(http);

        var (request, problem) = await ReadAsync<SubmitRequest>(http, HostApi.MaxSubmitBodyBytes);
        if (request is null) return problem!;
        if (request.Code is null || request.IdempotencyKey == Guid.Empty) return Json(BadRequest, StatusCodes.Status400BadRequest);
        try
        {
            var result = await services.Attempts.SubmitAsync(actor, request);
            return result.Error switch
            {
                null => Json(result.Receipt!, StatusCodes.Status200OK),
                SubmitError.Ended => Json(AssessmentEnded, StatusCodes.Status409Conflict),
                SubmitError.LimitReached => Json(SubmissionLimitReached, StatusCodes.Status409Conflict),
                SubmitError.KeyReused => Json(IdempotencyKeyReused, StatusCodes.Status409Conflict),
                SubmitError.CodeTooLong => Json(CodeTooLong, StatusCodes.Status413PayloadTooLarge),
                _ => Json(AttemptNotFound, StatusCodes.Status404NotFound),
            };
        }
        catch (NotAuthorizedException)
        {
            return NotSignedIn(http);   // the account changed after the session check (see MyAssessmentsAsync)
        }
    }

    /// <summary>
    /// s96: keep one question's code of the student's own attempt (autosave). PUT, because saving the same code twice
    /// leaves the same row. Session before body, like start attempt. 200 with the host's time; 404 for anything that
    /// is not the student's own attempt or question (one answer); 409 when the attempt is over; 413 for code over its
    /// limit (CodeTooLong) or a body over its limit (TooLarge).
    /// </summary>
    private static async Task<IResult> SaveDraftAsync(HttpContext http, HostServices services)
    {
        NoStore(http);
        var (token, labPc) = SessionOf(http.Request);
        var actor = await services.Sessions.AuthenticateAsync(token, labPc);
        if (actor is null) return NotSignedIn(http);

        var (request, problem) = await ReadAsync<SaveDraftRequest>(http, HostApi.MaxDraftBodyBytes);
        if (request is null) return problem!;
        if (request.Code is null) return Json(BadRequest, StatusCodes.Status400BadRequest);   // "code" missing or null
        try
        {
            var result = await services.Attempts.SaveDraftAsync(actor, request);
            return result.Error switch
            {
                null => Json(result.Saved!, StatusCodes.Status200OK),
                SaveDraftError.Ended => Json(AssessmentEnded, StatusCodes.Status409Conflict),
                SaveDraftError.CodeTooLong => Json(CodeTooLong, StatusCodes.Status413PayloadTooLarge),
                _ => Json(AttemptNotFound, StatusCodes.Status404NotFound),
            };
        }
        catch (NotAuthorizedException)
        {
            return NotSignedIn(http);   // the account changed after the session check (see MyAssessmentsAsync)
        }
    }

    /// <summary>
    /// s95: start or resume the student's attempt. The session is checked BEFORE the body is read, so a caller without one
    /// learns nothing about what the body would have done. 200 for a new and a resumed attempt alike (the call is safe to
    /// repeat); 404 for anything not given to this student; 409 for a window that is not open.
    /// </summary>
    private static async Task<IResult> StartAttemptAsync(HttpContext http, HostServices services)
    {
        NoStore(http);
        var (token, labPc) = SessionOf(http.Request);
        var actor = await services.Sessions.AuthenticateAsync(token, labPc);
        if (actor is null) return NotSignedIn(http);

        var (request, problem) = await ReadAsync<StartAttemptRequest>(http, HostApi.MaxStartAttemptBodyBytes);
        if (request is null) return problem!;
        try
        {
            var result = await services.Attempts.StartAsync(actor, request.AssessmentId);
            return result.Error switch
            {
                null => Json(result.Attempt!, StatusCodes.Status200OK),
                StartAttemptError.NotOpenYet => Json(NotOpenYet, StatusCodes.Status409Conflict),
                StartAttemptError.Ended => Json(AssessmentEnded, StatusCodes.Status409Conflict),
                _ => Json(AssessmentNotFound, StatusCodes.Status404NotFound),
            };
        }
        catch (NotAuthorizedException)
        {
            return NotSignedIn(http);   // the account changed after the session check (see MyAssessmentsAsync)
        }
    }

    private static async Task<IResult> MyAssessmentsAsync(HttpContext http, HostServices services)
    {
        NoStore(http);
        var (token, labPc) = SessionOf(http.Request);
        var actor = await services.Sessions.AuthenticateAsync(token, labPc);
        if (actor is null) return NotSignedIn(http);
        try
        {
            return Json(await services.MyAssessments.ListAsync(actor), StatusCodes.Status200OK);
        }
        catch (NotAuthorizedException)
        {
            // The account changed between the session check and the service's own (deactivated in that instant):
            // the same answer as a session that no longer counts, so the lab PC asks the student to sign in again.
            return NotSignedIn(http);
        }
    }

    private static async Task<IResult> SignInAsync(HttpContext http, HostServices services)
    {
        NoStore(http);
        var (request, problem) = await ReadAsync<SignInRequest>(http, HostApi.MaxSignInBodyBytes);
        if (request is null) return problem!;

        var result = await services.Sessions.SignInAsync(request);
        return result.Error switch
        {
            null => Json(new SignInResponse(result.Token!, result.User!.DisplayName, result.ExpiresUtc!.Value), StatusCodes.Status200OK),
            NetworkSignInError.PasswordChangeRequired => Json(PasswordChangeRequired, StatusCodes.Status403Forbidden),
            NetworkSignInError.LabPcBlocked => Json(LabPcBlocked, StatusCodes.Status403Forbidden),
            NetworkSignInError.InvalidLabPc => Json(InvalidLabPc, StatusCodes.Status400BadRequest),
            _ => Json(SignInFailed, StatusCodes.Status401Unauthorized),
        };
    }

    private static async Task<IResult> SignOutAsync(HttpContext http, HostServices services)
    {
        NoStore(http);
        var (token, labPc) = SessionOf(http.Request);
        if (!await services.Sessions.SignOutAsync(token, labPc)) return NotSignedIn(http);
        return Results.NoContent();
    }

    /// <summary>
    /// The token and lab PC name a request carries, or nulls. Only <c>Authorization: Bearer &lt;token&gt;</c> counts (the
    /// scheme in any letter case, RFC 9110), and each header must be sent exactly once.
    /// </summary>
    internal static (string? Token, string? LabPc) SessionOf(HttpRequest request)
    {
        string? token = null;
        var authorization = request.Headers.Authorization;
        if (authorization.Count == 1 && authorization[0] is { } value && value.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            token = value["Bearer ".Length..].Trim();
        var labPc = request.Headers[HostApi.LabPcHeader];
        return (string.IsNullOrEmpty(token) ? null : token, labPc.Count == 1 ? labPc[0] : null);
    }

    private static IResult NotSignedIn(HttpContext http)
    {
        http.Response.Headers.WWWAuthenticate = "Bearer";
        return Json(SignedOut, StatusCodes.Status401Unauthorized);
    }

    /// <summary>Reads a JSON body of at most <paramref name="maxBytes"/>; on failure the refusal to send instead.</summary>
    private static async Task<(T? Value, IResult? Problem)> ReadAsync<T>(HttpContext http, int maxBytes) where T : class
    {
        // Kestrel's own limit, so it holds for a body with a Content-Length and for a chunked one alike (both tested).
        // Read-only only once the body has been read, which nothing does before an endpoint.
        var limit = http.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (limit is not { IsReadOnly: false }) return (null, Json(BadRequest, StatusCodes.Status400BadRequest));
        limit.MaxRequestBodySize = maxBytes;

        try
        {
            var value = await http.Request.ReadFromJsonAsync<T>(JsonSerializerOptions.Web, http.RequestAborted);
            return value is null ? (null, Json(BadRequest, StatusCodes.Status400BadRequest)) : (value, null);
        }
        catch (BadHttpRequestException e) when (e.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return (null, Json(TooLarge, StatusCodes.Status413PayloadTooLarge));
        }
        catch (Exception e) when (e is JsonException or BadHttpRequestException or InvalidOperationException)
        {
            // Not JSON, the wrong shape, not sent as JSON, or cut short. The exception text is never sent back.
            return (null, Json(BadRequest, StatusCodes.Status400BadRequest));
        }
    }

    private static void NoStore(HttpContext http) => http.Response.Headers.CacheControl = "no-store";

    private static IResult Json<T>(T body, int status) where T : IHostResponse =>
        Results.Json(body, JsonSerializerOptions.Web, contentType: null, statusCode: status);
}
