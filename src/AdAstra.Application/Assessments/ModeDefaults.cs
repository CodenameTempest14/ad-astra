using AdAstra.Domain;

namespace AdAstra.Application.Assessments;

/// <summary>P05-F06: what a mode SUGGESTS for the submission rules. Only the editor uses it; the service forces nothing (owner, s80).
/// <see cref="For"/> gives the BUILT-IN suggestion, used when an administrator has set nothing (P05-F12, <see cref="AssessmentDefaults"/>).</summary>
public sealed record ModeDefaults(decimal? MaxSubmissions, decimal PenaltyPercent, FeedbackRelease FeedbackRelease)
{
    public static ModeDefaults For(AssessmentMode mode) => mode == AssessmentMode.Exam ? new(3m, 0m, FeedbackRelease.AfterClose) : new(null, 0m, FeedbackRelease.Immediately);
}

/// <summary>Which default rule a <see cref="DefaultsProblem"/> is about.</summary>
public enum DefaultsField
{
    Submissions,
    Penalty,
    FeedbackRelease,
}

/// <summary>Why one mode's default was refused, in words for the person who typed it.</summary>
public sealed record DefaultsProblem(AssessmentMode Mode, DefaultsField Field, string Message);

/// <summary>
/// P05-F12 (F-ADM-12): the suggestion of every mode, as an administrator set it in System settings (built-in values where nothing
/// is set). The editor fills a new draft with <see cref="Assignment"/>'s values and suggests a mode's values when the teacher picks
/// it; nothing here is forced on an assessment (s80). Run limit per question is not a default (owner, s81: no mode suggests one).
/// </summary>
public sealed record AssessmentDefaults(ModeDefaults Practice, ModeDefaults Assignment, ModeDefaults Exam)
{
    public static readonly AssessmentDefaults BuiltIn = new(
        ModeDefaults.For(AssessmentMode.Practice), ModeDefaults.For(AssessmentMode.Assignment), ModeDefaults.For(AssessmentMode.Exam));

    public static readonly IReadOnlyList<AssessmentMode> Modes = [AssessmentMode.Practice, AssessmentMode.Assignment, AssessmentMode.Exam];

    public ModeDefaults For(AssessmentMode mode) => mode switch
    {
        AssessmentMode.Practice => Practice,
        AssessmentMode.Exam => Exam,
        _ => Assignment,
    };

    public AssessmentDefaults With(AssessmentMode mode, ModeDefaults value) => mode switch
    {
        AssessmentMode.Practice => this with { Practice = value },
        AssessmentMode.Exam => this with { Exam = value },
        _ => this with { Assignment = value },
    };

    /// <summary>Every rule an assessment itself would refuse (AssessmentService), per mode; empty = all fine.</summary>
    public IReadOnlyList<DefaultsProblem> Check()
    {
        var problems = new List<DefaultsProblem>();
        foreach (var mode in Modes)
        {
            var d = For(mode);
            if (d.MaxSubmissions is { } max && (max < 1 || max > AssessmentRules.MaxSubmissionsLimit || max != decimal.Truncate(max)))
                problems.Add(new(mode, DefaultsField.Submissions, $"Allow a whole number from 1 to {AssessmentRules.MaxSubmissionsLimit} submissions, or leave it unlimited."));

            if (d.PenaltyPercent is < 0 or > 100)
                problems.Add(new(mode, DefaultsField.Penalty, "The penalty must be from 0 to 100 percent."));
            else if (d.PenaltyPercent > 0 && d.MaxSubmissions == 1)
                problems.Add(new(mode, DefaultsField.Penalty, "A penalty needs more than one submission allowed; set it to 0 or allow more submissions."));

            if (!Enum.IsDefined(d.FeedbackRelease))
                problems.Add(new(mode, DefaultsField.FeedbackRelease, "Choose when students see their feedback: immediately, after the assessment closes, or never."));
        }
        return problems;
    }
}
