using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Application.Execution;
using AdAstra.Application.Network;
using AdAstra.Domain;
using AdAstra.IntegrationTests.Academic;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using static AdAstra.IntegrationTests.Academic.AcademicTestBed;

namespace AdAstra.IntegrationTests.Network;

/// <summary>
/// P06-10 (s99): the grading worker's service, on a real SQLite file with a fake runner (the engine itself is P3's).
/// Rules under test:
/// <list type="bullet">
/// <item>The oldest Queued submission goes Grading and is graded against EVERY frozen test, hidden ones included; one
/// result row per test (Outcome and Verdict names); never the live bank tests.</item>
/// <item>Score = <see cref="ScoreCalculator"/> (frozen mode, question points, frozen weights) x
/// <see cref="SubmissionRules.ScoreFactor"/> (assessment penalty, submission number), rounded to 2 decimals.</item>
/// <item>Status Graded, GradedUtc (host clock), Score and the results are written in ONE transaction; a crash in the middle leaves a Queued row and no result rows.</item>
/// <item>Ad Astra's own failure (InternalError) is not the student's: the row goes back to Queued, nothing is graded.</item>
/// <item>A build failure is found on the first test and fails every test without running the rest.</item>
/// <item>A row left in Grading by a crash goes back to Queued at start-up.</item>
/// <item>Two workers never grade the same row twice.</item>
/// </list>
/// </summary>
[Trait("Category", "Integration")]
public sealed partial class GradingTests : IDisposable
{
    private readonly AcademicTestBed _bed = new();
    private readonly QuestionService _questions;
    private readonly TestCaseService _tests;
    private readonly AssessmentService _assessments;
    private readonly AttemptService _attempts;
    private readonly FakeRunner _runner = new();
    private readonly GradingService _svc;
    private readonly Actor _teacher;
    private readonly Actor _student;
    private readonly (long Year, long Term, long Subject, long Section) _ids;

    public GradingTests()
    {
        var guard = new Guard(_bed.Factory, _bed.Clock);
        _questions = new QuestionService(_bed.Factory, guard, _bed.Clock);
        _tests = new TestCaseService(_bed.Factory, guard, _bed.Clock);
        _assessments = new AssessmentService(_bed.Factory, guard, _bed.Clock);
        _attempts = new AttemptService(_bed.Factory, guard, _bed.Clock);
        _svc = new GradingService(_bed.Factory, _runner, _bed.Clock, NullLogger<GradingService>.Instance);
        var admin = _bed.Admin();
        _teacher = _bed.Teacher();
        _student = _bed.Student();
        _ids = _bed.BuildBasicAsync(admin).GetAwaiter().GetResult();
        Assert.True(_bed.Service.AssignTeacherAsync(admin, _ids.Section, _teacher.UserId).GetAwaiter().GetResult().Succeeded);
        Assert.True(_bed.Service.EnrolAsync(admin, _ids.Section, _student.UserId).GetAwaiter().GetResult().Succeeded);
    }

    public void Dispose() => _bed.Dispose();

    /// <summary>A runner that answers from a function of the request and remembers every request.</summary>
    private sealed class FakeRunner : IHiddenTestRunner
    {
        public List<ExecutionRequest> Requests { get; } = [];
        public Func<ExecutionRequest, ExecutionResult> Answer { get; set; } = r => Ok(r.StandardInput);
        public Action? OnRun { get; set; }

        public Func<Task>? Pause { get; set; }
        private int _inFlight;
        public int MaxInFlight { get; private set; }

        public async Task<ExecutionResult> RunAsync(ExecutionRequest request, CancellationToken ct = default)
        {
            lock (Requests) Requests.Add(request);
            var now = Interlocked.Increment(ref _inFlight);
            lock (Requests) MaxInFlight = Math.Max(MaxInFlight, now);
            try
            {
                OnRun?.Invoke();
                if (Pause is not null) await Pause();
                return Answer(request);
            }
            finally { Interlocked.Decrement(ref _inFlight); }
        }
    }

    private static ExecutionResult Ok(string stdout) => new(ExecutionOutcome.Success, "", stdout, "", 0, TimeSpan.Zero, TimeSpan.Zero);
    private static ExecutionResult Of(ExecutionOutcome o) => new(o, "", "", "", null, TimeSpan.Zero, TimeSpan.Zero);

