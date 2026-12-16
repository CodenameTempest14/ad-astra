using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Application.Data;
using AdAstra.Application.Execution;
using AdAstra.Application.Network;
using AdAstra.Domain;
using AdAstra.IntegrationTests.Academic;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static AdAstra.IntegrationTests.Academic.AcademicTestBed;

namespace AdAstra.IntegrationTests.Network;

/// <summary>
/// P6 plan step 5 (s97): submit, a student handing in one question's code, on a real SQLite file. Rules under test:
/// <list type="bullet">
/// <item>Only the student's OWN attempt, still given to them, a question position it has: else one answer, NotFound
/// (the same lookup as a draft). This comes first, so a re-sent key never answers for someone else's attempt.</item>
/// <item>Idempotent per attempt (D-048): a key already used in this attempt returns the FIRST receipt, also after the
/// deadline, after the limit is used up and after the assessment closed (a retry of a submission made in time). The same
/// key for another question or other code is a lab PC fault: KeyReused, nothing written.</item>
/// <item>Only while the attempt is running (in progress, before the STORED deadline, assessment not closed): else Ended.</item>
/// <item>At most <see cref="QuestionRules.MaxCodeLength"/> characters: else CodeTooLong.</item>
/// <item>Numbered from 1 per attempt and question; the frozen <c>MaxSubmissions</c> per question through
/// <see cref="SubmissionRules.CheckNext"/>: else LimitReached.</item>
/// <item>The row is Queued, stamped with the host's clock, written with one Succeeded <c>Submit</c> audit row in one
/// transaction. Ended and LimitReached write a Refused audit row (a hand-in a teacher may be asked about).</item>
/// <item>Two submissions at once never share a number and never pass the limit together; a key written a moment before
/// the insert returns that row's receipt.</item>
/// </list>
/// Windows are written straight into their table (P05 tests who may set them). Placeholder names only.
/// </summary>
[Trait("Category", "Integration")]
public sealed class SubmitTests : IDisposable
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

    public SubmitTests()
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

    // ---- helpers -----------------------------------------------------------------------------------

    private void Enrol(long section, Actor student) =>
        Assert.True(_bed.Service.EnrolAsync(_admin, section, student.UserId).GetAwaiter().GetResult().Succeeded);

    /// <summary>Published with <paramref name="questions"/> questions and <paramref name="max"/> submissions per question, given to the class.</summary>
    private async Task<long> PublishedAsync(string title = "Loops lab", int questions = 1, int? max = null, DateTime? closes = null, int? limit = null)
    {
        var id = (await _assessments.CreateAsync(_teacher, new(title, "Do it.", AssessmentMode.Exam, max, 0m, FeedbackRelease.Immediately))).Id!.Value;
        for (var n = 1; n <= questions; n++)
        {
            var question = (await _questions.CreateAsync(_teacher, new($"{title} q{n}", "Print 1.", "# start", "python", QuestionDifficulty.Easy, "", false, ScoringMode.PartialCredit, "print(1)"))).Id!.Value;
            Assert.True((await _tests.AddAsync(_teacher, question, new("", "1", false, ComparisonKind.Exact, 0, 0, 1m))).Succeeded);
            using (var db = _bed.Factory.Create())
            {
                db.Questions.Single(q => q.Id == question).IsReady = true;
                db.SaveChanges();
            }
            Assert.True((await _assessments.AddQuestionAsync(_teacher, id, question, 1m)).Succeeded);
        }
        var published = await _assessments.PublishAsync(_teacher, id);
        Assert.True(published.Succeeded, published.Error?.ToString());
        using (var db = _bed.Factory.Create())
        {
            db.AssessmentSections.Add(new AssessmentSection { AssessmentId = id, SectionId = _ids.Section, ClosesUtc = closes, TimeLimitMinutes = limit });
            db.SaveChanges();
        }
        return id;
    }

    private async Task<AttemptResponse> StartedAsync(long assessment, Actor? who = null)
    {
        var result = await _svc.StartAsync(who ?? _student, assessment);
        Assert.True(result.Succeeded, $"start refused: {result.Error}");
        return result.Attempt!;
    }

    private async Task<SubmissionReceipt> SubmittedAsync(long attempt, int position, string code, Guid? key = null, Actor? who = null)
    {
        var result = await _svc.SubmitAsync(who ?? _student, new SubmitRequest(attempt, position, code, key ?? Guid.NewGuid()));
        Assert.True(result.Succeeded, $"refused: {result.Error}");
        return result.Receipt!;
    }

    private async Task AssertRefusedAsync(long attempt, int position, string code, SubmitError expected, Guid? key = null, Actor? who = null)
    {
        var result = await _svc.SubmitAsync(who ?? _student, new SubmitRequest(attempt, position, code, key ?? Guid.NewGuid()));
        Assert.Equal(expected, result.Error);
        Assert.Null(result.Receipt);
    }

    private List<Submission> Submissions()
    {
        using var db = _bed.Factory.Create();
        return db.Submissions.AsNoTracking().OrderBy(s => s.Id).ToList();
    }

    private long QuestionRowId(long assessment, int position)
    {
        using var db = _bed.Factory.Create();
        return db.AssessmentQuestions.AsNoTracking().Single(q => q.AssessmentId == assessment && q.Position == position).Id;
    }

    private void SetAttempt(long attempt, AttemptStatus status)
    {
        using var db = _bed.Factory.Create();
        var row = db.Attempts.Single(a => a.Id == attempt);
        row.Status = status;
        row.FinishedUtc = status == AttemptStatus.InProgress ? null : Now;
        db.SaveChanges();
    }

    private void SetStatus(long assessment, AssessmentStatus status)
    {
        using var db = _bed.Factory.Create();
        db.Assessments.Single(a => a.Id == assessment).Status = status;
        db.SaveChanges();
    }

    private List<AuditEvent> Audit(string action)
    {
        using var db = _bed.Factory.Create();
        return db.AuditEvents.AsNoTracking().Where(e => e.Action == action).OrderBy(e => e.Id).ToList();
    }

    // ---- acceptance --------------------------------------------------------------------------------

    [Fact]
    public async Task A_student_submits_and_the_host_keeps_it_queued_as_number_one_with_its_own_time()
    {
        var lab = await PublishedAsync();
        var attempt = await StartedAsync(lab);
        _bed.Clock.Advance(TimeSpan.FromMinutes(7));
        var key = Guid.NewGuid();

        var receipt = await SubmittedAsync(attempt.AttemptId, 1, "print(1)\n", key);

        var row = Assert.Single(Submissions());
        Assert.Equal(new SubmissionReceipt(row.Id, 1, Start.AddMinutes(7)), receipt);
        Assert.Equal((attempt.AttemptId, QuestionRowId(lab, 1), 1, "print(1)\n", key, Start.AddMinutes(7), SubmissionStatus.Queued),
            (row.AttemptId, row.AssessmentQuestionId, row.Number, row.Code, row.IdempotencyKey, row.ReceivedUtc, row.Status));
        Assert.Equal(((DateTime?)null, (decimal?)null), (row.GradedUtc, row.Score));
    }

    [Fact]
    public async Task Submissions_are_numbered_per_question()
    {
        var lab = await PublishedAsync(questions: 2);
        var attempt = await StartedAsync(lab);

        var numbers = new[]
        {
            (await SubmittedAsync(attempt.AttemptId, 1, "a")).SubmissionNumber,
            (await SubmittedAsync(attempt.AttemptId, 1, "b")).SubmissionNumber,
            (await SubmittedAsync(attempt.AttemptId, 2, "c")).SubmissionNumber,
            (await SubmittedAsync(attempt.AttemptId, 1, "d")).SubmissionNumber,
        };

        Assert.Equal([1, 2, 1, 3], numbers);
        Assert.Equal([(QuestionRowId(lab, 1), 1), (QuestionRowId(lab, 1), 2), (QuestionRowId(lab, 2), 1), (QuestionRowId(lab, 1), 3)],
            Submissions().Select(s => (s.AssessmentQuestionId, s.Number)));
    }

    [Fact]
    public async Task Another_students_submissions_do_not_count_towards_my_numbers()
    {
        var classmate = _bed.Student();
        Enrol(_ids.Section, classmate);
        var lab = await PublishedAsync(max: 1);
        var mine = await StartedAsync(lab);
        var theirs = await StartedAsync(lab, classmate);
        await SubmittedAsync(theirs.AttemptId, 1, "theirs", who: classmate);

        var receipt = await SubmittedAsync(mine.AttemptId, 1, "mine");

        Assert.Equal(1, receipt.SubmissionNumber);
    }

    [Fact]
    public async Task Empty_code_is_received()
    {
        var lab = await PublishedAsync();
        var attempt = await StartedAsync(lab);

        await SubmittedAsync(attempt.AttemptId, 1, "");

        Assert.Equal("", Assert.Single(Submissions()).Code);
    }

    [Fact]
    public async Task A_submission_changes_neither_the_attempt_nor_the_draft()
    {
        var lab = await PublishedAsync(closes: Start.AddDays(1), limit: 60);
        var attempt = await StartedAsync(lab);
        Assert.True((await _svc.SaveDraftAsync(_student, new SaveDraftRequest(attempt.AttemptId, 1, "draft"))).Succeeded);
        _bed.Clock.Advance(TimeSpan.FromMinutes(10));

        await SubmittedAsync(attempt.AttemptId, 1, "handed in");

        using var db = _bed.Factory.Create();
        var row = db.Attempts.AsNoTracking().Single();
        Assert.Equal((Start, Start.AddMinutes(60), AttemptStatus.InProgress), (row.StartedUtc, row.DeadlineUtc, row.Status));
        var draft = db.Drafts.AsNoTracking().Single();
        Assert.Equal(("draft", Start), (draft.Code, draft.SavedUtc));
    }

    // ---- the same key again (D-048) ------------------------------------------------------------------

    [Fact]
    public async Task A_resent_key_returns_the_first_receipt_and_writes_nothing_more()
    {
        var lab = await PublishedAsync();
        var attempt = await StartedAsync(lab);
        var key = Guid.NewGuid();
        var first = await SubmittedAsync(attempt.AttemptId, 1, "code", key);
        _bed.Clock.Advance(TimeSpan.FromMinutes(2));

        var again = await SubmittedAsync(attempt.AttemptId, 1, "code", key);

        Assert.Equal(first, again);
        Assert.Equal(Start, again.ReceivedUtc);
        Assert.Single(Submissions());
        Assert.Single(Audit(AttemptService.SubmitAction));
    }

    [Fact]
    public async Task A_resent_key_after_the_deadline_still_gets_its_receipt()
    {
        var lab = await PublishedAsync(closes: Start.AddDays(1), limit: 30);
        var attempt = await StartedAsync(lab);
        var key = Guid.NewGuid();
        _bed.Clock.Advance(TimeSpan.FromMinutes(29));
        var first = await SubmittedAsync(attempt.AttemptId, 1, "just in time", key);
        _bed.Clock.Advance(TimeSpan.FromMinutes(5));   // the link came back after the deadline

        Assert.Equal(first, await SubmittedAsync(attempt.AttemptId, 1, "just in time", key));
        Assert.Single(Submissions());
    }

    [Fact]
    public async Task A_resent_key_gets_its_receipt_after_the_attempt_finished_or_the_assessment_closed()
    {
        var lab = await PublishedAsync();
        var attempt = await StartedAsync(lab);
        var key = Guid.NewGuid();
        var first = await SubmittedAsync(attempt.AttemptId, 1, "code", key);
        _bed.Clock.Advance(TimeSpan.FromMinutes(1));

        SetAttempt(attempt.AttemptId, AttemptStatus.Finished);
        Assert.Equal(first, await SubmittedAsync(attempt.AttemptId, 1, "code", key));
        SetStatus(lab, AssessmentStatus.Closed);
        Assert.Equal(first, await SubmittedAsync(attempt.AttemptId, 1, "code", key));
        Assert.Single(Submissions());
    }

    [Fact]
    public async Task A_resent_key_of_the_last_allowed_submission_gets_its_receipt()
    {
        var lab = await PublishedAsync(max: 1);
        var attempt = await StartedAsync(lab);
        var key = Guid.NewGuid();
        var first = await SubmittedAsync(attempt.AttemptId, 1, "only", key);

        Assert.Equal(first, await SubmittedAsync(attempt.AttemptId, 1, "only", key));
        await AssertRefusedAsync(attempt.AttemptId, 1, "only", SubmitError.LimitReached);   // a NEW key is over the limit
        Assert.Single(Submissions());
    }

    [Fact]
    public async Task The_same_key_for_other_code_or_another_question_is_refused_and_writes_nothing()
    {
        var lab = await PublishedAsync(questions: 2);
        var attempt = await StartedAsync(lab);
        var key = Guid.NewGuid();
        await SubmittedAsync(attempt.AttemptId, 1, "code", key);

        await AssertRefusedAsync(attempt.AttemptId, 1, "other code", SubmitError.KeyReused, key);
        await AssertRefusedAsync(attempt.AttemptId, 2, "code", SubmitError.KeyReused, key);

        Assert.Single(Submissions());
    }

    [Fact]
    public async Task A_key_is_scoped_to_its_attempt()
    {
        var classmate = _bed.Student();
        Enrol(_ids.Section, classmate);
        var lab = await PublishedAsync();
        var second = await PublishedAsync("Second lab");
        var mine = await StartedAsync(lab);
        var myOther = await StartedAsync(second);
        var theirs = await StartedAsync(lab, classmate);
        var key = Guid.NewGuid();
        var theirReceipt = await SubmittedAsync(theirs.AttemptId, 1, "code", key, classmate);

        var mineReceipt = await SubmittedAsync(mine.AttemptId, 1, "code", key);
        var otherReceipt = await SubmittedAsync(myOther.AttemptId, 1, "code", key);

        Assert.Equal(3, new[] { theirReceipt.SubmissionId, mineReceipt.SubmissionId, otherReceipt.SubmissionId }.Distinct().Count());
        Assert.Equal(3, Submissions().Count);
    }

    [Fact]
    public async Task Another_students_key_sent_to_their_attempt_is_not_found_not_their_receipt()
    {
        var classmate = _bed.Student();
        Enrol(_ids.Section, classmate);
        var lab = await PublishedAsync();
        await StartedAsync(lab);
        var theirs = await StartedAsync(lab, classmate);
        var key = Guid.NewGuid();
        await SubmittedAsync(theirs.AttemptId, 1, "code", key, classmate);

        await AssertRefusedAsync(theirs.AttemptId, 1, "code", SubmitError.NotFound, key);
        Assert.Single(Submissions());
    }

    [Fact]
    public async Task A_resent_key_from_a_student_who_left_the_class_is_not_found()
    {
        var lab = await PublishedAsync();
        var attempt = await StartedAsync(lab);
        var key = Guid.NewGuid();
        await SubmittedAsync(attempt.AttemptId, 1, "code", key);
        Assert.True((await _bed.Service.UnenrolAsync(_admin, _ids.Section, _student.UserId)).Succeeded);

        await AssertRefusedAsync(attempt.AttemptId, 1, "code", SubmitError.NotFound, key);
    }

    // ---- whose attempt, which question: one answer -------------------------------------------------

    [Fact]
    public async Task An_unknown_attempt_is_not_found()
    {
        var lab = await PublishedAsync();
        var attempt = await StartedAsync(lab);

        await AssertRefusedAsync(attempt.AttemptId + 1000, 1, "x", SubmitError.NotFound);
        Assert.Empty(Submissions());
    }

    [Fact]
    public async Task Another_students_attempt_is_not_found()
    {
        var classmate = _bed.Student();
        Enrol(_ids.Section, classmate);
        var lab = await PublishedAsync();
        await StartedAsync(lab);
        var theirs = await StartedAsync(lab, classmate);

        await AssertRefusedAsync(theirs.AttemptId, 1, "x", SubmitError.NotFound);
        Assert.Empty(Submissions());
    }

    [Fact]
    public async Task A_question_position_the_attempt_does_not_have_is_not_found()
    {
        var lab = await PublishedAsync(questions: 2);
        var attempt = await StartedAsync(lab);

        await AssertRefusedAsync(attempt.AttemptId, 0, "x", SubmitError.NotFound);
        await AssertRefusedAsync(attempt.AttemptId, 3, "x", SubmitError.NotFound);
        Assert.Empty(Submissions());
    }

    [Fact]
    public async Task A_student_who_left_the_class_can_no_longer_submit()
    {
        var lab = await PublishedAsync();
        var attempt = await StartedAsync(lab);
        Assert.True((await _bed.Service.UnenrolAsync(_admin, _ids.Section, _student.UserId)).Succeeded);

        await AssertRefusedAsync(attempt.AttemptId, 1, "x", SubmitError.NotFound);
        Assert.Empty(Submissions());
    }

    // ---- the attempt must still be running ---------------------------------------------------------

    [Fact]
    public async Task At_the_stored_deadline_a_new_submission_is_refused()
    {
        var lab = await PublishedAsync(closes: Start.AddDays(1), limit: 30);
        var attempt = await StartedAsync(lab);

        _bed.Clock.Advance(TimeSpan.FromMinutes(29).Add(TimeSpan.FromSeconds(59)));
        await SubmittedAsync(attempt.AttemptId, 1, "in time");
        _bed.Clock.Advance(TimeSpan.FromSeconds(1));
        await AssertRefusedAsync(attempt.AttemptId, 1, "too late", SubmitError.Ended);

        Assert.Equal("in time", Assert.Single(Submissions()).Code);
    }

    [Fact]
    public async Task The_stored_deadline_counts_even_when_the_window_is_moved_later()
    {
        var lab = await PublishedAsync(closes: Start.AddMinutes(20));
        var attempt = await StartedAsync(lab);
        using (var db = _bed.Factory.Create())
        {
            db.AssessmentSections.Single(w => w.AssessmentId == lab).ClosesUtc = Start.AddDays(1);
            db.SaveChanges();
        }
        _bed.Clock.Advance(TimeSpan.FromMinutes(20));

        await AssertRefusedAsync(attempt.AttemptId, 1, "x", SubmitError.Ended);
    }

    [Fact]
    public async Task A_finished_or_timed_out_attempt_refuses_a_new_submission()
    {
        var lab = await PublishedAsync();
        var attempt = await StartedAsync(lab);
        _bed.Clock.Advance(TimeSpan.FromMinutes(1));

        SetAttempt(attempt.AttemptId, AttemptStatus.Finished);
        await AssertRefusedAsync(attempt.AttemptId, 1, "x", SubmitError.Ended);
        SetAttempt(attempt.AttemptId, AttemptStatus.TimedOut);
        await AssertRefusedAsync(attempt.AttemptId, 1, "x", SubmitError.Ended);
        Assert.Empty(Submissions());
    }

    [Fact]
    public async Task A_closed_assessment_refuses_a_new_submission()
    {
        var lab = await PublishedAsync();
        var attempt = await StartedAsync(lab);
        SetStatus(lab, AssessmentStatus.Closed);

        await AssertRefusedAsync(attempt.AttemptId, 1, "x", SubmitError.Ended);
        Assert.Empty(Submissions());
    }

    [Fact]
    public async Task An_ended_attempt_answers_ended_even_when_the_limit_is_also_used_up()
    {
        var lab = await PublishedAsync(max: 1, closes: Start.AddDays(1), limit: 30);
        var attempt = await StartedAsync(lab);
        await SubmittedAsync(attempt.AttemptId, 1, "only");
        _bed.Clock.Advance(TimeSpan.FromMinutes(30));

        await AssertRefusedAsync(attempt.AttemptId, 1, "again", SubmitError.Ended);
    }

    // ---- size and limit -----------------------------------------------------------------------------

    [Fact]
    public async Task Code_up_to_the_limit_is_received_and_one_character_more_is_refused()
    {
        var lab = await PublishedAsync();
        var attempt = await StartedAsync(lab);
        var atLimit = new string('a', QuestionRules.MaxCodeLength);

        await SubmittedAsync(attempt.AttemptId, 1, atLimit);
        await AssertRefusedAsync(attempt.AttemptId, 1, atLimit + "b", SubmitError.CodeTooLong);

        Assert.Equal(atLimit, Assert.Single(Submissions()).Code);
    }

    [Fact]
    public async Task The_limit_counts_per_question_and_the_one_over_it_is_refused()
    {
        var lab = await PublishedAsync(questions: 2, max: 2);
        var attempt = await StartedAsync(lab);

        await SubmittedAsync(attempt.AttemptId, 1, "a");
        await SubmittedAsync(attempt.AttemptId, 1, "b");
        await AssertRefusedAsync(attempt.AttemptId, 1, "c", SubmitError.LimitReached);
        var other = await SubmittedAsync(attempt.AttemptId, 2, "d");

        Assert.Equal(1, other.SubmissionNumber);
        Assert.Equal(3, Submissions().Count);
    }

    [Fact]
    public async Task Without_a_limit_submissions_keep_being_received()
    {
        var lab = await PublishedAsync(max: null);
        var attempt = await StartedAsync(lab);

        for (var n = 1; n <= 6; n++)
            Assert.Equal(n, (await SubmittedAsync(attempt.AttemptId, 1, $"try {n}")).SubmissionNumber);
    }

    [Fact]
    public async Task The_limit_of_the_attempts_own_assessment_counts()
    {
        var strict = await PublishedAsync("Strict lab", max: 1);
        var loose = await PublishedAsync("Loose lab", max: 3);
        var strictAttempt = await StartedAsync(strict);
        var looseAttempt = await StartedAsync(loose);

        await SubmittedAsync(looseAttempt.AttemptId, 1, "a");
        await SubmittedAsync(looseAttempt.AttemptId, 1, "b");
        await SubmittedAsync(strictAttempt.AttemptId, 1, "c");
        await AssertRefusedAsync(strictAttempt.AttemptId, 1, "d", SubmitError.LimitReached);
        await SubmittedAsync(looseAttempt.AttemptId, 1, "e");
    }

    // ---- two submissions at once --------------------------------------------------------------------

    /// <summary>
    /// Makes the collision happen on every run: the database context the service inserts with (its second) is handed
    /// out only after another request's row has been written, as if that request won by a hair.
    /// </summary>
    private sealed class RowAppearsFactory(IAppDbContextFactory inner, int atCreate, Action winner) : IAppDbContextFactory
    {
        private int _created;

        public IAppDbContext Create()
        {
            if (++_created == atCreate) winner();
            return inner.Create();
        }
    }

    private AttemptService Racing(Action winner) =>
        new(new RowAppearsFactory(_bed.Factory, 2, winner), new Guard(_bed.Factory, _bed.Clock), _bed.Clock);

    private void WriteSubmission(long attempt, long questionRow, int number, string code, Guid key, DateTime at)
    {
        using var db = _bed.Factory.Create();
        db.Submissions.Add(new Submission { AttemptId = attempt, AssessmentQuestionId = questionRow, Number = number, Code = code, IdempotencyKey = key, ReceivedUtc = at });
        db.SaveChanges();
    }

    [Fact]
    public async Task The_same_key_written_a_moment_earlier_returns_that_rows_receipt()
    {
        var lab = await PublishedAsync();
        var attempt = await StartedAsync(lab);
        var question = QuestionRowId(lab, 1);
        var key = Guid.NewGuid();
        _bed.Clock.Advance(TimeSpan.FromSeconds(5));
        var svc = Racing(() => WriteSubmission(attempt.AttemptId, question, 1, "code", key, Start.AddSeconds(4)));

        var result = await svc.SubmitAsync(_student, new SubmitRequest(attempt.AttemptId, 1, "code", key));

        Assert.True(result.Succeeded, $"refused: {result.Error}");
        var row = Assert.Single(Submissions());
        Assert.Equal(new SubmissionReceipt(row.Id, 1, Start.AddSeconds(4)), result.Receipt);
        Assert.Empty(Audit(AttemptService.SubmitAction));   // the winner's request writes its own; this one none
    }

    [Fact]
    public async Task A_submission_that_loses_its_number_takes_the_next_one()
    {
        var lab = await PublishedAsync();
        var attempt = await StartedAsync(lab);
        var question = QuestionRowId(lab, 1);
        var svc = Racing(() => WriteSubmission(attempt.AttemptId, question, 1, "other", Guid.NewGuid(), Start));

        var result = await svc.SubmitAsync(_student, new SubmitRequest(attempt.AttemptId, 1, "mine", Guid.NewGuid()));

        Assert.True(result.Succeeded, $"refused: {result.Error}");
        Assert.Equal(2, result.Receipt!.SubmissionNumber);
        Assert.Equal([("other", 1), ("mine", 2)], Submissions().Select(s => (s.Code, s.Number)));
        var audit = Assert.Single(Audit(AttemptService.SubmitAction));
        Assert.Equal(result.Receipt.SubmissionId.ToString(System.Globalization.CultureInfo.InvariantCulture), audit.TargetId);
    }

    [Fact]
    public async Task A_submission_that_loses_the_last_allowed_number_is_refused()
    {
        var lab = await PublishedAsync(max: 1);
        var attempt = await StartedAsync(lab);
        var question = QuestionRowId(lab, 1);
        var svc = Racing(() => WriteSubmission(attempt.AttemptId, question, 1, "other", Guid.NewGuid(), Start));

        var result = await svc.SubmitAsync(_student, new SubmitRequest(attempt.AttemptId, 1, "mine", Guid.NewGuid()));

        Assert.Equal(SubmitError.LimitReached, result.Error);
        Assert.Equal("other", Assert.Single(Submissions()).Code);
        Assert.DoesNotContain(Audit(AttemptService.SubmitAction), e => e.Outcome == AuditOutcome.Succeeded);
    }

    [Fact]
    public async Task A_failed_audit_write_takes_the_submission_back_with_it()
    {
        var lab = await PublishedAsync();
        var attempt = await StartedAsync(lab);
        using (var db = _bed.Factory.Create())
            db.Database.ExecuteSqlRaw("CREATE TRIGGER no_submit_audit BEFORE INSERT ON AuditEvents WHEN NEW.Action = 'Submit' BEGIN SELECT RAISE(ABORT, 'audit write refused'); END;");

        await Assert.ThrowsAnyAsync<Exception>(() => _svc.SubmitAsync(_student, new SubmitRequest(attempt.AttemptId, 1, "print(1)", Guid.NewGuid())));

        Assert.Empty(Submissions());                                 // the row and its audit row are kept together or not at all
        Assert.Empty(Audit(AttemptService.SubmitAction));
    }

    [Fact]
    public async Task Submissions_sent_at_the_same_time_get_different_numbers()
    {
        var lab = await PublishedAsync();
        var attempt = await StartedAsync(lab);

        var results = await Task.WhenAll(Enumerable.Range(0, 6)
            .Select(n => Task.Run(() => _svc.SubmitAsync(_student, new SubmitRequest(attempt.AttemptId, 1, $"try {n}", Guid.NewGuid())))));

        Assert.All(results, r => Assert.True(r.Succeeded, $"refused: {r.Error}"));
        Assert.Equal([1, 2, 3, 4, 5, 6], results.Select(r => r.Receipt!.SubmissionNumber).Order());
        Assert.Equal(6, Submissions().Count);
        Assert.Equal(6, Audit(AttemptService.SubmitAction).Count);
    }

    [Fact]
    public async Task The_same_key_sent_at_the_same_time_makes_one_submission()
    {
        var lab = await PublishedAsync();
        var attempt = await StartedAsync(lab);
        var key = Guid.NewGuid();

        var results = await Task.WhenAll(Enumerable.Range(0, 6)
            .Select(_ => Task.Run(() => _svc.SubmitAsync(_student, new SubmitRequest(attempt.AttemptId, 1, "code", key)))));

        Assert.All(results, r => Assert.True(r.Succeeded, $"refused: {r.Error}"));
        Assert.Single(results.Select(r => r.Receipt).Distinct());
        Assert.Single(Submissions());
        Assert.Single(Audit(AttemptService.SubmitAction));
    }

    // ---- who may submit, and what is audited --------------------------------------------------------

    [Fact]
    public async Task Nobody_signed_in_a_teacher_and_an_administrator_are_refused()
    {
        var lab = await PublishedAsync();
        var attempt = await StartedAsync(lab);
        var request = new SubmitRequest(attempt.AttemptId, 1, "x", Guid.NewGuid());

        await Assert.ThrowsAsync<NotAuthorizedException>(() => _svc.SubmitAsync(null, request));
        await Assert.ThrowsAsync<NotAuthorizedException>(() => _svc.SubmitAsync(_teacher, request));
        await Assert.ThrowsAsync<NotAuthorizedException>(() => _svc.SubmitAsync(_admin, request));
        Assert.Empty(Submissions());
        Assert.NotEmpty(Audit(AttemptService.SubmitAction));   // the Guard's own refusal rows, under this action
        Assert.All(Audit(AttemptService.SubmitAction), e => Assert.Equal(AuditOutcome.Refused, e.Outcome));
    }

    [Fact]
    public async Task A_deactivated_student_is_refused()
    {
        var lab = await PublishedAsync();
        var attempt = await StartedAsync(lab);
        using (var db = _bed.Factory.Create())
        {
            db.Users.Single(u => u.Id == _student.UserId).Status = UserStatus.Deactivated;
            db.SaveChanges();
        }

        await Assert.ThrowsAsync<NotAuthorizedException>(() => _svc.SubmitAsync(_student, new SubmitRequest(attempt.AttemptId, 1, "x", Guid.NewGuid())));
        Assert.Empty(Submissions());
    }

    [Fact]
    public async Task An_empty_key_or_missing_code_is_a_programming_error()
    {
        var lab = await PublishedAsync();
        var attempt = await StartedAsync(lab);

        await Assert.ThrowsAsync<ArgumentException>(() => _svc.SubmitAsync(_student, new SubmitRequest(attempt.AttemptId, 1, "x", Guid.Empty)));
        await Assert.ThrowsAsync<ArgumentNullException>(() => _svc.SubmitAsync(_student, new SubmitRequest(attempt.AttemptId, 1, null!, Guid.NewGuid())));
        Assert.Empty(Submissions());
    }

    [Fact]
    public async Task A_new_submission_writes_one_succeeded_audit_row_naming_it()
    {
        var lab = await PublishedAsync(questions: 2);
        var attempt = await StartedAsync(lab);
        _bed.Clock.Advance(TimeSpan.FromMinutes(4));

        await SubmittedAsync(attempt.AttemptId, 2, "x");
        var receipt = await SubmittedAsync(attempt.AttemptId, 2, "y");

        var audit = Audit(AttemptService.SubmitAction);
        Assert.Equal(2, audit.Count);
        var last = audit[^1];
        Assert.Equal((Start.AddMinutes(4), (long?)_student.UserId, "Submission", receipt.SubmissionId.ToString(System.Globalization.CultureInfo.InvariantCulture), AuditOutcome.Succeeded),
            (last.OccurredUtc, last.ActorUserId, last.TargetType, last.TargetId, last.Outcome));
        Assert.Equal($"attempt {attempt.AttemptId}, question 2, number 2", last.Details);
        Assert.DoesNotContain("y", last.Details!.Split(' '));   // never the code
    }

    [Fact]
    public async Task Ended_and_limit_refusals_write_a_refused_audit_row_and_other_refusals_none()
    {
        var lab = await PublishedAsync(max: 1, closes: Start.AddDays(1), limit: 30);
        var attempt = await StartedAsync(lab);
        var key = Guid.NewGuid();
        await SubmittedAsync(attempt.AttemptId, 1, "only", key);

        await AssertRefusedAsync(attempt.AttemptId, 1, "again", SubmitError.LimitReached);
        await AssertRefusedAsync(attempt.AttemptId + 1000, 1, "x", SubmitError.NotFound);
        await AssertRefusedAsync(attempt.AttemptId, 1, "other", SubmitError.KeyReused, key);
        await AssertRefusedAsync(attempt.AttemptId, 1, new string('a', QuestionRules.MaxCodeLength + 1), SubmitError.CodeTooLong);
        _bed.Clock.Advance(TimeSpan.FromMinutes(30));
        await AssertRefusedAsync(attempt.AttemptId, 1, "late", SubmitError.Ended);

        var refused = Audit(AttemptService.SubmitAction).Where(e => e.Outcome == AuditOutcome.Refused).ToList();
        Assert.Equal(["question 1: limit reached", "question 1: ended"], refused.Select(e => e.Details));
        Assert.All(refused, e => Assert.Equal(("Attempt", attempt.AttemptId.ToString(System.Globalization.CultureInfo.InvariantCulture)), (e.TargetType, e.TargetId)));
    }
}
