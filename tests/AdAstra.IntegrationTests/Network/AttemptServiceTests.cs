using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Application.Execution;
using AdAstra.Application.Network;
using AdAstra.Domain;
using AdAstra.IntegrationTests.Academic;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static AdAstra.IntegrationTests.Academic.AcademicTestBed;

namespace AdAstra.IntegrationTests.Network;

/// <summary>
/// P6 plan step 5 (s95): start attempt, the first student data the host writes, on a real SQLite file. Rules under test:
/// <list type="bullet">
/// <item>Only an assessment the student is given (the same rule as "my assessments": Published, a class of an Active
/// term they are enrolled in). Anything else, a draft or an unknown id included, is one answer: NotFound.</item>
/// <item>The window is the student's own (<see cref="AccommodationRules.Effective"/>): before its opening = NotOpenYet
/// (the opening moment counts as open); at or after its closing = Ended; a Closed assessment = Ended.</item>
/// <item>The host records the start (its own clock) and the deadline once: the earlier of start + own time limit and
/// the own closing time; none if neither exists.</item>
/// <item>One attempt per student and assessment: a second call resumes it with the start and deadline it has; a resume
/// at or after the deadline, or of an attempt that is no longer in progress, is Ended.</item>
/// <item>Students only (<see cref="Permission.TakeAssessments"/>). A new attempt writes one audit row; a resume and a
/// window refusal write none.</item>
/// </list>
/// Windows and accommodations are written straight into their tables (P05 tests who may set them). Placeholder names only.
/// </summary>
[Trait("Category", "Integration")]
public sealed class AttemptServiceTests : IDisposable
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

    public AttemptServiceTests()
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

    private DateTime Now => _bed.Clock.GetUtcNow().UtcDateTime;
    private static DateTime Start => T0.UtcDateTime;

    // ---- helpers -----------------------------------------------------------------------------------

    private void Enrol(long section, Actor student) =>
        Assert.True(_bed.Service.EnrolAsync(_admin, section, student.UserId).GetAwaiter().GetResult().Succeeded);

    private async Task<long> DraftAsync(string title) =>
        (await _assessments.CreateAsync(_teacher, new(title, "Do it.", AssessmentMode.Exam, null, 0m, FeedbackRelease.Immediately))).Id!.Value;

    /// <summary>Published, one question with one visible and one hidden test.</summary>
    private async Task<long> PublishedAsync(string title = "Loops lab")
    {
        var question = (await _questions.CreateAsync(_teacher, new(title + " q", "Print 1.", "# start", "python", QuestionDifficulty.Easy, "", false, ScoringMode.PartialCredit, "print(1)"))).Id!.Value;
        Assert.True((await _tests.AddAsync(_teacher, question, new("", "1", false, ComparisonKind.Exact, 0, 0, 1m))).Succeeded);
        Assert.True((await _tests.AddAsync(_teacher, question, new("x", "1", true, ComparisonKind.Exact, 0, 0, 1m))).Succeeded);
        using (var db = _bed.Factory.Create())
        {
            db.Questions.Single(q => q.Id == question).IsReady = true;
            db.SaveChanges();
        }
        var id = await DraftAsync(title);
        Assert.True((await _assessments.AddQuestionAsync(_teacher, id, question, 4m)).Succeeded);
        var published = await _assessments.PublishAsync(_teacher, id);
        Assert.True(published.Succeeded, published.Error?.ToString());
        return id;
    }

    private void Window(long assessment, long section, DateTime? opens = null, DateTime? closes = null, int? limit = null)
    {
        using var db = _bed.Factory.Create();
        db.AssessmentSections.Add(new AssessmentSection
        {
            AssessmentId = assessment, SectionId = section, OpensUtc = opens, ClosesUtc = closes, TimeLimitMinutes = limit,
        });
        db.SaveChanges();
    }

    private void Accommodate(long assessment, Actor student, int extra = 0, DateTime? opens = null, DateTime? closes = null)
    {
        using var db = _bed.Factory.Create();
        db.Accommodations.Add(new Accommodation
        {
            AssessmentId = assessment, StudentUserId = student.UserId, ExtraMinutes = extra, OpensUtc = opens, ClosesUtc = closes,
        });
        db.SaveChanges();
    }

    private void SetStatus(long assessment, AssessmentStatus status)
    {
        using var db = _bed.Factory.Create();
        db.Assessments.Single(a => a.Id == assessment).Status = status;
        db.SaveChanges();
    }

    private async Task<long> OtherSectionAsync(string name)
    {
        var section = await _bed.Service.CreateSectionAsync(_admin, _ids.Term, _ids.Subject, name);
        Assert.True(section.Succeeded, section.Error?.ToString());
        return section.Id!.Value;
    }

    private async Task<AttemptResponse> StartedAsync(long assessment, Actor? who = null)
    {
        var result = await _svc.StartAsync(who ?? _student, assessment);
        Assert.True(result.Succeeded, $"refused: {result.Error}");
        return result.Attempt!;
    }

    private async Task AssertRefusedAsync(long assessment, StartAttemptError expected, Actor? who = null)
    {
        var result = await _svc.StartAsync(who ?? _student, assessment);
        Assert.Equal(expected, result.Error);
        Assert.Null(result.Attempt);
    }

    private List<Attempt> Attempts()
    {
        using var db = _bed.Factory.Create();
        return db.Attempts.AsNoTracking().OrderBy(a => a.Id).ToList();
    }

    private int AuditRows(string action)
    {
        using var db = _bed.Factory.Create();
        return db.AuditEvents.AsNoTracking().Count(e => e.Action == action);
    }

    // ---- acceptance --------------------------------------------------------------------------------

    [Fact]
    public async Task A_student_starts_an_open_timed_assessment_and_the_host_records_the_start_and_deadline()
    {
        var exam = await PublishedAsync("Loops lab");
        Window(exam, _ids.Section, Start.AddHours(-1), Start.AddHours(3), 45);

        var attempt = await StartedAsync(exam);

        Assert.Equal((exam, "Loops lab", "Do it.", AssessmentMode.Exam), (attempt.AssessmentId, attempt.Title, attempt.Instructions, attempt.Mode));
        Assert.Equal(Start, attempt.StartedUtc);
        Assert.Equal(Start.AddMinutes(45), attempt.DeadlineUtc);
        var question = Assert.Single(attempt.Questions);
        Assert.Equal(("Loops lab q", "# start", 4m), (question.Title, question.StarterCode, question.Points));
        Assert.Single(question.Tests.Visible);
        Assert.Equal(1, question.Tests.HiddenCount);

        var row = Assert.Single(Attempts());
        Assert.Equal((attempt.AttemptId, exam, _student.UserId, Start, Start.AddMinutes(45), AttemptStatus.InProgress, (DateTime?)null),
            (row.Id, row.AssessmentId, row.StudentUserId, row.StartedUtc, row.DeadlineUtc, row.Status, row.FinishedUtc));
    }

    // ---- the draft key (s103, owner-approved) --------------------------------------------------------
    // Lab Windows accounts are pooled, so the lab PC cannot key its encrypted drafts to the Windows user. The host makes
    // one random key per attempt, keeps it with the attempt and hands it only to the attempt's own student.

    private static byte[] KeyBytes(AttemptResponse attempt) => System.Buffers.Text.Base64Url.DecodeFromChars(attempt.DraftKey);

    [Fact]
    public async Task A_new_attempt_gets_a_random_32_byte_draft_key_that_the_host_keeps_with_the_attempt()
    {
        var exam = await PublishedAsync();
        Window(exam, _ids.Section, Start.AddHours(-1), Start.AddHours(3));

        var attempt = await StartedAsync(exam);

        var key = KeyBytes(attempt);
        Assert.Equal(32, key.Length);
        Assert.Contains(key, b => b != 0);
        Assert.Equal(key, Assert.Single(Attempts()).DraftKey);
    }

    [Fact]
    public async Task A_resumed_attempt_gives_back_the_same_draft_key()
    {
        var exam = await PublishedAsync();
        Window(exam, _ids.Section, Start.AddHours(-1), Start.AddHours(3));
        var first = await StartedAsync(exam);

        _bed.Clock.Advance(TimeSpan.FromMinutes(20));
        var again = await StartedAsync(exam);

        Assert.Equal(first.DraftKey, again.DraftKey);
    }

    [Fact]
    public async Task Every_attempt_has_its_own_draft_key()
    {
        var exam = await PublishedAsync("Loops lab");
        var other = await PublishedAsync("Arrays lab");
        Window(exam, _ids.Section, Start.AddHours(-1), Start.AddHours(3));
        Window(other, _ids.Section, Start.AddHours(-1), Start.AddHours(3));
        var classmate = _bed.Student();
        Enrol(_ids.Section, classmate);

        var keys = new[]
        {
            (await StartedAsync(exam)).DraftKey,
            (await StartedAsync(other)).DraftKey,
            (await StartedAsync(exam, classmate)).DraftKey,
        };

        Assert.Equal(3, keys.Distinct().Count());
    }

    [Fact]
    public async Task The_draft_key_is_not_written_into_the_audit_row()
    {
        var exam = await PublishedAsync();
        Window(exam, _ids.Section, Start.AddHours(-1), Start.AddHours(3));

        var attempt = await StartedAsync(exam);

        using var db = _bed.Factory.Create();
        var details = db.AuditEvents.AsNoTracking().Select(e => e.Details ?? "").ToList();
        var hex = Convert.ToHexString(KeyBytes(attempt));
        Assert.DoesNotContain(details, d => d.Contains(attempt.DraftKey, StringComparison.Ordinal) || d.Contains(hex, StringComparison.OrdinalIgnoreCase));
    }

    // ---- the deadline ------------------------------------------------------------------------------

    [Fact]
    public async Task The_closing_time_cuts_the_time_limit_short()
    {
        var lab = await PublishedAsync();
        Window(lab, _ids.Section, null, Start.AddMinutes(20), 45);

        Assert.Equal(Start.AddMinutes(20), (await StartedAsync(lab)).DeadlineUtc);
    }

    [Fact]
    public async Task Without_a_time_limit_the_deadline_is_the_closing_time()
    {
        var lab = await PublishedAsync();
        Window(lab, _ids.Section, null, Start.AddDays(2));

        Assert.Equal(Start.AddDays(2), (await StartedAsync(lab)).DeadlineUtc);
    }

    [Fact]
    public async Task Without_a_time_limit_or_a_closing_time_there_is_no_deadline()
    {
        var lab = await PublishedAsync();
        Window(lab, _ids.Section);

        var attempt = await StartedAsync(lab);

        Assert.Null(attempt.DeadlineUtc);
        Assert.Null(Assert.Single(Attempts()).DeadlineUtc);
    }

    [Fact]
    public async Task The_deadline_is_counted_from_the_hosts_own_clock_at_the_start()
    {
        var lab = await PublishedAsync();
        Window(lab, _ids.Section, Start.AddHours(-1), Start.AddDays(1), 30);
        _bed.Clock.Advance(TimeSpan.FromMinutes(17));

        var attempt = await StartedAsync(lab);

        Assert.Equal(Start.AddMinutes(17), attempt.StartedUtc);
        Assert.Equal(Start.AddMinutes(47), attempt.DeadlineUtc);
    }

    [Fact]
    public async Task Without_a_closing_time_the_deadline_is_the_start_plus_the_time_limit()
    {
        var lab = await PublishedAsync();
        Window(lab, _ids.Section, Start.AddHours(-1), null, 40);

        Assert.Equal(Start.AddMinutes(40), (await StartedAsync(lab)).DeadlineUtc);
    }

    [Fact]
    public async Task Extra_minutes_lengthen_the_time_limit()
    {
        var lab = await PublishedAsync();
        Window(lab, _ids.Section, null, Start.AddDays(1), 60);
        Accommodate(lab, _student, extra: 30);

        Assert.Equal(Start.AddMinutes(90), (await StartedAsync(lab)).DeadlineUtc);
    }

    [Fact]
    public async Task An_own_closing_time_cuts_the_deadline_even_when_the_class_closes_later()
    {
        var lab = await PublishedAsync();
        Window(lab, _ids.Section, null, Start.AddDays(1), 60);
        Accommodate(lab, _student, closes: Start.AddMinutes(25));

        Assert.Equal(Start.AddMinutes(25), (await StartedAsync(lab)).DeadlineUtc);
    }

    [Fact]
    public async Task Of_two_classes_the_window_that_closes_last_sets_the_deadline()
    {
        var other = await OtherSectionAsync("BSCS 1-B");
        Enrol(other, _student);
        var lab = await PublishedAsync();
        Window(lab, _ids.Section, null, Start.AddMinutes(10));
        Window(lab, other, null, Start.AddMinutes(50));

        Assert.Equal(Start.AddMinutes(50), (await StartedAsync(lab)).DeadlineUtc);
    }

    // ---- the window --------------------------------------------------------------------------------

    [Fact]
    public async Task Before_the_opening_time_the_start_is_refused_and_nothing_is_written()
    {
        var lab = await PublishedAsync();
        Window(lab, _ids.Section, Start.AddMinutes(1), Start.AddDays(1));

        await AssertRefusedAsync(lab, StartAttemptError.NotOpenYet);
        Assert.Empty(Attempts());
    }

    [Fact]
    public async Task The_opening_moment_itself_counts_as_open()
    {
        var lab = await PublishedAsync();
        Window(lab, _ids.Section, Start, Start.AddDays(1));

        Assert.Equal(Start, (await StartedAsync(lab)).StartedUtc);
    }

    [Fact]
    public async Task An_own_earlier_opening_lets_the_student_start_before_the_class()
    {
        var lab = await PublishedAsync();
        Window(lab, _ids.Section, Start.AddHours(1), Start.AddDays(1));
        Accommodate(lab, _student, opens: Start.AddMinutes(-5));

        Assert.True((await _svc.StartAsync(_student, lab)).Succeeded);
    }

    [Fact]
    public async Task At_or_after_the_closing_time_the_start_is_refused_as_ended()
    {
        var atClose = await PublishedAsync("At close");
        Window(atClose, _ids.Section, null, Start);
        var after = await PublishedAsync("After close");
        Window(after, _ids.Section, null, Start.AddMinutes(-1));

        await AssertRefusedAsync(atClose, StartAttemptError.Ended);
        await AssertRefusedAsync(after, StartAttemptError.Ended);
        Assert.Empty(Attempts());
    }

    [Fact]
    public async Task Extra_minutes_let_the_student_start_after_the_class_window_ended()
    {
        var lab = await PublishedAsync();
        Window(lab, _ids.Section, null, Start.AddMinutes(-10));
        Accommodate(lab, _student, extra: 30);

        Assert.Equal(Start.AddMinutes(20), (await StartedAsync(lab)).DeadlineUtc);
    }

    [Fact]
    public async Task A_closed_assessment_is_ended_even_inside_its_window()
    {
        var lab = await PublishedAsync();
        Window(lab, _ids.Section, null, Start.AddDays(1));
        SetStatus(lab, AssessmentStatus.Closed);

        await AssertRefusedAsync(lab, StartAttemptError.Ended);
    }

    // ---- not given to this student: one answer ----------------------------------------------------

    [Fact]
    public async Task A_draft_an_unknown_id_and_an_assessment_given_to_no_class_are_all_not_found()
    {
        var draft = await DraftAsync("Draft lab");
        Window(draft, _ids.Section);
        var nobodys = await PublishedAsync("Nobody's lab");

        await AssertRefusedAsync(draft, StartAttemptError.NotFound);
        await AssertRefusedAsync(nobodys, StartAttemptError.NotFound);
        await AssertRefusedAsync(999_999, StartAttemptError.NotFound);
        Assert.Empty(Attempts());
    }

    [Fact]
    public async Task An_assessment_of_another_class_is_not_found_but_its_own_students_may_start_it()
    {
        var other = await OtherSectionAsync("BSCS 1-B");
        var classmate = _bed.Student();
        Enrol(other, classmate);
        var theirs = await PublishedAsync("Their lab");
        Window(theirs, other);

        await AssertRefusedAsync(theirs, StartAttemptError.NotFound);
        Assert.True((await _svc.StartAsync(classmate, theirs)).Succeeded);
    }

    [Fact]
    public async Task A_class_of_an_archived_term_or_one_the_student_left_gives_nothing_to_start()
    {
        var lab = await PublishedAsync("Archived lab");
        Window(lab, _ids.Section);
        Assert.True((await _bed.Service.SetTermStatusAsync(_admin, _ids.Term, TermStatus.Archived)).Succeeded);
        await AssertRefusedAsync(lab, StartAttemptError.NotFound);

        var nextTerm = (await _bed.Service.CreateTermAsync(_admin, _ids.Year, "2nd Semester", D(2027, 1, 5), D(2027, 5, 20))).Id!.Value;
        var later = (await _bed.Service.CreateSectionAsync(_admin, nextTerm, _ids.Subject, "BSCS 1-A")).Id!.Value;
        Enrol(later, _student);
        var current = await PublishedAsync("Current lab");
        Window(current, later);
        Assert.True((await _bed.Service.UnenrolAsync(_admin, later, _student.UserId)).Succeeded);
        await AssertRefusedAsync(current, StartAttemptError.NotFound);
    }

    // ---- one attempt, resumed ----------------------------------------------------------------------

    [Fact]
    public async Task A_second_start_resumes_the_same_attempt_with_its_recorded_start_and_deadline()
    {
        var lab = await PublishedAsync();
        Window(lab, _ids.Section, null, Start.AddDays(1), 60);
        var first = await StartedAsync(lab);
        _bed.Clock.Advance(TimeSpan.FromMinutes(20));

        var again = await StartedAsync(lab);

        Assert.Equal((first.AttemptId, Start, Start.AddMinutes(60)), (again.AttemptId, again.StartedUtc, again.DeadlineUtc));
        Assert.Single(Attempts());
    }

    [Fact]
    public async Task A_resume_keeps_the_recorded_deadline_when_the_accommodation_changes_later()
    {
        var lab = await PublishedAsync();
        Window(lab, _ids.Section, null, Start.AddDays(1), 60);
        await StartedAsync(lab);
        Accommodate(lab, _student, extra: 30);

        Assert.Equal(Start.AddMinutes(60), (await StartedAsync(lab)).DeadlineUtc);
    }

    [Fact]
    public async Task A_resume_keeps_the_recorded_attempt_when_the_window_is_moved_after_the_start()
    {
        var lab = await PublishedAsync();
        Window(lab, _ids.Section, Start.AddHours(-1), Start.AddDays(1), 60);
        var first = await StartedAsync(lab);
        using (var db = _bed.Factory.Create())
        {
            // The teacher moves the class window to tomorrow after the student started (P05 allows it while published).
            var window = db.AssessmentSections.Single(w => w.AssessmentId == lab);
            window.OpensUtc = Start.AddDays(1);
            window.ClosesUtc = Start.AddDays(2);
            db.SaveChanges();
        }
        _bed.Clock.Advance(TimeSpan.FromMinutes(10));

        var again = await StartedAsync(lab);

        Assert.Equal((first.AttemptId, Start.AddMinutes(60)), (again.AttemptId, again.DeadlineUtc));
    }

    [Fact]
    public async Task A_resume_at_or_after_the_deadline_is_ended()
    {
        var lab = await PublishedAsync();
        Window(lab, _ids.Section, null, Start.AddDays(1), 30);
        await StartedAsync(lab);

        _bed.Clock.Advance(TimeSpan.FromMinutes(29));
        Assert.True((await _svc.StartAsync(_student, lab)).Succeeded);
        _bed.Clock.Advance(TimeSpan.FromMinutes(1));
        await AssertRefusedAsync(lab, StartAttemptError.Ended);
        Assert.Single(Attempts());
    }

    [Fact]
    public async Task A_finished_attempt_is_not_resumed()
    {
        var lab = await PublishedAsync();
        Window(lab, _ids.Section);
        await StartedAsync(lab);
        _bed.Clock.Advance(TimeSpan.FromMinutes(1));
        using (var db = _bed.Factory.Create())
        {
            var row = db.Attempts.Single();
            row.Status = AttemptStatus.Finished;
            row.FinishedUtc = Now;
            db.SaveChanges();
        }

        await AssertRefusedAsync(lab, StartAttemptError.Ended);
    }

    [Fact]
    public async Task A_resume_after_the_assessment_was_closed_is_ended()
    {
        var lab = await PublishedAsync();
        Window(lab, _ids.Section);
        await StartedAsync(lab);
        SetStatus(lab, AssessmentStatus.Closed);

        await AssertRefusedAsync(lab, StartAttemptError.Ended);
    }

    [Fact]
    public async Task Two_students_get_two_attempts()
    {
        var classmate = _bed.Student();
        Enrol(_ids.Section, classmate);
        var lab = await PublishedAsync();
        Window(lab, _ids.Section);

        var mine = await StartedAsync(lab);
        var theirs = await StartedAsync(lab, classmate);

        Assert.NotEqual(mine.AttemptId, theirs.AttemptId);
        Assert.Equal([_student.UserId, classmate.UserId], Attempts().Select(a => a.StudentUserId));
    }

    [Fact]
    public async Task Starts_sent_at_the_same_time_end_with_one_attempt()
    {
        var lab = await PublishedAsync();
        Window(lab, _ids.Section);

        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Task.Run(() => _svc.StartAsync(_student, lab))));

        Assert.All(results, r => Assert.True(r.Succeeded, $"refused: {r.Error}"));
        Assert.Single(results.Select(r => r.Attempt!.AttemptId).Distinct());
        Assert.Single(Attempts());
    }

    /// <summary>
    /// Makes the race happen on every run: the service's second database context (the one that inserts the attempt)
    /// is handed out only after another start's row has been written, as if that request won by a hair.
    /// </summary>
    private sealed class LosesTheRaceFactory(AdAstra.Application.Data.IAppDbContextFactory inner, Action winner)
        : AdAstra.Application.Data.IAppDbContextFactory
    {
        private int _created;

        public AdAstra.Application.Data.IAppDbContext Create()
        {
            if (++_created == 2) winner();
            return inner.Create();
        }
    }

    [Fact]
    public async Task A_start_that_loses_the_race_returns_the_winners_attempt_and_writes_no_audit_row()
    {
        var lab = await PublishedAsync();
        Window(lab, _ids.Section, null, Start.AddDays(1), 60);
        long winnerId = 0;
        var racing = new LosesTheRaceFactory(_bed.Factory, () =>
        {
            using var db = _bed.Factory.Create();
            var row = new Attempt { AssessmentId = lab, StudentUserId = _student.UserId, StartedUtc = Start.AddSeconds(-1), DeadlineUtc = Start.AddMinutes(59) };
            db.Attempts.Add(row);
            db.SaveChanges();
            winnerId = row.Id;
        });
        var svc = new AttemptService(racing, new Guard(_bed.Factory, _bed.Clock), _bed.Clock);

        var result = await svc.StartAsync(_student, lab);

        Assert.True(result.Succeeded, $"refused: {result.Error}");
        Assert.Equal((winnerId, Start.AddSeconds(-1), Start.AddMinutes(59)), (result.Attempt!.AttemptId, result.Attempt.StartedUtc, result.Attempt.DeadlineUtc));
        Assert.Single(Attempts());
        Assert.Equal(0, AuditRows(AttemptService.StartAction));
    }

    // ---- who may start, and what is audited --------------------------------------------------------

    [Fact]
    public async Task Nobody_signed_in_a_teacher_and_an_administrator_are_refused()
    {
        var lab = await PublishedAsync();
        Window(lab, _ids.Section);

        await Assert.ThrowsAsync<NotAuthorizedException>(() => _svc.StartAsync(null, lab));
        await Assert.ThrowsAsync<NotAuthorizedException>(() => _svc.StartAsync(_teacher, lab));
        await Assert.ThrowsAsync<NotAuthorizedException>(() => _svc.StartAsync(_admin, lab));
        Assert.Empty(Attempts());
    }

    [Fact]
    public async Task A_deactivated_student_is_refused()
    {
        var lab = await PublishedAsync();
        Window(lab, _ids.Section);
        using (var db = _bed.Factory.Create())
        {
            db.Users.Single(u => u.Id == _student.UserId).Status = UserStatus.Deactivated;
            db.SaveChanges();
        }

        await Assert.ThrowsAsync<NotAuthorizedException>(() => _svc.StartAsync(_student, lab));
        Assert.Empty(Attempts());
    }

    [Fact]
    public async Task A_new_attempt_writes_one_audit_row_a_resume_and_a_window_refusal_none()
    {
        var lab = await PublishedAsync();
        Window(lab, _ids.Section);
        var later = await PublishedAsync("Later lab");
        Window(later, _ids.Section, Start.AddDays(1));

        var attempt = await StartedAsync(lab);
        await StartedAsync(lab);
        await AssertRefusedAsync(later, StartAttemptError.NotOpenYet);

        using var db = _bed.Factory.Create();
        var row = Assert.Single(db.AuditEvents.AsNoTracking().Where(e => e.Action == AttemptService.StartAction).ToList());
        Assert.Equal((_student.UserId, AuditOutcome.Succeeded, "Assessment", lab.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            (row.ActorUserId, row.Outcome, row.TargetType, row.TargetId));
        Assert.Contains($"attempt {attempt.AttemptId}", row.Details);
    }

    [Fact]
    public async Task A_failed_audit_write_takes_the_new_attempt_back_with_it()
    {
        var lab = await PublishedAsync();
        Window(lab, _ids.Section);
        using (var db = _bed.Factory.Create())
            db.Database.ExecuteSqlRaw("CREATE TRIGGER no_start_audit BEFORE INSERT ON AuditEvents WHEN NEW.Action = 'StartAttempt' BEGIN SELECT RAISE(ABORT, 'audit write refused'); END;");

        await Assert.ThrowsAnyAsync<Exception>(() => _svc.StartAsync(_student, lab));

        Assert.Empty(Attempts());                                    // no attempt without its audit row, so no half-started exam
        Assert.Equal(0, AuditRows(AttemptService.StartAction));
    }

    [Fact]
    public async Task A_guard_refusal_writes_one_refused_audit_row()
    {
        var lab = await PublishedAsync();
        Window(lab, _ids.Section);

        await Assert.ThrowsAsync<NotAuthorizedException>(() => _svc.StartAsync(_teacher, lab));

        Assert.Equal(1, AuditRows(AttemptService.StartAction));
    }
}