    /// <summary>One question of 10 points with the tests given as (input, expected, hidden, weight); the program under test echoes its input.</summary>
    private async Task<(long Attempt, long Row)> StartedAsync(IEnumerable<(string Input, string Expected, bool Hidden, decimal Weight)> tests,
        ScoringMode mode = ScoringMode.PartialCredit, decimal penalty = 0m, decimal points = 10m)
    {
        var id = (await _assessments.CreateAsync(_teacher, new("Grading lab", "Do it.", AssessmentMode.Exam, null, penalty, FeedbackRelease.Immediately))).Id!.Value;
        var question = (await _questions.CreateAsync(_teacher, new("Echo", "Echo.", "# start", "python", QuestionDifficulty.Easy, "", false, mode, "print(input())"))).Id!.Value;
        foreach (var t in tests)
            Assert.True((await _tests.AddAsync(_teacher, question, new(t.Input, t.Expected, t.Hidden, ComparisonKind.Exact, 0, 0, t.Weight))).Succeeded);
        using (var db = _bed.Factory.Create())
        {
            db.Questions.Single(q => q.Id == question).IsReady = true;
            db.SaveChanges();
        }
        Assert.True((await _assessments.AddQuestionAsync(_teacher, id, question, points)).Succeeded);
        Assert.True((await _assessments.PublishAsync(_teacher, id)).Succeeded);
        using (var db = _bed.Factory.Create())
        {
            db.AssessmentSections.Add(new AssessmentSection { AssessmentId = id, SectionId = _ids.Section });
            db.SaveChanges();
        }
        var attempt = (await _attempts.StartAsync(_student, id)).Attempt!.AttemptId;
        long row;
        using (var db = _bed.Factory.Create()) row = db.AssessmentQuestions.Single(q => q.AssessmentId == id).Id;
        return (attempt, row);
    }

    private async Task<long> QueueAsync(long attempt, long row, string code = "print(input())")
    {
        using var db = _bed.Factory.Create();
        var number = db.Submissions.Count(s => s.AttemptId == attempt && s.AssessmentQuestionId == row) + 1;
        var s = new Submission { AttemptId = attempt, AssessmentQuestionId = row, Number = number, Code = code, IdempotencyKey = Guid.NewGuid(), ReceivedUtc = _bed.Clock.GetUtcNow().UtcDateTime };
        db.Submissions.Add(s);
        db.SaveChanges();
        _bed.Clock.Advance(TimeSpan.FromSeconds(1));
        return s.Id;
    }

    private static DateTime Start => T0.UtcDateTime;

    private Submission Row(long id) { using var db = _bed.Factory.Create(); return db.Submissions.AsNoTracking().Single(s => s.Id == id); }
    private List<SubmissionResult> Results(long id) { using var db = _bed.Factory.Create(); return db.SubmissionResults.AsNoTracking().Where(r => r.SubmissionId == id).OrderBy(r => r.Id).ToList(); }

    private static readonly (string, string, bool, decimal)[] Two = [("a", "a", false, 1m), ("b", "b", true, 1m)];

    // ---- acceptance ---------------------------------------------------------------------------------

    [Fact]
    public async Task Nothing_queued_means_nothing_to_do()
    {
        var (outcome, id) = await _svc.GradeNextAsync(ct: TestContext.Current.CancellationToken);
        Assert.Equal((GradeOutcome.NothingQueued, (long?)null), (outcome, id));
    }

    [Fact]
    public async Task A_queued_submission_is_graded_against_every_frozen_test_hidden_included()
    {
        var (attempt, row) = await StartedAsync(Two);
        var sub = await QueueAsync(attempt, row);
        _bed.Clock.Advance(TimeSpan.FromMinutes(3));

        var (outcome, id) = await _svc.GradeNextAsync(ct: TestContext.Current.CancellationToken);

        Assert.Equal((GradeOutcome.Graded, (long?)sub), (outcome, id));
        var saved = Row(sub);
        Assert.Equal(SubmissionStatus.Graded, saved.Status);
        Assert.Equal(_bed.Clock.GetUtcNow().UtcDateTime, saved.GradedUtc);
        Assert.Equal(10m, saved.Score);
        Assert.Equal(["Passed", "Passed"], Results(sub).Select(r => r.Verdict));
        Assert.Equal(["Success", "Success"], Results(sub).Select(r => r.Outcome));
        Assert.Equal(["a", "b"], _runner.Requests.Select(r => r.StandardInput).Order());   // the hidden test's input reached the runner too
    }

