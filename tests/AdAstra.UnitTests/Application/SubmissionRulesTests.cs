using AdAstra.Application.Assessments;
using AdAstra.Domain;
using Xunit;

namespace AdAstra.UnitTests.Application;

/// <summary>
/// P05-F09 (attempt limits and penalty, D-044) and P05-F10 (feedback release). Pure rules, so the student path (P07) and the
/// teacher's screens get one answer. Penalty reading (s78 decision): a percentage OF THE SCORE for each submission after the
/// first, so the factor is 1 - (n - 1) x percent / 100, never below 0.
/// </summary>
[Trait("Category", "Fast")]
public sealed class SubmissionRulesTests
{
    // ---- acceptance tests (written first) -----------------------------------------------------------------------

    [Fact]
    public void A_student_gets_three_submissions_each_extra_one_costs_ten_percent_and_the_fourth_is_refused()
    {
        // Teacher sets: 3 submissions, 10 % per extra one. The student solves 60 of 100 points every time.
        var scores = new List<decimal>();
        var made = 0;
        while (SubmissionRules.CheckNext(3, made) is { Allowed: true } next)
        {
            scores.Add(SubmissionRules.ApplyPenalty(60m, 10m, next.SubmissionNumber));
            made++;
        }

        Assert.Equal(new[] { 60m, 54m, 48m }, scores);
        var refused = SubmissionRules.CheckNext(3, 3);
        Assert.False(refused.Allowed);
        Assert.Equal("You have used all 3 submissions for this question.", refused.Message);
    }

    [Fact]
    public void Feedback_follows_the_teachers_choice_open_assessment_versus_closed_one()
    {
        Assert.True(FeedbackRules.MayShow(FeedbackRelease.Immediately, assessmentClosed: false));
        Assert.False(FeedbackRules.MayShow(FeedbackRelease.AfterClose, assessmentClosed: false));
        Assert.True(FeedbackRules.MayShow(FeedbackRelease.AfterClose, assessmentClosed: true));
        Assert.False(FeedbackRules.MayShow(FeedbackRelease.Never, assessmentClosed: false));
        Assert.False(FeedbackRules.MayShow(FeedbackRelease.Never, assessmentClosed: true));
    }

    // ---- attempt limit -------------------------------------------------------------------------------------------

    [Fact]
    public void No_limit_means_every_submission_is_allowed_and_counts_up()
    {
        var d = SubmissionRules.CheckNext(null, 250);
        Assert.Equal((true, 251, (int?)null, ""), (d.Allowed, d.SubmissionNumber, d.Remaining, d.Message));
    }

    [Theory]
    [InlineData(3, 0, true, 1, 2)]
    [InlineData(3, 1, true, 2, 1)]
    [InlineData(3, 2, true, 3, 0)]
    [InlineData(1, 0, true, 1, 0)]
    public void The_last_allowed_submission_is_the_limit_itself(int max, int made, bool allowed, int number, int remaining)
    {
        var d = SubmissionRules.CheckNext(max, made);
        Assert.Equal((allowed, number, (int?)remaining), (d.Allowed, d.SubmissionNumber, d.Remaining));
    }

    [Theory]
    [InlineData(3, 3)]
    [InlineData(3, 10)]
    [InlineData(1, 1)]
    public void At_or_over_the_limit_is_refused_with_no_remaining_and_a_message(int max, int made)
    {
        var d = SubmissionRules.CheckNext(max, made);
        Assert.False(d.Allowed);
        Assert.Equal((int?)0, d.Remaining);
        Assert.Equal($"You have used all {max} submission{(max == 1 ? "" : "s")} for this question.", d.Message);
    }

    [Fact]
    public void A_negative_count_is_a_programming_error_not_a_free_pass() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => SubmissionRules.CheckNext(3, -1));

    [Fact]
    public void A_limit_below_one_is_a_programming_error_the_service_never_stores_one() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => SubmissionRules.CheckNext(0, 0));

    // ---- penalty -------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(10, 1, 1.0)]
    [InlineData(10, 2, 0.9)]
    [InlineData(10, 5, 0.6)]
    [InlineData(10, 11, 0.0)]
    [InlineData(10, 40, 0.0)]      // never below zero
    [InlineData(0, 7, 1.0)]        // no penalty set
    [InlineData(100, 2, 0.0)]
    [InlineData(2.5, 3, 0.95)]
    public void The_factor_drops_by_the_percentage_for_each_submission_after_the_first(double percent, int number, double expected) =>
        Assert.Equal((decimal)expected, SubmissionRules.ScoreFactor((decimal)percent, number));

    [Fact]
    public void The_penalty_is_taken_from_the_score_earned_not_from_the_maximum() =>
        Assert.Equal(40m, SubmissionRules.ApplyPenalty(50m, 20m, 2));

    [Fact]
    public void A_zero_score_stays_zero_and_a_penalty_never_makes_it_negative()
    {
        Assert.Equal(0m, SubmissionRules.ApplyPenalty(0m, 10m, 3));
        Assert.Equal(0m, SubmissionRules.ApplyPenalty(80m, 50m, 9));
    }

    [Theory]
    [InlineData(-1, 1)]
    [InlineData(101, 1)]
    [InlineData(10, 0)]
    public void Impossible_inputs_are_programming_errors(int percent, int number) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => SubmissionRules.ScoreFactor(percent, number));

    // ---- feedback ------------------------------------------------------------------------------------------------

    [Fact]
    public void An_unknown_release_value_shows_nothing_rather_than_everything() =>
        Assert.False(FeedbackRules.MayShow((FeedbackRelease)99, assessmentClosed: true));
}
