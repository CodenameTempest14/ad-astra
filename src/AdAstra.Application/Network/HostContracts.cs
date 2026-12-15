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
    IReadOnlyList<AttemptQuestion> Questions) : IHostResponse;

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

/// <summary>What the student may see of their marks now (feedback rules applied by the host, P07).</summary>
public sealed record ResultsResponse(long AttemptId, IReadOnlyList<QuestionResult> Questions) : IHostResponse;

/// <summary>
/// One question's result. Hidden tests are only counted, never shown: no input, no expected output, no program output.
/// <paramref name="Score"/> and <paramref name="HiddenPassed"/> are null while the feedback is not released.
/// </summary>
public sealed record QuestionResult(
    int Position,
    decimal Points,
    decimal? Score,
    int VisiblePassed,
    int VisibleTotal,
    int? HiddenPassed,
    int HiddenTotal);