    [Fact]
    public async Task The_runner_gets_the_students_code_the_frozen_language_and_the_default_limits()
    {
        var (attempt, row) = await StartedAsync(Two);
        await QueueAsync(attempt, row, "my code");
        await _svc.GradeNextAsync(ct: TestContext.Current.CancellationToken);
        Assert.All(_runner.Requests, r => Assert.Equal(("python", "my code", ExecutionLimits.Default), (r.Language, r.SourceCode, r.Limits)));
    }

    [Fact]
    public async Task Each_result_row_points_at_its_own_frozen_test()
    {
        var (attempt, row) = await StartedAsync(Two);
        var sub = await QueueAsync(attempt, row);
        await _svc.GradeNextAsync(ct: TestContext.Current.CancellationToken);
        using var db = _bed.Factory.Create();
        var frozen = db.AssessmentTestCases.Where(t => t.AssessmentQuestionId == row).Select(t => t.Id).OrderBy(x => x).ToList();
        Assert.Equal(frozen, Results(sub).Select(r => r.AssessmentTestCaseId).Order());
    }

    [Fact]
    public async Task The_frozen_tests_are_used_not_the_banks_live_ones()
    {
        var (attempt, row) = await StartedAsync(Two);
        using (var db = _bed.Factory.Create())
        {
            foreach (var t in db.TestCases.ToList()) t.ExpectedOutput = "changed after publish";
            db.SaveChanges();
        }
        var sub = await QueueAsync(attempt, row);
        await _svc.GradeNextAsync(ct: TestContext.Current.CancellationToken);
        Assert.Equal(10m, Row(sub).Score);
    }

    [Fact]
    public async Task Partial_credit_follows_the_weights()
    {
        var (attempt, row) = await StartedAsync([("a", "a", false, 1m), ("b", "WRONG", true, 3m)]);
        var sub = await QueueAsync(attempt, row);
        await _svc.GradeNextAsync(ct: TestContext.Current.CancellationToken);
        Assert.Equal(2.5m, Row(sub).Score);                                   // 10 x 1/4
        Assert.Equal(["Passed", "Failed"], Results(sub).Select(r => r.Verdict));
    }

    [Fact]
    public async Task All_or_nothing_gives_zero_when_one_test_fails()
    {
        var (attempt, row) = await StartedAsync([("a", "a", false, 1m), ("b", "WRONG", true, 1m)], ScoringMode.AllOrNothing);
        var sub = await QueueAsync(attempt, row);
        await _svc.GradeNextAsync(ct: TestContext.Current.CancellationToken);
        Assert.Equal(0m, Row(sub).Score);
    }

    [Fact]
    public async Task The_penalty_takes_a_percentage_for_each_submission_after_the_first()
    {
        var (attempt, row) = await StartedAsync(Two, penalty: 25m);
        await QueueAsync(attempt, row);
        await QueueAsync(attempt, row);
        var third = await QueueAsync(attempt, row);
        for (var i = 0; i < 3; i++) await _svc.GradeNextAsync(ct: TestContext.Current.CancellationToken);
        Assert.Equal([10m, 7.5m, 5m], new[] { 1, 2, 3 }.Select(n => Rows(attempt).Single(s => s.Number == n).Score!.Value));
        Assert.Equal(5m, Row(third).Score);
    }

    private List<Submission> Rows(long attempt) { using var db = _bed.Factory.Create(); return db.Submissions.AsNoTracking().Where(s => s.AttemptId == attempt).ToList(); }

    [Fact]
    public async Task The_score_is_rounded_to_two_decimals_halves_up()
    {
        var (attempt, row) = await StartedAsync([("a", "a", false, 1m), ("b", "WRONG", true, 2m)], points: 1m);   // 1/3 = 0.3333
        var sub = await QueueAsync(attempt, row);
        await _svc.GradeNextAsync(ct: TestContext.Current.CancellationToken);
        Assert.Equal(0.33m, Row(sub).Score);
    }

