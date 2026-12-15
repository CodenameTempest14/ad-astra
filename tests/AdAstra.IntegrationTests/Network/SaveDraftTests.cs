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
/// P6 plan step 5 (s96): save draft, the host keeping a student's code between autosaves, on a real SQLite file. Rules
/// under test:
/// <list type="bullet">
/// <item>Only the student's OWN attempt, still given to them (the same rule as a resume). Anything else, an unknown
/// attempt or a question position the attempt does not have included, is one answer: NotFound.</item>
/// <item>Only while the attempt is in progress, before its STORED deadline, and the assessment not closed: else Ended.
/// A window moved after the start changes nothing (as for a resume).</item>
/// <item>At most <see cref="QuestionRules.MaxCodeLength"/> characters: else CodeTooLong. Empty code is a draft too.</item>
/// <item>One row per question of the attempt, overwritten; its time is the host's clock. A row written a moment before
/// the save's own insert (a second save of the same question) is overwritten, not a crash.</item>
/// <item>Students only (<see cref="Permission.TakeAssessments"/>). A save writes no audit row; a Guard refusal writes its own.</item>
/// </list>
/// Windows are written straight into their table (P05 tests who may set them). Placeholder names only.
/// </summary>
[Trait("Category", "Integration")]
public sealed class SaveDraftTests : IDisposable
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

    public SaveDraftTests()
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

    /// <summary>Published with <paramref name="questions"/> questions, given to the class with the window asked for.</summary>
    private async Task<long> PublishedAsync(string title = "Loops lab", int questions = 1, DateTime? closes = null, int? limit = null)
    {
        var id = (await _assessments.CreateAsync(_teacher, new(title, "Do it.", AssessmentMode.Exam, null, 0m, FeedbackRelease.Immediately))).Id!.Value;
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

    private async Task<DraftSavedResponse> SavedAsync(long attempt, int position, string code, Actor? who = null)
    {
        var result = await _svc.SaveDraftAsync(who ?? _student, new SaveDraftRequest(attempt, position, code));
        Assert.True(result.Succeeded, $"refused: {result.Error}");
        return result.Saved!;
    }

    private async Task AssertRefusedAsync(long attempt, int position, string code, SaveDraftError expected, Actor? who = null)
    {
        var result = await _svc.SaveDraftAsync(who ?? _student, new SaveDraftRequest(attempt, position, code));
        Assert.Equal(expected, result.Error);
        Assert.Null(result.Saved);
    }

    private List<Draft> Drafts()
    {
        using var db = _bed.Factory.Create();
        return db.Drafts.AsNoTracking().OrderBy(d => d.AttemptId).ThenBy(d => d.AssessmentQuestionId).ToList();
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

    private int AuditRows(string action)
    {
        using var db = _bed.Factory.Create();
        return db.AuditEvents.AsNoTracking().Count(e => e.Action == action);
    }

    // ---- acceptance --------------------------------------------------------------------------------

    [Fact]
    public async Task A_student_saves_a_draft_and_the_host_keeps_it_with_its_own_time()
    {
        var lab = await PublishedAsync();
        var attempt = await StartedAsync(lab);
        _bed.Clock.Advance(TimeSpan.FromMinutes(3));
        var position = Assert.Single(attempt.Questions).Position;

        var saved = await SavedAsync(attempt.AttemptId, position, "print(1)\n");

        Assert.Equal(Start.AddMinutes(3), saved.SavedUtc);
        var row = Assert.Single(Drafts());
        Assert.Equal((attempt.AttemptId, QuestionRowId(lab, position), "print(1)\n", Start.AddMinutes(3)),
            (row.AttemptId, row.AssessmentQuestionId, row.Code, row.SavedUtc));
    }

    [Fact]
    public async Task A_second_save_of_the_same_question_overwrites_the_first()
    {
        var lab = await PublishedAsync();
        var attempt = await StartedAsync(lab);
        await SavedAsync(attempt.AttemptId, 1, "first");
        _bed.Clock.Advance(TimeSpan.FromSeconds(30));

        var saved = await SavedAsync(attempt.AttemptId, 1, "second");

        Assert.Equal(Start.AddSeconds(30), saved.SavedUtc);
        var row = Assert.Single(Drafts());
        Assert.Equal(("second", Start.AddSeconds(30)), (row.Code, row.SavedUtc));
    }

    [Fact]
    public async Task Each_question_keeps_its_own_draft()
    {
        var lab = await PublishedAsync(questions: 2);
        var attempt = await StartedAsync(lab);
        Assert.Equal([1, 2], attempt.Questions.Select(q => q.Position));

        await SavedAsync(attempt.AttemptId, 1, "one");
        await SavedAsync(attempt.AttemptId, 2, "two");
        await SavedAsync(attempt.AttemptId, 1, "one again");

        Assert.Equal([(QuestionRowId(lab, 1), "one again"), (QuestionRowId(lab, 2), "two")],
            Drafts().Select(d => (d.AssessmentQuestionId, d.Code)));
    }

    [Fact]
    public async Task A_draft_is_kept_against_the_question_of_the_attempts_own_assessment()
    {
        var first = await PublishedAsync("First lab");
        var second = await PublishedAsync("Second lab");
        await StartedAsync(first);
        var attempt = await StartedAsync(second);

        await SavedAsync(attempt.AttemptId, 1, "x");

        Assert.Equal(QuestionRowId(second, 1), Assert.Single(Drafts()).AssessmentQuestionId);
    }

    [Fact]
    public async Task Empty_code_is_kept_as_a_draft()
    {
        var lab = await PublishedAsync();
        var attempt = await StartedAsync(lab);
        await SavedAsync(attempt.AttemptId, 1, "something");

        await SavedAsync(attempt.AttemptId, 1, "");

        Assert.Equal("", Assert.Single(Drafts()).Code);
    }

    // ---- whose attempt, which question: one answer -------------------------------------------------

    [Fact]
    public async Task An_unknown_attempt_is_not_found()
    {
        var lab = await PublishedAsync();
        var attempt = await StartedAsync(lab);

        await AssertRefusedAsync(attempt.AttemptId + 1000, 1, "x", SaveDraftError.NotFound);
        Assert.Empty(Drafts());
    }

    [Fact]
    public async Task Another_students_attempt_is_not_found_and_their_draft_is_untouched()
    {
        var classmate = _bed.Student();
        Enrol(_ids.Section, classmate);
        var lab = await PublishedAsync();
        await StartedAsync(lab);
        var theirs = await StartedAsync(lab, classmate);
        await SavedAsync(theirs.AttemptId, 1, "their code", classmate);

        await AssertRefusedAsync(theirs.AttemptId, 1, "overwritten", SaveDraftError.NotFound);

        Assert.Equal("their code", Assert.Single(Drafts()).Code);
    }

    [Fact]
    public async Task A_question_position_the_attempt_does_not_have_is_not_found()
    {
        var lab = await PublishedAsync(questions: 2);
        var attempt = await StartedAsync(lab);

        await AssertRefusedAsync(attempt.AttemptId, 0, "x", SaveDraftError.NotFound);
        await AssertRefusedAsync(attempt.AttemptId, 3, "x", SaveDraftError.NotFound);
        await AssertRefusedAsync(attempt.AttemptId, -1, "x", SaveDraftError.NotFound);
        Assert.Empty(Drafts());
    }

    [Fact]
    public async Task A_student_who_left_the_class_can_no_longer_save()
    {
        var lab = await PublishedAsync();
        var attempt = await StartedAsync(lab);
        Assert.True((await _bed.Service.UnenrolAsync(_admin, _ids.Section, _student.UserId)).Succeeded);

        await AssertRefusedAsync(attempt.AttemptId, 1, "x", SaveDraftError.NotFound);
        Assert.Empty(Drafts());
    }

    // ---- the attempt must still be running ---------------------------------------------------------

    [Fact]
    public async Task At_or_after_the_stored_deadline_the_save_is_refused_and_the_last_draft_stays()
    {
        var lab = await PublishedAsync(closes: Start.AddDays(1), limit: 30);
        var attempt = await StartedAsync(lab);

        _bed.Clock.Advance(TimeSpan.FromMinutes(29));
        await SavedAsync(attempt.AttemptId, 1, "in time");
        _bed.Clock.Advance(TimeSpan.FromMinutes(1));
        await AssertRefusedAsync(attempt.AttemptId, 1, "too late", SaveDraftError.Ended);

        Assert.Equal("in time", Assert.Single(Drafts()).Code);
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

        await AssertRefusedAsync(attempt.AttemptId, 1, "x", SaveDraftError.Ended);
    }

    [Fact]
    public async Task A_save_still_works_when_the_window_is_moved_after_the_start()
    {
        var lab = await PublishedAsync(closes: Start.AddDays(1), limit: 60);
        var attempt = await StartedAsync(lab);
        using (var db = _bed.Factory.Create())
        {
            // The teacher moves the class window to tomorrow after the student started (P05 allows it while published).
            var window = db.AssessmentSections.Single(w => w.AssessmentId == lab);
            window.OpensUtc = Start.AddDays(1);
            window.ClosesUtc = Start.AddDays(2);
            db.SaveChanges();
        }

        await SavedAsync(attempt.AttemptId, 1, "still working");
    }

    [Fact]
    public async Task A_finished_or_timed_out_attempt_refuses_a_save()
    {
        var lab = await PublishedAsync();
        var attempt = await StartedAsync(lab);
        _bed.Clock.Advance(TimeSpan.FromMinutes(1));

        SetAttempt(attempt.AttemptId, AttemptStatus.Finished);
        await AssertRefusedAsync(attempt.AttemptId, 1, "x", SaveDraftError.Ended);
        SetAttempt(attempt.AttemptId, AttemptStatus.TimedOut);
        await AssertRefusedAsync(attempt.AttemptId, 1, "x", SaveDraftError.Ended);
        Assert.Empty(Drafts());
    }

    [Fact]
    public async Task A_closed_assessment_refuses_a_save()
    {
        var lab = await PublishedAsync();
        var attempt = await StartedAsync(lab);
        SetStatus(lab, AssessmentStatus.Closed);

        await AssertRefusedAsync(attempt.AttemptId, 1, "x", SaveDraftError.Ended);
        Assert.Empty(Drafts());
    }

    // ---- size ---------------------------------------------------------------------------------------

    [Fact]
    public async Task Code_up_to_the_limit_is_kept_and_one_character_more_is_refused()
    {
        var lab = await PublishedAsync();
        var attempt = await StartedAsync(lab);
        var atLimit = new string('a', QuestionRules.MaxCodeLength);

        await SavedAsync(attempt.AttemptId, 1, atLimit);
        await AssertRefusedAsync(attempt.AttemptId, 1, atLimit + "b", SaveDraftError.CodeTooLong);

        Assert.Equal(atLimit, Assert.Single(Drafts()).Code);
    }

    // ---- two saves at once --------------------------------------------------------------------------

    /// <summary>
    /// Makes the collision happen on every run: the database context the service inserts the draft with is handed out
    /// only after another save's row for the same question has been written, as if that request won by a hair.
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

    [Fact]
    public async Task A_save_that_meets_a_row_written_a_moment_earlier_overwrites_it()
    {
        var lab = await PublishedAsync();
        var attempt = await StartedAsync(lab);
        var question = QuestionRowId(lab, 1);
        var racing = new RowAppearsFactory(_bed.Factory, 2, () =>
        {
            using var db = _bed.Factory.Create();
            db.Drafts.Add(new Draft { AttemptId = attempt.AttemptId, AssessmentQuestionId = question, Code = "the other save", SavedUtc = Start });
            db.SaveChanges();
        });
        _bed.Clock.Advance(TimeSpan.FromSeconds(5));
        var svc = new AttemptService(racing, new Guard(_bed.Factory, _bed.Clock), _bed.Clock);

        var result = await svc.SaveDraftAsync(_student, new SaveDraftRequest(attempt.AttemptId, 1, "mine"));

        Assert.True(result.Succeeded, $"refused: {result.Error}");
        var row = Assert.Single(Drafts());
        Assert.Equal(("mine", Start.AddSeconds(5)), (row.Code, row.SavedUtc));
    }

    [Fact]
    public async Task Saves_sent_at_the_same_time_leave_one_row()
    {
        var lab = await PublishedAsync();
        var attempt = await StartedAsync(lab);

        var results = await Task.WhenAll(Enumerable.Range(0, 6)
            .Select(n => Task.Run(() => _svc.SaveDraftAsync(_student, new SaveDraftRequest(attempt.AttemptId, 1, $"save {n}")))));

        Assert.All(results, r => Assert.True(r.Succeeded, $"refused: {r.Error}"));
        Assert.StartsWith("save ", Assert.Single(Drafts()).Code);
    }

    // ---- who may save, and what is audited ----------------------------------------------------------

    [Fact]
    public async Task Nobody_signed_in_a_teacher_and_an_administrator_are_refused()
    {
        var lab = await PublishedAsync();
        var attempt = await StartedAsync(lab);
        var request = new SaveDraftRequest(attempt.AttemptId, 1, "x");

        await Assert.ThrowsAsync<NotAuthorizedException>(() => _svc.SaveDraftAsync(null, request));
        await Assert.ThrowsAsync<NotAuthorizedException>(() => _svc.SaveDraftAsync(_teacher, request));
        await Assert.ThrowsAsync<NotAuthorizedException>(() => _svc.SaveDraftAsync(_admin, request));
        Assert.Empty(Drafts());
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

        await Assert.ThrowsAsync<NotAuthorizedException>(() => _svc.SaveDraftAsync(_student, new SaveDraftRequest(attempt.AttemptId, 1, "x")));
        Assert.Empty(Drafts());
    }

    [Fact]
    public async Task A_save_writes_no_audit_row_and_a_guard_refusal_writes_one()
    {
        var lab = await PublishedAsync();
        var attempt = await StartedAsync(lab);

        await SavedAsync(attempt.AttemptId, 1, "x");
        await SavedAsync(attempt.AttemptId, 1, "y");
        Assert.Equal(0, AuditRows(AttemptService.SaveDraftAction));

        await Assert.ThrowsAsync<NotAuthorizedException>(() => _svc.SaveDraftAsync(_teacher, new SaveDraftRequest(attempt.AttemptId, 1, "z")));
        Assert.Equal(1, AuditRows(AttemptService.SaveDraftAction));
    }

    [Fact]
    public async Task A_save_does_not_change_the_attempt()
    {
        var lab = await PublishedAsync(closes: Start.AddDays(1), limit: 60);
        var attempt = await StartedAsync(lab);
        _bed.Clock.Advance(TimeSpan.FromMinutes(10));

        await SavedAsync(attempt.AttemptId, 1, "x");

        using var db = _bed.Factory.Create();
        var row = db.Attempts.AsNoTracking().Single();
        Assert.Equal((Start, Start.AddMinutes(60), AttemptStatus.InProgress), (row.StartedUtc, row.DeadlineUtc, row.Status));
    }
}
