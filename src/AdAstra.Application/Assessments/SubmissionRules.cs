using AdAstra.Domain;

namespace AdAstra.Application.Assessments;

/// <summary>
/// May the student submit again? <see cref="SubmissionNumber"/> is the number the next submission would have (1 = first);
/// <see cref="Remaining"/> is how many are left AFTER it (null = no limit); <see cref="Message"/> is empty when allowed.
/// </summary>
public readonly record struct SubmissionDecision(bool Allowed, int SubmissionNumber, int? Remaining, string Message);

/// <summary>
/// Attempt limit and penalty (F-TCH-11, D-044), as pure rules. Nothing here reads the database: the student path (P07) feeds in
/// how many submissions a student has made and gets one answer, the same one every screen shows.
/// Penalty reading (s78): a percentage OF THE SCORE for each submission after the first, never below 0.
/// </summary>
public static class SubmissionRules
{
    /// <summary>Decides the next submission. <paramref name="maxSubmissions"/> null = unlimited; the service never stores 0 or less.</summary>
    public static SubmissionDecision CheckNext(int? maxSubmissions, int submissionsMade)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(submissionsMade);
        if (maxSubmissions is null) return new(true, submissionsMade + 1, null, "");

        ArgumentOutOfRangeException.ThrowIfLessThan(maxSubmissions.Value, 1);
        var max = maxSubmissions.Value;
        if (submissionsMade >= max)
            return new(false, submissionsMade + 1, 0, $"You have used all {max} submission{(max == 1 ? "" : "s")} for this question.");
        return new(true, submissionsMade + 1, max - (submissionsMade + 1), "");
    }

    /// <summary>What a submission keeps of its score: 1 for the first, then 1 - percent/100 less for each later one, never below 0.</summary>
    public static decimal ScoreFactor(decimal penaltyPercent, int submissionNumber)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(penaltyPercent, 0m);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(penaltyPercent, 100m);
        ArgumentOutOfRangeException.ThrowIfLessThan(submissionNumber, 1);
        return Math.Max(0m, 1m - (submissionNumber - 1) * penaltyPercent / 100m);
    }

    /// <summary>The score after the penalty. Not rounded: the report decides how to show it.</summary>
    public static decimal ApplyPenalty(decimal score, decimal penaltyPercent, int submissionNumber) =>
        score * ScoreFactor(penaltyPercent, submissionNumber);
}

/// <summary>When a student may see the per-test feedback of a submission (F-TCH-13).</summary>
public static class FeedbackRules
{
    /// <summary>
    /// <paramref name="assessmentClosed"/> comes from the caller (status Closed now; the window's end once F07 exists).
    /// An unknown value shows nothing: failing closed is the safe side for feedback.
    /// </summary>
    public static bool MayShow(FeedbackRelease release, bool assessmentClosed) => release switch
    {
        FeedbackRelease.Immediately => true,
        FeedbackRelease.AfterClose => assessmentClosed,
        _ => false,
    };
}