    [Fact]
    public async Task The_penalised_score_is_rounded_halves_up_too()
    {
        var (attempt, row) = await StartedAsync([("a", "a", false, 1m)], penalty: 50m, points: 0.25m);   // second submission: 0.25 x 0.5 = 0.125
        await QueueAsync(attempt, row);
        var second = await QueueAsync(attempt, row);
        await _svc.GradeNextAsync(ct: TestContext.Current.CancellationToken);
        await _svc.GradeNextAsync(ct: TestContext.Current.CancellationToken);
        Assert.Equal(0.13m, Row(second).Score);
    }

    private List<AuditEvent> Audit(string action) { using var db = _bed.Factory.Create(); return db.AuditEvents.AsNoTracking().Where(e => e.Action == action).OrderBy(e => e.Id).ToList(); }

    [Fact]
    public async Task A_graded_submission_leaves_one_audit_row_with_its_mark_and_nothing_secret()
    {
        var (attempt, row) = await StartedAsync([("a", "a", false, 1m), ("SENTINEL-HIDDEN", "SENTINEL-HIDDEN", true, 1m)], penalty: 50m);
        await QueueAsync(attempt, row, "SENTINEL-CODE");
        var second = await QueueAsync(attempt, row, "SENTINEL-CODE");
        await _svc.GradeNextAsync(ct: TestContext.Current.CancellationToken);
        _bed.Clock.Advance(TimeSpan.FromMinutes(1));
        await _svc.GradeNextAsync(ct: TestContext.Current.CancellationToken);

        var rows = Audit("SubmissionGraded");
        Assert.Equal(2, rows.Count);
        var audit = rows[1];
        Assert.Equal(((long?)null, AuditOutcome.Succeeded, "Submission", second.ToString(System.Globalization.CultureInfo.InvariantCulture), _bed.Clock.GetUtcNow().UtcDateTime),
            (audit.ActorUserId, audit.Outcome, audit.TargetType, audit.TargetId, audit.OccurredUtc));
        Assert.Equal($"attempt {attempt}, number 2, score 5.00", audit.Details);
        Assert.DoesNotContain("SENTINEL", string.Join('|', rows.Select(r => r.Details + r.TargetId)));
    }

    [Fact]
    public async Task A_submission_that_is_put_back_in_the_queue_leaves_no_audit_row()
    {
        var (attempt, row) = await StartedAsync(Two);
        await QueueAsync(attempt, row);
        _runner.Answer = _ => ExecutionResult.Internal("x");
        await _svc.GradeNextAsync(ct: TestContext.Current.CancellationToken);
        Assert.Empty(Audit("SubmissionGraded"));
    }

    [Fact]
    public async Task A_failed_audit_write_leaves_the_submission_queued_with_no_results()
    {
        var (attempt, row) = await StartedAsync(Two);
        var sub = await QueueAsync(attempt, row);
        using (var db = _bed.Factory.Create())
            db.Database.ExecuteSqlRaw("CREATE TRIGGER no_graded_audit BEFORE INSERT ON AuditEvents WHEN NEW.Action = 'SubmissionGraded' BEGIN SELECT RAISE(ABORT, 'audit write refused'); END;");

        var (outcome, _) = await _svc.GradeNextAsync(ct: TestContext.Current.CancellationToken);

        Assert.Equal(GradeOutcome.Requeued, outcome);
        Assert.Equal((SubmissionStatus.Queued, (decimal?)null, (DateTime?)null), (Row(sub).Status, Row(sub).Score, Row(sub).GradedUtc));
        Assert.Empty(Results(sub));
    }

    [Fact]
    public async Task The_oldest_queued_submission_goes_first()
    {
        var (attempt, row) = await StartedAsync(Two);
        var first = await QueueAsync(attempt, row);
        var second = await QueueAsync(attempt, row);
        Assert.Equal(first, (await _svc.GradeNextAsync(ct: TestContext.Current.CancellationToken)).SubmissionId);
        Assert.Equal(second, (await _svc.GradeNextAsync(ct: TestContext.Current.CancellationToken)).SubmissionId);
        Assert.Equal(GradeOutcome.NothingQueued, (await _svc.GradeNextAsync(ct: TestContext.Current.CancellationToken)).Outcome);
    }

