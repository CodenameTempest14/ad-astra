using AdAstra.Application.Assessments;
using AdAstra.Domain;

namespace AdAstra.Application.Network;

// The messages between the host (teacher's PC) and a lab PC (D-045..D-049). Plain records, sent as JSON over the
// pinned HTTPS link. Times are UTC (D-030); the lab PC's own clock is never trusted for a deadline.
//
// D-049: every body the host SENDS implements IHostResponse. The hidden-data contract test
// (HostContractShapeTests, HiddenDataContractTests) finds them all by reflection: a response may only hold plain
// values and other contract records, never a domain entity, a teacher's view or a reference solution, and each one
// is filled from a database full of hidden-test sentinels and checked for leaks. A new response type that is not
// added to those tests makes them fail.

/// <summary>Marker for a body the host sends to a lab PC. Only these may travel back (D-049).</summary>
public interface IHostResponse;

/// <summary>
/// The host's addresses and headers, shared by the host and the lab client so neither spells them on its own.
/// Every call except ping and sign-in sends <c>Authorization: Bearer &lt;token&gt;</c> and <see cref="LabPcHeader"/>.
/// </summary>
public static class HostApi
{
    public const string Ping = "/api/ping";
    public const string SignIn = "/api/sign-in";
    public const string SignOut = "/api/sign-out";
    public const string MyAssessments = "/api/my-assessments";
    /// <summary>POST a <see cref="StartAttemptRequest"/>: starts the student's attempt, or resumes it (s95).</summary>
    public const string Attempts = "/api/attempts";
    /// <summary>PUT a <see cref="SaveDraftRequest"/>: keeps (overwrites) one question's code of the student's attempt (s96).</summary>
    public const string Drafts = "/api/drafts";
    /// <summary>POST a <see cref="SubmitRequest"/>: hands in one question's code; the same key again returns the first receipt (s97, D-048).</summary>
    public const string Submissions = "/api/submissions";
    /// <summary>GET: the student's permitted results for their own attempt (s98). The route template, for the host.</summary>
    public const string ResultsRoute = "/api/attempts/{attemptId}/results";

    /// <summary>The results address of one attempt, for the lab client.</summary>
    public static string Results(long attemptId) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"/api/attempts/{attemptId}/results");

    /// <summary>The lab PC's name (<see cref="LabPcName"/>) on every call that carries a token; the session is bound to it.</summary>
    public const string LabPcHeader = "X-AdAstra-Lab-Pc";

    /// <summary>A sign-in body larger than this is refused unread (413): a name and a password need far less.</summary>
    public const int MaxSignInBodyBytes = 4096;

    /// <summary>A start-attempt body larger than this is refused unread (413): it holds one number.</summary>
    public const int MaxStartAttemptBodyBytes = 1024;

    /// <summary>
    /// A draft body larger than this is refused unread (413). Room for a program of the full
    /// <see cref="QuestionRules.MaxCodeLength"/> even if every character travels as a six-byte JSON escape
    /// (<c>\u0001</c>), plus the other fields: the code's own limit is then checked by the service (CodeTooLong).
    /// </summary>
    public const int MaxDraftBodyBytes = 6 * QuestionRules.MaxCodeLength + 4096;

    /// <summary>A submission body larger than this is refused unread (413): the draft's room, for the same code.</summary>
    public const int MaxSubmitBodyBytes = MaxDraftBodyBytes;
}

/// <summary>The code words of <see cref="HostRefusal"/>. A lab PC acts on the code; the message is for the student.</summary>
public static class HostRefusalCodes
{
    /// <summary>401. Every account reason alike: wrong username or password, locked, deactivated, not a student (D-042).</summary>
    public const string SignInFailed = "SignInFailed";
    /// <summary>403. The right password, but it was reset: change it at the teacher's PC (s92 decision 12).</summary>
    public const string PasswordChangeRequired = "PasswordChangeRequired";
    /// <summary>403. An administrator blocked this lab PC.</summary>
    public const string LabPcBlocked = "LabPcBlocked";
    /// <summary>400. The lab PC sent a name that breaks <see cref="LabPcName"/>.</summary>
    public const string InvalidLabPc = "InvalidLabPc";
    /// <summary>400. The body is not the JSON the endpoint expects.</summary>
    public const string BadRequest = "BadRequest";
    /// <summary>413. The body is larger than the endpoint accepts.</summary>
    public const string TooLarge = "TooLarge";
    /// <summary>401. No session: the token is missing, unknown, ended, expired or from another lab PC (D-047). Sign in again.</summary>
    public const string SignedOut = "SignedOut";
    /// <summary>404. The assessment is not given to this student (unknown, draft, another class: one answer for all).</summary>
    public const string AssessmentNotFound = "AssessmentNotFound";
    /// <summary>409. Given to the student, but their own window has not opened yet.</summary>
    public const string NotOpenYet = "NotOpenYet";
    /// <summary>409. The window has ended, the assessment was closed, or the attempt is over.</summary>
    public const string AssessmentEnded = "AssessmentEnded";
    /// <summary>404. Not the student's own attempt (unknown, another student's, no longer given to them) or no such question in it.</summary>
    public const string AttemptNotFound = "AttemptNotFound";
    /// <summary>413. The code is longer than <see cref="QuestionRules.MaxCodeLength"/> characters.</summary>
    public const string CodeTooLong = "CodeTooLong";
    /// <summary>409. Every submission the assessment allows for this question has been made.</summary>
    public const string SubmissionLimitReached = "SubmissionLimitReached";
    /// <summary>409. The idempotency key was used in this attempt for another question or other code: send it with a new key.</summary>
    public const string IdempotencyKeyReused = "IdempotencyKeyReused";
}

