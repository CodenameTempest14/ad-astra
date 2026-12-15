using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Application.Execution;
using AdAstra.Application.Network;
using AdAstra.Domain;
using AdAstra.IntegrationTests.Academic;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static AdAstra.IntegrationTests.Academic.AcademicTestBed;
using QuestionResult = AdAstra.Application.Network.QuestionResult;

namespace AdAstra.IntegrationTests.Network;

/// <summary>
/// P6 plan step 5 (s98): results, what a student may see of their marks for their own attempt, on a real SQLite file.
/// Rules under test:
/// <list type="bullet">
/// <item>Only the student's OWN attempt, still given to them: else one answer, NotFound (the lookup of draft and submit).</item>
/// <item>Per question, in position order, the LATEST graded submission (owner, s98: latest, not best). A Queued or
/// Grading submission after it does not hide it; nothing graded = no submission number, nothing passed.</item>
/// <item>Visible tests: passed and total, always. Hidden tests: the total always, a count only (D-049).</item>
/// <item>The score and the hidden pass count only when <see cref="FeedbackRules.MayShow"/> allows it. "After close" =
/// the assessment is Closed, or the LAST end of every class window and every accommodation has passed. A window with
/// no end keeps it shut until the teacher closes the assessment (fail-closed).</item>
/// <item>A NotGraded or Failed verdict is not a pass.</item>
/// <item>No audit row: reading one's own results is ordinary use.</item>
/// </list>
/// The grading worker does not exist yet (P06-10): graded rows and their per-test results are written straight into the
/// tables. Placeholder names only.
/// </summary>
[Trait("Category", "Integration")]
public sealed class ResultsTests : IDisposable
{
    private readonly AcademicTestBed _bed = new();
    private readonly QuestionService _questions;
    private readonly TestCaseService _tests;
    private readonly AssessmentService _assessments;
    private readonly AttemptService _svc;
    private readonly Actor _admin;
    private readonly Actor _teacher;
    private readonly Actor _student;
    private readonly (long Year, long Term, long Subject, long Section) _ids;

    public ResultsTests()
    {
        var guard = new Guard(_bed.Factory, _bed.Clock);
        _questions = new QuestionService(_bed.Factory, guard, _bed.Clock);
        _tests = new TestCaseService(_bed.Factory, guard, _bed.Clock);
        _assessments = new AssessmentService(_bed.Factory, guard, _bed.Clock);
        _svc = new AttemptService(_bed.Factory, guard, _bed.Clock);
        _admin = _bed.Admin();
        _teacher = _bed.Teacher();
        _student = _bed.Student();
        _ids = _bed.BuildBasicAsync(_admin).GetAwaiter().GetResult();
        Assert.True(_bed.Service.AssignTeacherAsync(_admin, _ids.Section, _teacher.UserId).GetAwaiter().GetResult().Succeeded);
        Enrol(_ids.Section, _student);
    }

    public void Dispose() => _bed.Dispose();

    private static DateTime Start => T0.UtcDateTime;
    private DateTime Now => _bed.Clock.GetUtcNow().UtcDateTime;

    private const string Passed = "Passed";
    private const string Failed = "Failed";
    private const string NotGraded = "NotGraded";

    // ---- helpers -----------------------------------------------------------------------------------

    private void Enrol(long section, Actor student) =>
        Assert.True(_bed.Service.EnrolAsync(_admin, section, student.UserId).GetAwaiter().GetResult().Succeeded);