    [Fact]
    public async Task A_submission_in_the_skip_set_is_passed_over()
    {
        var (attempt, row) = await StartedAsync(Two);
        var first = await QueueAsync(attempt, row);
        var second = await QueueAsync(attempt, row);
        Assert.Equal(second, (await _svc.GradeNextAsync(new HashSet<long> { first }, TestContext.Current.CancellationToken)).SubmissionId);
        Assert.Equal(SubmissionStatus.Queued, Row(first).Status);
    }

    [Fact]
    public async Task A_graded_submission_is_not_graded_again()
    {
        var (attempt, row) = await StartedAsync(Two);
        await QueueAsync(attempt, row);
        await _svc.GradeNextAsync(ct: TestContext.Current.CancellationToken);
        var runs = _runner.Requests.Count;
        Assert.Equal(GradeOutcome.NothingQueued, (await _svc.GradeNextAsync(ct: TestContext.Current.CancellationToken)).Outcome);
        Assert.Equal(runs, _runner.Requests.Count);
    }

    [Fact]
    public async Task A_wrong_answer_a_crash_and_a_timeout_are_the_students_failures()
    {
        var (attempt, row) = await StartedAsync([("a", "a", false, 1m), ("b", "b", true, 1m), ("c", "c", true, 1m)]);
        var sub = await QueueAsync(attempt, row);
        _runner.Answer = r => r.StandardInput switch { "a" => Ok("wrong"), "b" => Of(ExecutionOutcome.TimedOut), _ => Of(ExecutionOutcome.RuntimeError) };
        await _svc.GradeNextAsync(ct: TestContext.Current.CancellationToken);
        Assert.Equal(["Failed", "Failed", "Failed"], Results(sub).Select(r => r.Verdict));
        Assert.Equal(["Success", "TimedOut", "RuntimeError"], Results(sub).Select(r => r.Outcome));
        Assert.Equal((SubmissionStatus.Graded, 0m), (Row(sub).Status, Row(sub).Score!.Value));
    }

    [Fact]
    public async Task A_program_that_prints_the_right_answer_and_then_crashes_does_not_pass()
    {
        var (attempt, row) = await StartedAsync([("a", "a", false, 1m)]);
        var sub = await QueueAsync(attempt, row);
        _runner.Answer = r => new(ExecutionOutcome.RuntimeError, "", "a", "boom", 1, TimeSpan.Zero, TimeSpan.Zero);
        await _svc.GradeNextAsync(ct: TestContext.Current.CancellationToken);
        Assert.Equal("Failed", Assert.Single(Results(sub)).Verdict);
    }

    [Fact]
    public async Task A_build_failure_is_found_on_the_first_test_and_fails_every_test_without_running_the_rest()
    {
        var (attempt, row) = await StartedAsync([("a", "a", false, 1m), ("b", "b", true, 1m), ("c", "c", true, 1m)]);
        var sub = await QueueAsync(attempt, row);
        _runner.Answer = _ => new(ExecutionOutcome.CompileError, "error: nope", "", "", null, TimeSpan.Zero, TimeSpan.Zero);
        await _svc.GradeNextAsync(ct: TestContext.Current.CancellationToken);
        Assert.Single(_runner.Requests);
        Assert.Equal(["Failed", "Failed", "Failed"], Results(sub).Select(r => r.Verdict));
        Assert.Equal(["CompileError", "CompileError", "CompileError"], Results(sub).Select(r => r.Outcome));
        Assert.Equal(0m, Row(sub).Score);
        Assert.Equal(SubmissionStatus.Graded, Row(sub).Status);
    }

    [Fact]
    public async Task An_internal_error_is_not_the_students_fault_the_row_goes_back_to_queued_and_nothing_is_graded()
    {
        var (attempt, row) = await StartedAsync(Two);
        var sub = await QueueAsync(attempt, row);
        _runner.Answer = r => r.StandardInput == "b" ? ExecutionResult.Internal("C:\\secret\\path missing toolchain") : Ok(r.StandardInput);

        var (outcome, id) = await _svc.GradeNextAsync(ct: TestContext.Current.CancellationToken);

        Assert.Equal((GradeOutcome.Requeued, (long?)sub), (outcome, id));
        var saved = Row(sub);
        Assert.Equal((SubmissionStatus.Queued, (decimal?)null, (DateTime?)null), (saved.Status, saved.Score, saved.GradedUtc));
        Assert.Empty(Results(sub));
    }