// ---- requests (lab PC → host) --------------------------------------------------------------------------------

/// <summary>A student signs in through the host with their own account (D-047). The lab PC stores no password.</summary>
/// <param name="LabPcName">The lab PC's registered name; the session is bound to it.</param>
public sealed record SignInRequest(string UserName, string Password, string LabPcName);

/// <summary>Start (or resume) the student's attempt at an assessment. The host records the start time.</summary>
public sealed record StartAttemptRequest(long AssessmentId);

/// <summary>Keep the code of one question on the host as a draft (autosave).</summary>
public sealed record SaveDraftRequest(long AttemptId, int QuestionPosition, string Code);

/// <summary>Hand in one question's code. The same <paramref name="IdempotencyKey"/> sent again returns the first receipt (D-048).</summary>
public sealed record SubmitRequest(long AttemptId, int QuestionPosition, string Code, Guid IdempotencyKey);

// ---- responses (host → lab PC) --------------------------------------------------------------------------------

/// <summary>Answer of <c>GET /api/ping</c>: lets a lab PC check it reached an Ad Astra host.</summary>
public sealed record PingResponse(string Service) : IHostResponse;

/// <summary>
/// Why the host said no: a code word from <see cref="HostRefusalCodes"/> and a plain sentence for the student. Every
/// refusal of every endpoint is this one body, so it never carries more than the code allows (D-042, D-049).
/// </summary>
public sealed record HostRefusal(string Code, string Message) : IHostResponse;

/// <summary>A signed-in session. The token is opaque and random; the host keeps only its hash (D-047).</summary>
public sealed record SignInResponse(string Token, string DisplayName, DateTime ExpiresUtc) : IHostResponse;

/// <summary>The assessments given to the student's classes that they may see now.</summary>
public sealed record MyAssessmentsResponse(IReadOnlyList<StudentAssessmentSummary> Assessments) : IHostResponse;

/// <summary>One line of <see cref="MyAssessmentsResponse"/>: the student's own window (accommodations applied by the host).</summary>
public sealed record StudentAssessmentSummary(
    long AssessmentId,
    string Title,
    AssessmentMode Mode,
    DateTime? OpensUtc,
    DateTime? ClosesUtc,
    int? TimeLimitMinutes);

/// <summary>An attempt as the student works on it. Built only by <see cref="StudentProjection"/>.</summary>
/// <param name="DeadlineUtc">From the host-recorded start, the time limit and the window; null = no deadline.</param>
/// <param name="DraftKey">This attempt's draft key, 32 bytes as base64url (s103). The lab PC keeps it only in memory and
/// encrypts its local drafts with it; only the attempt's own student ever receives it.</param>
public sealed record AttemptResponse(
    long AttemptId,
    long AssessmentId,
    string Title,
    string Instructions,
    AssessmentMode Mode,
    DateTime StartedUtc,
    DateTime? DeadlineUtc,
    int? MaxSubmissions,
    int? MaxRunsPerQuestion,
    IReadOnlyList<AttemptQuestion> Questions,
    string DraftKey) : IHostResponse;

/// <summary>One question of an attempt: statement as safe HTML, starter code, visible tests and only the NUMBER of hidden ones.</summary>
public sealed record AttemptQuestion(
    int Position,
    decimal Points,
    string Title,
    string Language,
    string StatementHtml,
    string StarterCode,
    StudentTestView Tests);

/// <summary>The host kept the draft.</summary>
public sealed record DraftSavedResponse(DateTime SavedUtc) : IHostResponse;

/// <summary>The host received a submission; grading happens on the host, later (queue).</summary>
public sealed record SubmissionReceipt(long SubmissionId, int SubmissionNumber, DateTime ReceivedUtc) : IHostResponse;

/// <summary>What the student may see of their marks now (feedback rules applied by the host, s98).</summary>
/// <param name="FeedbackReleased">The assessment's feedback rule lets the student see scores and hidden pass counts now.</param>
public sealed record ResultsResponse(long AttemptId, bool FeedbackReleased, IReadOnlyList<QuestionResult> Questions) : IHostResponse;

/// <summary>
/// One question's result, from its LATEST graded submission. Hidden tests are only counted, never shown: no input, no
/// expected output, no program output. <paramref name="Score"/> and <paramref name="HiddenPassed"/> are null while the
/// feedback is not released, and when nothing is graded yet.
/// </summary>
/// <param name="SubmissionNumber">The number of the graded submission shown; null = none of this question is graded yet.</param>
public sealed record QuestionResult(
    int Position,
    decimal Points,
    int? SubmissionNumber,
    decimal? Score,
    int VisiblePassed,
    int VisibleTotal,
    int? HiddenPassed,
    int HiddenTotal);
