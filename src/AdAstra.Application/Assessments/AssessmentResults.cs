using AdAstra.Domain;

namespace AdAstra.Application.Assessments;

/// <summary>
/// The fields a teacher sets on an assessment (F-TCH-08 mode, F-TCH-11 / D-044 attempts and penalty, F-TCH-13 feedback).
/// <see cref="MaxSubmissions"/> null means unlimited; <see cref="PenaltyPercent"/> is taken off per submission after the first.
/// </summary>
public sealed record AssessmentInput(
    string Title,
    string Instructions,
    AssessmentMode Mode,
    int? MaxSubmissions,
    decimal PenaltyPercent,
    FeedbackRelease FeedbackRelease,
    int? MaxRunsPerQuestion = null);

/// <summary>Which field (or part) a message belongs to, so the screen can put it in the right place.</summary>
public enum AssessmentField { Title, Instructions, Mode, MaxSubmissions, Penalty, FeedbackRelease, MaxRuns, Points, Questions, Schedule, Window, TimeLimit, Accommodation, ExtraTime }

/// <summary>One message, written for the teacher. <see cref="QuestionId"/> names the bank question a publish problem is about;
/// <see cref="SectionId"/> the class a schedule problem is about (F-TCH-09); <see cref="StudentUserId"/> the student an
/// accommodation problem is about (F-TCH-10).</summary>
public sealed record AssessmentProblem(AssessmentField Field, string Message, long? QuestionId = null, long? SectionId = null, long? StudentUserId = null);

/// <summary>
/// F-TCH-09: one class an assessment is given to. Every time is optional: no <see cref="OpensUtc"/> = open at once, no
/// <see cref="ClosesUtc"/> = never closes, no <see cref="TimeLimitMinutes"/> = untimed. Times are UTC; the screen converts.
/// </summary>
public sealed record ScheduleEntry(long SectionId, DateTime? OpensUtc, DateTime? ClosesUtc, int? TimeLimitMinutes);

/// <summary>A scheduled class as the editor shows it: the entry plus the names that make the class recognisable.</summary>
public sealed record ScheduleView(
    long SectionId,
    string SubjectCode,
    string SectionName,
    string TermName,
    TermStatus TermStatus,
    DateTime? OpensUtc,
    DateTime? ClosesUtc,
    int? TimeLimitMinutes);

/// <summary>
/// F-TCH-10: one student's accommodation on one assessment. <see cref="ExtraMinutes"/> (0 = none) lengthens the class's time
/// limit and, unless the student has an own closing time, moves the class's closing time; <see cref="OpensUtc"/> and
/// <see cref="ClosesUtc"/>, when set, replace the class's opening or closing time for this student. Times are UTC.
/// </summary>
public sealed record AccommodationEntry(long StudentUserId, int ExtraMinutes, DateTime? OpensUtc, DateTime? ClosesUtc);

/// <summary>An accommodation as the editor shows it. <see cref="InClass"/> is false when the student is no longer in a class the
/// assessment is given to (the row is kept until the teacher removes it).</summary>
public sealed record AccommodationView(long StudentUserId, string Username, string DisplayName, int ExtraMinutes, DateTime? OpensUtc, DateTime? ClosesUtc, bool InClass);

/// <summary>A student who may be given an accommodation: enrolled in at least one class the assessment is given to.</summary>
public sealed record AccommodationStudent(long StudentUserId, string Username, string DisplayName);

/// <summary>What the accommodations part of the editor needs: the current rows and the students who can be added.</summary>
public sealed record AccommodationsView(IReadOnlyList<AccommodationView> Accommodations, IReadOnlyList<AccommodationStudent> Students);

public enum AssessmentError
{
    /// <summary>A field or the draft as a whole is not acceptable; <see cref="AssessmentResult.Problems"/> says what.</summary>
    Invalid,

    /// <summary>No such assessment, question or row, or it is another teacher's (the answer is the same, so ids don't leak).</summary>
    NotFound,

    /// <summary>The assessment is published (or closed): it never changes again (D-044).</summary>
    NotDraft,

    /// <summary>The question is already in this assessment.</summary>
    AlreadyAdded,

    /// <summary>The assessment already holds <see cref="AssessmentRules.MaxQuestions"/> questions.</summary>
    TooMany,

    /// <summary>The assessment is closed: its schedule no longer changes (a published one's still may, F-TCH-09).</summary>
    Closed,
}

/// <summary>How a change ended. A refusal changes nothing and writes no audit row.</summary>
public sealed record AssessmentResult(AssessmentError? Error, long? Id, IReadOnlyList<AssessmentProblem> Problems)
{
    public static AssessmentResult Ok(long id) => new(null, id, []);

    public static AssessmentResult Refused(AssessmentError error) => new(error, null, []);

    public static AssessmentResult Invalid(IReadOnlyList<AssessmentProblem> problems) => new(AssessmentError.Invalid, null, problems);

    public bool Succeeded => Error is null;
}

/// <summary>
/// A question inside an assessment as the teacher's editor shows it. While the assessment is a draft the words come from the
/// live bank question; once published they come from the frozen copy (<see cref="IsFrozen"/>), never from the bank.
/// </summary>
public sealed record AssessmentQuestionView(
    long Id,
    long QuestionId,
    int Position,
    decimal Points,
    string Title,
    string Language,
    bool IsReady,
    int TestCount,
    bool IsFrozen);

public sealed record AssessmentView(
    long Id,
    string Title,
    string Instructions,
    AssessmentMode Mode,
    AssessmentStatus Status,
    int? MaxSubmissions,
    decimal PenaltyPercent,
    FeedbackRelease FeedbackRelease,
    IReadOnlyList<AssessmentQuestionView> Questions,
    decimal TotalPoints,
    DateTime CreatedUtc,
    DateTime UpdatedUtc,
    DateTime? PublishedUtc,
    int? MaxRunsPerQuestion = null);

/// <summary>A row of the teacher's assessment list. <paramref name="Languages"/>: the toolchain ids of its questions, each once, in
/// the order of <see cref="QuestionRules.Languages"/>; a draft reads the live bank questions, a published one its frozen copy (D-044).</summary>
public sealed record AssessmentSummary(
    long Id,
    string Title,
    AssessmentMode Mode,
    AssessmentStatus Status,
    int QuestionCount,
    decimal TotalPoints,
    DateTime UpdatedUtc,
    DateTime? PublishedUtc,
    IReadOnlyList<string> Languages);

/// <summary>The limits an assessment must keep (s68 decisions).</summary>
public static class AssessmentRules
{
    public const int MaxTitleLength = 200;
    public const int MaxInstructionsLength = 20_000;
    public const int MaxQuestions = 100;
    public const int MaxSubmissionsLimit = 100;
    public const int MaxRunsLimit = 500;
    public const decimal MaxPoints = 1000m;

    /// <summary>The longest time limit: one day (F-TCH-09, s79 decision).</summary>
    public const int MaxTimeLimitMinutes = 1440;

    /// <summary>F-TCH-10: the most extra minutes one student may be given (one day).</summary>
    public const int MaxExtraMinutes = 1440;
}