    [Fact]
    public async Task An_internal_error_on_the_first_test_stops_the_rest()
    {
        var (attempt, row) = await StartedAsync(Two);
        await QueueAsync(attempt, row);
        _runner.Answer = _ => ExecutionResult.Internal("x");
        await _svc.GradeNextAsync(ct: TestContext.Current.CancellationToken);
        Assert.Single(_runner.Requests);
    }

    [Fact]
    public async Task A_cancelled_run_puts_the_row_back_to_queued()
    {
        var (attempt, row) = await StartedAsync(Two);
        var sub = await QueueAsync(attempt, row);
        using var cts = new CancellationTokenSource();
        _runner.OnRun = cts.Cancel;
        _runner.Answer = _ => Of(ExecutionOutcome.Cancelled);

        var (outcome, _) = await _svc.GradeNextAsync(ct: cts.Token);

        Assert.Equal(GradeOutcome.Requeued, outcome);
        Assert.Equal(SubmissionStatus.Queued, Row(sub).Status);
        Assert.Empty(Results(sub));
    }

    [Fact]
    public async Task A_row_is_Grading_while_it_runs()
    {
        var (attempt, row) = await StartedAsync(Two);
        var sub = await QueueAsync(attempt, row);
        SubmissionStatus? seen = null;
        _runner.OnRun = () => seen ??= Row(sub).Status;
        await _svc.GradeNextAsync(ct: TestContext.Current.CancellationToken);
        Assert.Equal(SubmissionStatus.Grading, seen);
    }

    [Fact]
    public async Task A_runner_that_throws_puts_the_row_back_to_queued()
    {
        var (attempt, row) = await StartedAsync(Two);
        var sub = await QueueAsync(attempt, row);
        _runner.Answer = _ => throw new InvalidOperationException("the engine fell over");

        var (outcome, id) = await _svc.GradeNextAsync(ct: TestContext.Current.CancellationToken);

        Assert.Equal((GradeOutcome.Requeued, (long?)sub), (outcome, id));
        Assert.Equal(SubmissionStatus.Queued, Row(sub).Status);
        Assert.Empty(Results(sub));
    }

    [Fact]
    public async Task A_row_settled_by_someone_else_while_it_ran_is_not_put_back_to_queued()
    {
        var (attempt, row) = await StartedAsync(Two);
        var sub = await QueueAsync(attempt, row);
        string? problem = null;
        _runner.OnRun = () =>
        {
            try
            {
                using var db = _bed.Factory.Create();
                db.Submissions.Where(s => s.Id == sub).ExecuteUpdate(u => u.SetProperty(s => s.Status, SubmissionStatus.Graded).SetProperty(s => s.Score, (decimal?)3m).SetProperty(s => s.GradedUtc, (DateTime?)Start));
            }
            catch (Exception ex) { problem = ex.ToString(); }
        };
        _runner.Answer = _ => ExecutionResult.Internal("x");

        await _svc.GradeNextAsync(ct: TestContext.Current.CancellationToken);

        Assert.Null(problem);
        Assert.Equal((SubmissionStatus.Graded, (decimal?)3m), (Row(sub).Status, Row(sub).Score));
    }

    [Fact]
    public async Task A_row_settled_by_someone_else_while_it_ran_is_not_graded_over()
    {
        var (attempt, row) = await StartedAsync(Two);
        var sub = await QueueAsync(attempt, row);
        _runner.OnRun = () =>
        {
            using var db = _bed.Factory.Create();
            db.Submissions.Where(s => s.Id == sub).ExecuteUpdate(u => u.SetProperty(s => s.Status, SubmissionStatus.Graded).SetProperty(s => s.Score, (decimal?)3m).SetProperty(s => s.GradedUtc, (DateTime?)Start));
        };

        var (outcome, _) = await _svc.GradeNextAsync(ct: TestContext.Current.CancellationToken);

        Assert.Equal(GradeOutcome.Requeued, outcome);
        Assert.Equal(3m, Row(sub).Score);
        Assert.Empty(Results(sub));
    }