    /// <summary>
    /// Published, given to the basic class. Question n is worth n * 5 points and has one visible test then two hidden ones
    /// (frozen positions 1, 2, 3).
    /// </summary>
    private async Task<long> PublishedAsync(FeedbackRelease release = FeedbackRelease.Immediately, int questions = 1, DateTime? closes = null)
    {
        var id = (await _assessments.CreateAsync(_teacher, new("Loops lab", "Do it.", AssessmentMode.Exam, null, 0m, release))).Id!.Value;
        for (var n = 1; n <= questions; n++)
        {
            var question = (await _questions.CreateAsync(_teacher, new($"Loops q{n}", "Print 1.", "# start", "python", QuestionDifficulty.Easy, "", false, ScoringMode.PartialCredit, "print(1)"))).Id!.Value;
            Assert.True((await _tests.AddAsync(_teacher, question, new("", "1", false, ComparisonKind.Exact, 0, 0, 1m))).Succeeded);
            Assert.True((await _tests.AddAsync(_teacher, question, new("h1", "1", true, ComparisonKind.Exact, 0, 0, 1m))).Succeeded);
            Assert.True((await _tests.AddAsync(_teacher, question, new("h2", "1", true, ComparisonKind.Exact, 0, 0, 1m))).Succeeded);
            using (var db = _bed.Factory.Create())
            {
                db.Questions.Single(q => q.Id == question).IsReady = true;
                db.SaveChanges();
            }
            Assert.True((await _assessments.AddQuestionAsync(_teacher, id, question, n * 5m)).Succeeded);
        }
        var published = await _assessments.PublishAsync(_teacher, id);
        Assert.True(published.Succeeded, published.Error?.ToString());
        Give(id, _ids.Section, closes);
        return id;
    }

    private void Give(long assessment, long section, DateTime? closes)
    {
        using var db = _bed.Factory.Create();
        db.AssessmentSections.Add(new AssessmentSection { AssessmentId = assessment, SectionId = section, ClosesUtc = closes });
        db.SaveChanges();
    }

    private void Accommodate(long assessment, Actor student, int extra = 0, DateTime? closes = null)
    {
        using var db = _bed.Factory.Create();
        db.Accommodations.Add(new Accommodation { AssessmentId = assessment, StudentUserId = student.UserId, ExtraMinutes = extra, ClosesUtc = closes });
        db.SaveChanges();
    }

    private async Task<long> OtherSectionAsync(string name)
    {
        var section = await _bed.Service.CreateSectionAsync(_admin, _ids.Term, _ids.Subject, name);
        Assert.True(section.Succeeded, section.Error?.ToString());
        Assert.True((await _bed.Service.AssignTeacherAsync(_admin, section.Id!.Value, _teacher.UserId)).Succeeded);
        return section.Id!.Value;
    }

    private async Task<long> StartedAsync(long assessment, Actor? who = null)
    {
        var result = await _svc.StartAsync(who ?? _student, assessment);
        Assert.True(result.Succeeded, $"start refused: {result.Error}");
        return result.Attempt!.AttemptId;
    }

    private async Task<long> SubmittedAsync(long attempt, int position, Actor? who = null)
    {
        var result = await _svc.SubmitAsync(who ?? _student, new SubmitRequest(attempt, position, "print(1)", Guid.NewGuid()));
        Assert.True(result.Succeeded, $"submit refused: {result.Error}");
        return result.Receipt!.SubmissionId;
    }

    /// <summary>Grades a submission the way the worker will (P06-10): a score and one verdict per frozen test, in test position order.</summary>
    private void Grade(long submission, decimal score, params string[] verdicts)
    {
        using var db = _bed.Factory.Create();
        var row = db.Submissions.Single(s => s.Id == submission);
        var tests = db.AssessmentTestCases.AsNoTracking().Where(t => t.AssessmentQuestionId == row.AssessmentQuestionId).OrderBy(t => t.Position).ToList();
        Assert.Equal(tests.Count, verdicts.Length);
        for (var i = 0; i < tests.Count; i++)
            db.SubmissionResults.Add(new SubmissionResult
            {
                SubmissionId = submission, AssessmentTestCaseId = tests[i].Id,
                Outcome = verdicts[i] == NotGraded ? nameof(ExecutionOutcome.InternalError) : nameof(ExecutionOutcome.Success),
                Verdict = verdicts[i],
            });
        row.Status = SubmissionStatus.Graded;
        row.GradedUtc = Now;
        row.Score = score;
        db.SaveChanges();
    }

