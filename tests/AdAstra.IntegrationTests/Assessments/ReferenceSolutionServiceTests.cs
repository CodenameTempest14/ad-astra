using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Application.Execution;
using AdAstra.Domain;
using AdAstra.IntegrationTests.Academic;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AdAstra.IntegrationTests.Assessments;

/// <summary>
/// P05-F04 / P05-F05, F-TCH-05 / F-TCH-06: the reference-solution check and the expected-output generator, against a real
/// SQLite file and a scripted executor (the real engine is used in <see cref="ReferenceSolutionPythonTests"/>). The acceptance
/// test is first: a broken test case keeps the question from being published until it is fixed. Placeholder strings only.
/// </summary>
[Trait("Category", "Integration")]
public sealed class ReferenceSolutionServiceTests : IDisposable
{
    private const string HiddenInput = "40 2";

    private readonly AcademicTestBed _bed = new();
    private readonly ScriptedExecutor _engine = new();
    private readonly QuestionService _questions;
    private readonly TestCaseService _tests;
    private readonly AssessmentService _assessments;
    private readonly ReferenceSolutionService _svc;

    public ReferenceSolutionServiceTests()
    {
        var guard = new Guard(_bed.Factory, _bed.Clock);
        _questions = new QuestionService(_bed.Factory, guard, _bed.Clock);
        _tests = new TestCaseService(_bed.Factory, guard, _bed.Clock);
        _assessments = new AssessmentService(_bed.Factory, guard, _bed.Clock);
        _svc = new ReferenceSolutionService(_bed.Factory, guard, _engine, _bed.Clock, NullLogger<ReferenceSolutionService>.Instance);
    }

    public void Dispose() => _bed.Dispose();

    // ---- helpers ---------------------------------------------------------------------------------------------

    private Task<ReferenceCheckResult> Check(Actor actor, long q) => _svc.CheckAsync(actor, q, TestContext.Current.CancellationToken);

    private Task<GenerateResult> Generate(Actor actor, long q, bool overwrite) => _svc.GenerateExpectedOutputsAsync(actor, q, overwrite, TestContext.Current.CancellationToken);

    private async Task<long> QuestionAsync(Actor owner, string solution = ScriptedExecutor.Sum, bool shared = false)
    {
        var result = await _questions.CreateAsync(owner, new QuestionInput("Sum", "Add two numbers.", "", "python", QuestionDifficulty.Easy, "", shared, ScoringMode.PartialCredit, solution));
        return result.Id!.Value;
    }

    private async Task<long> AddTestAsync(Actor owner, long questionId, string input, string expected, bool hidden = false, ComparisonKind kind = ComparisonKind.IgnoreTrailingWhitespace, double absolute = 0)
    {
        var result = await _tests.AddAsync(owner, questionId, new(input, expected, hidden, kind, absolute, 0, 1m));
        Assert.True(result.Succeeded);
        return result.Id!.Value;
    }

    private bool IsReady(long questionId)
    {
        using var db = _bed.Factory.Create();
        return db.Questions.Single(q => q.Id == questionId).IsReady;
    }

    private void SetReady(long questionId, bool ready)
    {
        using var db = _bed.Factory.Create();
        db.Questions.Single(q => q.Id == questionId).IsReady = ready;
        db.SaveChanges();
    }

    private List<string> ExpectedOutputs(long questionId)
    {
        using var db = _bed.Factory.Create();
        return db.TestCases.Where(t => t.QuestionId == questionId).OrderBy(t => t.Position).Select(t => t.ExpectedOutput).ToList();
    }

    // ---- acceptance (F-TCH-05) -------------------------------------------------------------------------------

