using AdAstra.Domain;

namespace AdAstra.Application.Assessments;

/// <summary>One question as a student would meet it: the statement as safe HTML, the starter code, the visible tests and the NUMBER of hidden ones.</summary>
public sealed record PreviewQuestion(
    int Position,
    decimal Points,
    string Title,
    string Language,
    string StatementHtml,
    string StarterCode,
    StudentTestView Tests);

/// <summary>An assessment as a student would see it (F-TCH-14). Holds nothing a student may not see: no reference solution, no hidden test content.</summary>
public sealed record AssessmentPreview(
    long Id,
    string Title,
    string Instructions,
    AssessmentMode Mode,
    AssessmentStatus Status,
    int? MaxSubmissions,
    decimal PenaltyPercent,
    FeedbackRelease FeedbackRelease,
    decimal TotalPoints,
    IReadOnlyList<PreviewQuestion> Questions,
    int? MaxRunsPerQuestion = null);