    private void SetSubmissionStatus(long submission, SubmissionStatus status)
    {
        using var db = _bed.Factory.Create();
        db.Submissions.Single(s => s.Id == submission).Status = status;
        db.SaveChanges();
    }

    private void SetStatus(long assessment, AssessmentStatus status)
    {
        using var db = _bed.Factory.Create();
        db.Assessments.Single(a => a.Id == assessment).Status = status;
        db.SaveChanges();
    }

    private async Task<ResultsResponse> ResultsAsync(long attempt, Actor? who = null)
    {
        var result = await _svc.ResultsAsync(who ?? _student, attempt);
        Assert.True(result.Succeeded, $"refused: {result.Error}");
        return result.Results!;
    }

    private async Task AssertNotFoundAsync(long attempt, Actor? who = null)
    {
        var result = await _svc.ResultsAsync(who ?? _student, attempt);
        Assert.Equal(ResultsError.NotFound, result.Error);
        Assert.Null(result.Results);
    }

    /// <summary>A question's result with the passes of its latest graded submission and, after release, its score.</summary>
    private static QuestionResult Shown(int position, decimal points, int number, decimal score, int visiblePassed, int hiddenPassed) =>
        new(position, points, number, score, visiblePassed, 1, hiddenPassed, 2);

    private static QuestionResult Withheld(int position, decimal points, int number, int visiblePassed) =>
        new(position, points, number, null, visiblePassed, 1, null, 2);

    private static QuestionResult NothingGraded(int position, decimal points) =>
        new(position, points, null, null, 0, 1, null, 2);

    // ---- what is shown -----------------------------------------------------------------------------

    [Fact]
    public async Task Released_results_show_the_score_and_the_passes_of_each_question()
    {
        var lab = await PublishedAsync(questions: 2);
        var attempt = await StartedAsync(lab);
        Grade(await SubmittedAsync(attempt, 1), 3.5m, Passed, Failed, Passed);
        Grade(await SubmittedAsync(attempt, 2), 0m, Failed, Failed, Failed);

        var results = await ResultsAsync(attempt);

        Assert.Equal(new ResultsResponse(attempt, true, []) with { Questions = results.Questions }, results);
        Assert.Equal([Shown(1, 5m, 1, 3.5m, 1, 1), Shown(2, 10m, 1, 0m, 0, 0)], results.Questions);
    }

    [Fact]
    public async Task A_question_with_nothing_graded_has_no_number_and_nothing_passed_but_its_totals()
    {
        var lab = await PublishedAsync(questions: 2);
        var attempt = await StartedAsync(lab);
        Grade(await SubmittedAsync(attempt, 2), 10m, Passed, Passed, Passed);

        var results = await ResultsAsync(attempt);

        Assert.Equal([NothingGraded(1, 5m), Shown(2, 10m, 1, 10m, 1, 2)], results.Questions);
    }

    [Fact]
    public async Task An_attempt_with_no_submission_lists_every_question_in_position_order()
    {
        var lab = await PublishedAsync(questions: 3);
        var attempt = await StartedAsync(lab);

        var results = await ResultsAsync(attempt);

        Assert.Equal([NothingGraded(1, 5m), NothingGraded(2, 10m), NothingGraded(3, 15m)], results.Questions);
    }

    [Fact]
    public async Task The_latest_graded_submission_counts_even_when_an_earlier_one_scored_more()
    {
        var lab = await PublishedAsync();
        var attempt = await StartedAsync(lab);
        Grade(await SubmittedAsync(attempt, 1), 5m, Passed, Passed, Passed);
        Grade(await SubmittedAsync(attempt, 1), 1m, Passed, Failed, Failed);

        Assert.Equal([Shown(1, 5m, 2, 1m, 1, 0)], (await ResultsAsync(attempt)).Questions);
    }