    [Fact]
    public async Task A_broken_test_case_keeps_the_question_unpublishable_until_it_is_fixed()
    {
        var owner = _bed.Teacher();
        var q = await QuestionAsync(owner);
        await AddTestAsync(owner, q, "1 2", "3");
        var broken = await AddTestAsync(owner, q, HiddenInput, "43", hidden: true);   // the teacher's typo: 40 + 2 is 42
        var assessment = (await _assessments.CreateAsync(owner, new AssessmentInput("Quiz 1", "", AssessmentMode.Exam, 3, 10m, FeedbackRelease.AfterClose))).Id!.Value;
        Assert.True((await _assessments.AddQuestionAsync(owner, assessment, q, 5m)).Succeeded);

        var first = await Check(owner, q);

        Assert.True(first.Completed);
        Assert.False(first.IsReady);
        Assert.Equal([TestVerdict.Passed, TestVerdict.Failed], first.Runs.Select(r => r.Verdict));
        Assert.Equal("42", first.Runs[1].ActualOutput.Trim());              // the teacher sees what their solution printed
        Assert.Contains("test 2", first.Summary);
        Assert.False(IsReady(q));
        Assert.False((await _assessments.PublishAsync(owner, assessment)).Succeeded);

        Assert.True((await _tests.UpdateAsync(owner, broken, new(HiddenInput, "42", true, ComparisonKind.IgnoreTrailingWhitespace, 0, 0, 1m))).Succeeded);
        var second = await Check(owner, q);

        Assert.True(second.IsReady);
        Assert.True(IsReady(q));
        Assert.Contains("passed all 2 tests", second.Summary);
        Assert.True((await _assessments.PublishAsync(owner, assessment)).Succeeded);
    }

    // ---- the check -------------------------------------------------------------------------------------------

    [Fact]
    public async Task Every_test_runs_with_its_own_input_in_the_question_language_and_the_audit_row_carries_no_test_content()
    {
        var owner = _bed.Teacher();
        var q = await QuestionAsync(owner);
        await AddTestAsync(owner, q, "1 2", "3");
        await AddTestAsync(owner, q, HiddenInput, "42", hidden: true);

        var result = await Check(owner, q);

        Assert.True(result.IsReady);
        Assert.Equal(["1 2", HiddenInput], _engine.Requests.Select(r => r.StandardInput).Order());
        Assert.All(_engine.Requests, r => Assert.Equal("python", r.Language));
        Assert.All(_engine.Requests, r => Assert.Equal(ScriptedExecutor.Sum, r.SourceCode));
        var audit = Assert.Single(_bed.Audits("ReferenceSolutionChecked"));
        Assert.Equal("Sum: 2 of 2 tests passed", audit.Details);
        Assert.DoesNotContain(HiddenInput, audit.Details);
    }

    [Fact]
    public async Task Each_test_is_judged_by_its_own_comparison_rule()
    {
        var owner = _bed.Teacher();
        var q = await QuestionAsync(owner, ScriptedExecutor.Echo);
        await AddTestAsync(owner, q, "0.30000000000000004", "0.3", kind: ComparisonKind.NumericTolerance, absolute: 1e-9);
        await AddTestAsync(owner, q, "abc", "abc  \n\n");                               // trailing spaces and blank lines forgiven
        await AddTestAsync(owner, q, "abc", "ABC", kind: ComparisonKind.Exact);           // letter case is not

        var result = await Check(owner, q);

        Assert.Equal([TestVerdict.Passed, TestVerdict.Passed, TestVerdict.Failed], result.Runs.Select(r => r.Verdict));
        Assert.False(result.IsReady);
    }

    [Fact]
    public async Task A_solution_that_does_not_compile_is_built_once_and_reported_once()
    {
        var owner = _bed.Teacher();
        var q = await QuestionAsync(owner, ScriptedExecutor.NoCompile);
        for (var i = 0; i < 5; i++) await AddTestAsync(owner, q, "1 2", "3");

        var result = await Check(owner, q);

        Assert.True(result.Completed);
        Assert.False(result.IsReady);
        Assert.Equal("error: expected ';'", result.CompileOutput);
        Assert.Empty(result.Runs);
        Assert.Single(_engine.Requests);
        Assert.Contains("does not compile", result.Summary);
    }

    [Fact]
    public async Task A_failing_recheck_takes_ready_away()
    {
        var owner = _bed.Teacher();
        var q = await QuestionAsync(owner);
        await AddTestAsync(owner, q, "1 2", "3");
        SetReady(q, true);
        _engine.Override = r => r.StandardInput == "1 2" ? ScriptedExecutor.Ok("4\n") : null;   // e.g. a newer Python behaves differently

        var result = await Check(owner, q);

        Assert.False(result.IsReady);
        Assert.False(IsReady(q));
    }