    [Fact]
    public async Task Many_workers_on_many_rows_grade_each_row_exactly_once()
    {
        var (attempt, row) = await StartedAsync(Two);
        var ids = new List<long>();
        for (var i = 0; i < 24; i++) ids.Add(await QueueAsync(attempt, row));
        var workers = Enumerable.Range(0, 6).Select(_ => new GradingService(_bed.Factory, _runner, _bed.Clock, NullLogger<GradingService>.Instance)).ToList();

        await Task.WhenAll(workers.Select(w => Task.Run(async () =>
        {
            while ((await w.GradeNextAsync(ct: TestContext.Current.CancellationToken)).Outcome != GradeOutcome.NothingQueued) { }
        }, TestContext.Current.CancellationToken)));

        Assert.Equal(48, _runner.Requests.Count);                                  // 24 rows x 2 tests, never twice
        Assert.All(ids, id => Assert.Equal(2, Results(id).Count));
        Assert.All(ids, id => Assert.Equal(SubmissionStatus.Graded, Row(id).Status));
    }

    [Fact]
    public async Task Rows_left_in_Grading_by_a_crash_go_back_to_queued_at_start_up_and_are_then_graded()
    {
        var (attempt, row) = await StartedAsync(Two);
        var stuck = await QueueAsync(attempt, row);
        var queued = await QueueAsync(attempt, row);
        var done = await QueueAsync(attempt, row);
        using (var db = _bed.Factory.Create())
        {
            db.Submissions.Single(s => s.Id == stuck).Status = SubmissionStatus.Grading;
            var d = db.Submissions.Single(s => s.Id == done);
            d.Status = SubmissionStatus.Graded; d.Score = 4m; d.GradedUtc = _bed.Clock.GetUtcNow().UtcDateTime;
            db.SaveChanges();
        }

        var recovered = await _svc.RecoverInterruptedAsync();

        Assert.Equal(1, recovered);
        Assert.Equal([SubmissionStatus.Queued, SubmissionStatus.Queued, SubmissionStatus.Graded], new[] { stuck, queued, done }.Select(i => Row(i).Status));
        Assert.Equal(4m, Row(done).Score);     // a graded row is left alone
        Assert.Equal(stuck, (await _svc.GradeNextAsync(ct: TestContext.Current.CancellationToken)).SubmissionId);
    }

    [Fact]
    public async Task Two_workers_never_grade_the_same_row_twice()
    {
        var (attempt, row) = await StartedAsync(Two);
        var sub = await QueueAsync(attempt, row);
        var other = new GradingService(_bed.Factory, _runner, _bed.Clock, NullLogger<GradingService>.Instance);

        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => (i % 2 == 0 ? _svc : other).GradeNextAsync(ct: TestContext.Current.CancellationToken)));

        Assert.Single(results, r => r.Outcome == GradeOutcome.Graded);
        Assert.Equal(2, _runner.Requests.Count);                   // two tests, run once
        Assert.Equal(2, Results(sub).Count);
    }

    [Fact]
    public async Task Grading_leaves_one_row_per_test_even_when_the_results_were_half_written_before()
    {
        var (attempt, row) = await StartedAsync(Two);
        var sub = await QueueAsync(attempt, row);
        using (var db = _bed.Factory.Create())
        {
            var t = db.AssessmentTestCases.First(x => x.AssessmentQuestionId == row);
            db.SubmissionResults.Add(new SubmissionResult { SubmissionId = sub, AssessmentTestCaseId = t.Id, Outcome = "Success", Verdict = "Failed" });
            db.SaveChanges();
        }
        await _svc.GradeNextAsync(ct: TestContext.Current.CancellationToken);
        Assert.Equal(2, Results(sub).Count);
        Assert.All(Results(sub), r => Assert.Equal("Passed", r.Verdict));
    }

    [Fact]
    public async Task A_failed_write_leaves_no_half_graded_row()
    {
        var (attempt, row) = await StartedAsync(Two);
        var sub = await QueueAsync(attempt, row);
        // the write cannot succeed: the attempt's frozen tests vanish while the code runs
        _runner.OnRun = () =>
        {
            using var db = _bed.Factory.Create();
            db.Submissions.Where(s => s.Id == sub).ExecuteDelete();
        };

        var (outcome, _) = await _svc.GradeNextAsync(ct: TestContext.Current.CancellationToken);

        Assert.Equal(GradeOutcome.Requeued, outcome);
        using var check = _bed.Factory.Create();
        Assert.Empty(check.SubmissionResults.Where(r => r.SubmissionId == sub));
    }
}