    [Fact]
    public async Task The_latest_is_chosen_by_number_not_by_the_order_the_rows_were_graded_in()
    {
        var lab = await PublishedAsync();
        var attempt = await StartedAsync(lab);
        var first = await SubmittedAsync(attempt, 1);
        var second = await SubmittedAsync(attempt, 1);
        Grade(second, 2m, Passed, Failed, Passed);
        _bed.Clock.Advance(TimeSpan.FromMinutes(1));
        Grade(first, 5m, Passed, Passed, Passed);

        Assert.Equal([Shown(1, 5m, 2, 2m, 1, 1)], (await ResultsAsync(attempt)).Questions);
    }

    [Theory]
    [InlineData(SubmissionStatus.Queued)]
    [InlineData(SubmissionStatus.Grading)]
    public async Task A_later_submission_not_graded_yet_does_not_hide_the_graded_one(SubmissionStatus status)
    {
        var lab = await PublishedAsync();
        var attempt = await StartedAsync(lab);
        Grade(await SubmittedAsync(attempt, 1), 4m, Passed, Passed, Failed);
        SetSubmissionStatus(await SubmittedAsync(attempt, 1), status);

        Assert.Equal([Shown(1, 5m, 1, 4m, 1, 1)], (await ResultsAsync(attempt)).Questions);
    }

    [Fact]
    public async Task Not_graded_and_failed_verdicts_are_not_passes()
    {
        var lab = await PublishedAsync();
        var attempt = await StartedAsync(lab);
        Grade(await SubmittedAsync(attempt, 1), 0m, NotGraded, NotGraded, Failed);

        Assert.Equal([Shown(1, 5m, 1, 0m, 0, 0)], (await ResultsAsync(attempt)).Questions);
    }

    [Fact]
    public async Task Visible_and_hidden_passes_are_counted_apart()
    {
        var lab = await PublishedAsync();
        var attempt = await StartedAsync(lab);
        Grade(await SubmittedAsync(attempt, 1), 3m, Failed, Passed, Passed);

        Assert.Equal([Shown(1, 5m, 1, 3m, 0, 2)], (await ResultsAsync(attempt)).Questions);
    }

    [Fact]
    public async Task Another_students_graded_submission_is_not_mine()
    {
        var classmate = _bed.Student();
        Enrol(_ids.Section, classmate);
        var lab = await PublishedAsync();
        var mine = await StartedAsync(lab);
        var theirs = await StartedAsync(lab, classmate);
        Grade(await SubmittedAsync(theirs, 1, classmate), 5m, Passed, Passed, Passed);

        Assert.Equal([NothingGraded(1, 5m)], (await ResultsAsync(mine)).Questions);
    }

    [Fact]
    public async Task A_finished_attempt_still_has_its_results()
    {
        var lab = await PublishedAsync();
        var attempt = await StartedAsync(lab);
        Grade(await SubmittedAsync(attempt, 1), 5m, Passed, Passed, Passed);
        using (var db = _bed.Factory.Create())
        {
            var row = db.Attempts.Single(a => a.Id == attempt);
            row.Status = AttemptStatus.Finished;
            row.FinishedUtc = Now;
            db.SaveChanges();
        }

        Assert.Equal([Shown(1, 5m, 1, 5m, 1, 2)], (await ResultsAsync(attempt)).Questions);
    }

    [Fact]
    public async Task Reading_results_writes_no_audit_row()
    {
        var lab = await PublishedAsync();
        var attempt = await StartedAsync(lab);
        int before;
        using (var db = _bed.Factory.Create()) before = db.AuditEvents.Count();

        await ResultsAsync(attempt);
        await AssertNotFoundAsync(attempt + 1000);

        using var after = _bed.Factory.Create();
        Assert.Equal(before, after.AuditEvents.Count());
    }

    // ---- when the feedback is released --------------------------------------------------------------