    [Fact]
    public async Task An_application_error_is_not_the_solution_s_fault_and_decides_nothing()
    {
        var owner = _bed.Teacher();
        var ready = await QuestionAsync(owner);
        await AddTestAsync(owner, ready, "1 2", "3");
        await AddTestAsync(owner, ready, HiddenInput, "42");
        SetReady(ready, true);
        _engine.Override = r => r.StandardInput == HiddenInput ? ExecutionResult.Internal(@"Toolchain for 'python' is not usable: C:\secret\path") : null;

        var result = await Check(owner, ready);

        Assert.True(result.Completed);
        Assert.False(result.IsReady);
        Assert.Equal(TestVerdict.NotGraded, result.Runs[1].Verdict);
        Assert.DoesNotContain("secret", result.Runs[1].ErrorOutput);   // the internal message (paths) goes to the log only
        Assert.Contains("could not run test 2", result.Summary);
        Assert.True(IsReady(ready));                                     // nothing decided: the earlier answer stands
    }

    [Fact]
    public async Task A_test_edited_while_the_check_runs_is_never_marked_ready()
    {
        var owner = _bed.Teacher();
        var q = await QuestionAsync(owner);
        var test = await AddTestAsync(owner, q, "1 2", "3");
        _engine.During = () => _tests.UpdateAsync(owner, test, new("1 2", "4", false, ComparisonKind.IgnoreTrailingWhitespace, 0, 0, 1m));

        var result = await Check(owner, q);

        Assert.Equal(ReferenceSolutionError.Changed, result.Error);
        Assert.False(IsReady(q));
        Assert.Empty(_bed.Audits("ReferenceSolutionChecked"));
    }

    [Fact]
    public async Task A_solution_edited_while_the_check_runs_is_never_marked_ready()
    {
        var owner = _bed.Teacher();
        var q = await QuestionAsync(owner);
        await AddTestAsync(owner, q, "1 2", "3");
        _engine.During = () => _questions.UpdateAsync(owner, q, new QuestionInput("Sum", "Add two numbers.", "", "python", QuestionDifficulty.Easy, "", false, ScoringMode.PartialCredit, ScriptedExecutor.Echo));

        var result = await Check(owner, q);

        Assert.Equal(ReferenceSolutionError.Changed, result.Error);
        Assert.False(IsReady(q));
    }

    [Fact]
    public async Task Only_the_owner_checks_and_nothing_runs_without_a_solution_or_tests()
    {
        var alice = _bed.Teacher();
        var bob = _bed.Teacher();
        var shared = await QuestionAsync(alice, shared: true);
        await AddTestAsync(alice, shared, "1 2", "3");
        var noSolution = await QuestionAsync(alice, "   ");
        await AddTestAsync(alice, noSolution, "1 2", "3");
        var noTests = await QuestionAsync(alice);

        Assert.Equal(ReferenceSolutionError.NotFound, (await Check(bob, shared)).Error);   // shared means readable, not runnable
        Assert.Equal(ReferenceSolutionError.NotFound, (await Check(alice, 999_999)).Error);
        Assert.Equal(ReferenceSolutionError.NoSolution, (await Check(alice, noSolution)).Error);
        Assert.Equal(ReferenceSolutionError.NoTests, (await Check(alice, noTests)).Error);
        Assert.Equal(ReferenceSolutionError.NotFound, (await Generate(bob, shared, overwrite: true)).Error);
        Assert.Empty(_engine.Requests);
    }

    [Fact]
    public async Task A_cancelled_check_saves_nothing()
    {
        var owner = _bed.Teacher();
        var q = await QuestionAsync(owner);
        await AddTestAsync(owner, q, "1 2", "3");
        using var cts = new CancellationTokenSource();
        _engine.During = () => { cts.Cancel(); return Task.CompletedTask; };

        var result = await _svc.CheckAsync(owner, q, cts.Token);

        Assert.Equal(ReferenceSolutionError.Cancelled, result.Error);
        Assert.False(IsReady(q));
        Assert.Empty(_bed.Audits("ReferenceSolutionChecked"));
    }

