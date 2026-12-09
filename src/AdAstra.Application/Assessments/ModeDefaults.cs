using AdAstra.Domain;

namespace AdAstra.Application.Assessments;

/// <summary>P05-F06: what a mode SUGGESTS for the submission rules. Only the editor uses it; the service forces nothing (owner, s80).</summary>
public sealed record ModeDefaults(decimal? MaxSubmissions, decimal PenaltyPercent, FeedbackRelease FeedbackRelease)
{
    public static ModeDefaults For(AssessmentMode mode) => mode == AssessmentMode.Exam ? new(3m, 0m, FeedbackRelease.AfterClose) : new(null, 0m, FeedbackRelease.Immediately);
}