    [Fact]
    public async Task After_close_withholds_the_score_and_hidden_passes_while_the_assessment_is_open()
    {
        var lab = await PublishedAsync(FeedbackRelease.AfterClose, closes: Start.AddHours(2));
        var attempt = await StartedAsync(lab);
        Grade(await SubmittedAsync(attempt, 1), 4m, Passed, Passed, Failed);

        var results = await ResultsAsync(attempt);

        Assert.False(results.FeedbackReleased);
        Assert.Equal([Withheld(1, 5m, 1, 1)], results.Questions);
    }

    [Fact]
    public async Task After_close_releases_once_the_teacher_closes_the_assessment()
    {
        var lab = await PublishedAsync(FeedbackRelease.AfterClose);
        var attempt = await StartedAsync(lab);
        Grade(await SubmittedAsync(attempt, 1), 4m, Passed, Passed, Failed);
        SetStatus(lab, AssessmentStatus.Closed);

        var results = await ResultsAsync(attempt);

        Assert.True(results.FeedbackReleased);
        Assert.Equal([Shown(1, 5m, 1, 4m, 1, 1)], results.Questions);
    }

    [Fact]
    public async Task After_close_releases_at_the_closing_time_itself()
    {
        var lab = await PublishedAsync(FeedbackRelease.AfterClose, closes: Start.AddHours(2));
        var attempt = await StartedAsync(lab);
        Grade(await SubmittedAsync(attempt, 1), 4m, Passed, Passed, Failed);

        _bed.Clock.Advance(TimeSpan.FromHours(2) - TimeSpan.FromTicks(1));
        Assert.False((await ResultsAsync(attempt)).FeedbackReleased);
        _bed.Clock.Advance(TimeSpan.FromTicks(1));
        var results = await ResultsAsync(attempt);

        Assert.True(results.FeedbackReleased);
        Assert.Equal([Shown(1, 5m, 1, 4m, 1, 1)], results.Questions);
    }

    [Fact]
    public async Task After_close_waits_for_a_classmate_with_extra_time()
    {
        var classmate = _bed.Student();
        Enrol(_ids.Section, classmate);
        var lab = await PublishedAsync(FeedbackRelease.AfterClose, closes: Start.AddHours(2));
        Accommodate(lab, classmate, extra: 30);
        var attempt = await StartedAsync(lab);
        Grade(await SubmittedAsync(attempt, 1), 4m, Passed, Passed, Failed);

        _bed.Clock.Advance(TimeSpan.FromMinutes(149));
        Assert.Equal([Withheld(1, 5m, 1, 1)], (await ResultsAsync(attempt)).Questions);
        _bed.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal([Shown(1, 5m, 1, 4m, 1, 1)], (await ResultsAsync(attempt)).Questions);
    }

    [Fact]
    public async Task After_close_waits_for_a_classmates_own_later_closing_time()
    {
        var classmate = _bed.Student();
        Enrol(_ids.Section, classmate);
        var lab = await PublishedAsync(FeedbackRelease.AfterClose, closes: Start.AddHours(2));
        Accommodate(lab, classmate, closes: Start.AddHours(5));
        var attempt = await StartedAsync(lab);
        Grade(await SubmittedAsync(attempt, 1), 4m, Passed, Passed, Failed);

        _bed.Clock.Advance(TimeSpan.FromHours(4));
        Assert.False((await ResultsAsync(attempt)).FeedbackReleased);
        _bed.Clock.Advance(TimeSpan.FromHours(1));
        Assert.True((await ResultsAsync(attempt)).FeedbackReleased);
    }

    [Fact]
    public async Task After_close_waits_for_another_class_that_closes_later()
    {
        var lab = await PublishedAsync(FeedbackRelease.AfterClose, closes: Start.AddHours(2));
        Give(lab, await OtherSectionAsync("BSCS 1-B"), Start.AddHours(3));
        var attempt = await StartedAsync(lab);
        Grade(await SubmittedAsync(attempt, 1), 4m, Passed, Passed, Failed);

        _bed.Clock.Advance(TimeSpan.FromHours(2.5));
        Assert.False((await ResultsAsync(attempt)).FeedbackReleased);
        _bed.Clock.Advance(TimeSpan.FromHours(0.5));
        Assert.True((await ResultsAsync(attempt)).FeedbackReleased);
    }