    [Fact]
    public async Task A_run_the_engine_reports_as_cancelled_is_not_a_failure_and_saves_nothing()
    {
        var owner = _bed.Teacher();
        var q = await QuestionAsync(owner);
        await AddTestAsync(owner, q, "1 2", "3");
        await AddTestAsync(owner, q, HiddenInput, "42");
        SetReady(q, true);
        // Our own token is never cancelled here: the engine ended one run as Cancelled (e.g. it was shutting down).
        _engine.Override = r => r.StandardInput == HiddenInput ? new ExecutionResult(ExecutionOutcome.Cancelled, "", "", "", null, TimeSpan.Zero, TimeSpan.Zero) : null;

        var result = await Check(owner, q);

        Assert.Equal(ReferenceSolutionError.Cancelled, result.Error);
        Assert.True(IsReady(q));
        Assert.Empty(_bed.Audits("ReferenceSolutionChecked"));
    }

    [Fact]
    public async Task Many_tests_run_side_by_side_but_never_more_than_the_check_s_own_limit()
    {
        var owner = _bed.Teacher();
        var q = await QuestionAsync(owner);
        for (var i = 0; i < 12; i++) await AddTestAsync(owner, q, $"{i} 1", (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
        _engine.Delay = TimeSpan.FromMilliseconds(30);

        var result = await Check(owner, q);

        Assert.True(result.IsReady);
        Assert.Equal(Enumerable.Range(1, 12), result.Runs.Select(r => r.Position));   // reported in order whatever finished first
        Assert.InRange(_engine.MostAtOnce, 2, ReferenceSolutionRules.MaxParallelRuns);
    }

    // ---- the generator (F-TCH-06) ----------------------------------------------------------------------------

    [Fact]
    public async Task Generating_fills_only_empty_expected_outputs_unless_asked_to_overwrite_and_never_sets_ready_itself()
    {
        var owner = _bed.Teacher();
        var q = await QuestionAsync(owner);
        await AddTestAsync(owner, q, "1 2", "");
        await AddTestAsync(owner, q, "5 5", "typed by the teacher");
        await AddTestAsync(owner, q, HiddenInput, "", hidden: true);
        SetReady(q, true);

        var result = await Generate(owner, q, overwrite: false);

        Assert.True(result.Succeeded);
        Assert.Equal(2, result.FilledCount);
        Assert.Equal(["3\n", "typed by the teacher", "42\n"], ExpectedOutputs(q));
        Assert.Equal(["1 2", HiddenInput], _engine.Requests.Select(r => r.StandardInput).Order());
        Assert.False(IsReady(q));                                    // expected outputs changed: the check must run again
        var audit = Assert.Single(_bed.Audits("ExpectedOutputsGenerated"));
        Assert.Equal("Sum: 2 expected outputs filled", audit.Details);

        Assert.True((await Generate(owner, q, overwrite: true)).Succeeded);
        Assert.Equal(["3\n", "10\n", "42\n"], ExpectedOutputs(q));
        Assert.True((await Check(owner, q)).IsReady);      // and then the check passes
    }

    [Fact]
    public async Task Generating_is_all_or_nothing_when_one_run_fails()
    {
        var owner = _bed.Teacher();
        var q = await QuestionAsync(owner);
        await AddTestAsync(owner, q, "1 2", "");
        await AddTestAsync(owner, q, "boom", "");
        _engine.Override = r => r.StandardInput == "boom" ? new ExecutionResult(ExecutionOutcome.RuntimeError, "", "", "Traceback: ValueError", 1, TimeSpan.Zero, TimeSpan.Zero) : null;

        var result = await Generate(owner, q, overwrite: false);

        Assert.Equal(ReferenceSolutionError.RunFailed, result.Error);
        Assert.Equal([true, false], result.Runs.Select(r => r.Outcome == ExecutionOutcome.Success));
        Assert.Equal("Traceback: ValueError", result.Runs[1].ErrorOutput);
        Assert.Equal(0, result.FilledCount);
        Assert.Equal(["", ""], ExpectedOutputs(q));
        Assert.Empty(_bed.Audits("ExpectedOutputsGenerated"));
    }

    [Fact]
    public async Task Generating_refuses_an_output_too_long_to_store_and_a_question_with_nothing_to_fill()
    {
        var owner = _bed.Teacher();
        var q = await QuestionAsync(owner);
        await AddTestAsync(owner, q, "1 2", "");
        _engine.Override = _ => ScriptedExecutor.Ok(new string('x', TestCaseRules.MaxTextLength + 1));

        Assert.Equal(ReferenceSolutionError.RunFailed, (await Generate(owner, q, overwrite: false)).Error);
        Assert.Equal([""], ExpectedOutputs(q));

        var full = await QuestionAsync(owner);
        await AddTestAsync(owner, full, "1 2", "3");
        Assert.Equal(ReferenceSolutionError.NoTests, (await Generate(owner, full, overwrite: false)).Error);
    }

    [Fact]
    public async Task Generating_saves_nothing_when_the_question_changed_while_it_ran()
    {
        var owner = _bed.Teacher();
        var q = await QuestionAsync(owner);
        await AddTestAsync(owner, q, "1 2", "");
        _engine.During = () => _tests.AddAsync(owner, q, new("7 7", "", false, ComparisonKind.IgnoreTrailingWhitespace, 0, 0, 1m));

        var result = await Generate(owner, q, overwrite: false);

        Assert.Equal(ReferenceSolutionError.Changed, result.Error);
        Assert.Equal(["", ""], ExpectedOutputs(q));
    }
}

/// <summary>
/// A stand-in engine whose "programs" are names: <see cref="Sum"/> prints the sum of the numbers it reads, <see cref="Echo"/>
/// prints its input, <see cref="NoCompile"/> fails to build. Records every request and how many ran at once.
/// </summary>
internal sealed class ScriptedExecutor : ICodeExecutor
{
    public const string Sum = "SUM";
    public const string Echo = "ECHO";
    public const string NoCompile = "NOCOMPILE";

    private readonly Lock _gate = new();
    private int _running;
    private int _duringFired;

    public List<ExecutionRequest> Requests { get; } = [];

    public int MostAtOnce { get; private set; }

    /// <summary>Return a result to replace the scripted one for this request, or null to keep it.</summary>
    public Func<ExecutionRequest, ExecutionResult?>? Override { get; set; }

    /// <summary>Runs once, inside the first request, before it answers (a teacher's edit landing mid-check).</summary>
    public Func<Task>? During { get; set; }

    public TimeSpan Delay { get; set; }

    public static ExecutionResult Ok(string stdout) => new(ExecutionOutcome.Success, "", stdout, "", 0, TimeSpan.Zero, TimeSpan.Zero);

    public async Task<ExecutionResult> ExecuteAsync(ExecutionRequest request, CancellationToken ct = default)
    {
        lock (_gate)
        {
            Requests.Add(request);
            _running++;
            MostAtOnce = Math.Max(MostAtOnce, _running);
        }
        try
        {
            if (During is { } during && Interlocked.Exchange(ref _duringFired, 1) == 0) await during();
            if (Delay > TimeSpan.Zero) await Task.Delay(Delay, CancellationToken.None);
            if (ct.IsCancellationRequested) return new(ExecutionOutcome.Cancelled, "", "", "", null, TimeSpan.Zero, TimeSpan.Zero);
            if (Override?.Invoke(request) is { } replaced) return replaced;
            return request.SourceCode switch
            {
                Sum => Ok(request.StandardInput.Split(' ', StringSplitOptions.RemoveEmptyEntries).Sum(int.Parse).ToString(System.Globalization.CultureInfo.InvariantCulture) + "\n"),
                Echo => Ok(request.StandardInput + "\n"),
                NoCompile => new(ExecutionOutcome.CompileError, "error: expected ';'", "", "", null, TimeSpan.Zero, TimeSpan.Zero),
                _ => Ok(""),
            };
        }
        finally
        {
            lock (_gate) _running--;
        }
    }
}