    [Fact]
    public async Task After_close_stays_shut_while_any_class_has_no_closing_time()
    {
        var lab = await PublishedAsync(FeedbackRelease.AfterClose, closes: Start.AddHours(2));
        Give(lab, await OtherSectionAsync("BSCS 1-B"), closes: null);
        var attempt = await StartedAsync(lab);
        Grade(await SubmittedAsync(attempt, 1), 4m, Passed, Passed, Failed);

        _bed.Clock.Advance(TimeSpan.FromDays(30));

        Assert.Equal([Withheld(1, 5m, 1, 1)], (await ResultsAsync(attempt)).Questions);
    }

    [Fact]
    public async Task After_close_stays_shut_with_no_closing_time_at_all_until_the_teacher_closes()
    {
        var lab = await PublishedAsync(FeedbackRelease.AfterClose);
        var attempt = await StartedAsync(lab);
        Grade(await SubmittedAsync(attempt, 1), 4m, Passed, Passed, Failed);
        _bed.Clock.Advance(TimeSpan.FromDays(30));

        Assert.False((await ResultsAsync(attempt)).FeedbackReleased);
    }

    [Fact]
    public async Task Never_withholds_even_after_the_assessment_is_closed()
    {
        var lab = await PublishedAsync(FeedbackRelease.Never, closes: Start.AddHours(2));
        var attempt = await StartedAsync(lab);
        Grade(await SubmittedAsync(attempt, 1), 4m, Passed, Passed, Failed);
        SetStatus(lab, AssessmentStatus.Closed);
        _bed.Clock.Advance(TimeSpan.FromDays(1));

        var results = await ResultsAsync(attempt);

        Assert.False(results.FeedbackReleased);
        Assert.Equal([Withheld(1, 5m, 1, 1)], results.Questions);
    }

    [Fact]
    public async Task Immediately_shows_while_the_attempt_is_still_running()
    {
        var lab = await PublishedAsync(FeedbackRelease.Immediately, closes: Start.AddHours(2));
        var attempt = await StartedAsync(lab);
        Grade(await SubmittedAsync(attempt, 1), 4m, Passed, Passed, Failed);

        var results = await ResultsAsync(attempt);

        Assert.True(results.FeedbackReleased);
        Assert.Equal([Shown(1, 5m, 1, 4m, 1, 1)], results.Questions);
    }

    // ---- whose attempt --------------------------------------------------------------------------------

    [Fact]
    public async Task An_unknown_attempt_is_not_found()
    {
        await PublishedAsync();

        await AssertNotFoundAsync(999);
    }

    [Fact]
    public async Task Another_students_attempt_is_not_found()
    {
        var classmate = _bed.Student();
        Enrol(_ids.Section, classmate);
        var lab = await PublishedAsync();
        var theirs = await StartedAsync(lab, classmate);
        Grade(await SubmittedAsync(theirs, 1, classmate), 5m, Passed, Passed, Passed);

        await AssertNotFoundAsync(theirs);
    }

    [Fact]
    public async Task An_attempt_whose_assessment_is_no_longer_given_to_me_is_not_found()
    {
        var lab = await PublishedAsync();
        var attempt = await StartedAsync(lab);
        Assert.True((await _bed.Service.UnenrolAsync(_admin, _ids.Section, _student.UserId)).Succeeded);

        await AssertNotFoundAsync(attempt);
    }

    [Fact]
    public async Task A_teacher_is_refused_by_the_guard()
    {
        var lab = await PublishedAsync();
        var attempt = await StartedAsync(lab);

        await Assert.ThrowsAsync<NotAuthorizedException>(() => _svc.ResultsAsync(_teacher, attempt));
    }
}
