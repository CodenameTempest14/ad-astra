using AdAstra.Application.Assessments;
using AdAstra.Application.Execution;
using AdAstra.Application.Network;
using AdAstra.Domain;
using Xunit;

namespace AdAstra.UnitTests.Network;

/// <summary>
/// P06-15 (s107): Run on the lab PC (<see cref="VisibleTestRunner"/>), against a scripted engine. Rules under test:
/// <list type="bullet">
/// <item>Every visible test is run with the student's code, the question's language, the test's input and the host's limits, in order.</item>
/// <item>Each test is judged by ITS OWN rule (exact, trailing whitespace, numeric tolerance), the way the host judges it.</item>
/// <item>Hidden tests are never run: the lab PC only has their number.</item>
/// <item>A compile error is found once: the program is not run again for the other tests, and every test shows it.</item>
/// <item>Ad Astra's own failure stops the Run and is reported as "could not run", never as the student's failure, and its detail is not passed on.</item>
/// <item>Cancelling stops the Run: no further test starts.</item>
/// </list>
/// The same Run with the real engine and the teacher's PC switched off is <c>VisibleRunOfflineTests</c> (integration).
/// </summary>
[Trait("Category", "Fast")]
public sealed class VisibleTestRunnerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly ScriptedEngine _engine = new();

    private VisibleTestRunner Runner() => new(_engine, Microsoft.Extensions.Logging.Abstractions.NullLogger<VisibleTestRunner>.Instance);

    private static StudentTestCase Visible(int position, string input, string expected, ComparisonKind kind = ComparisonKind.Exact, double abs = 0, double rel = 0)
    {
        var policy = kind == ComparisonKind.NumericTolerance ? ComparisonPolicy.NumericTolerance(abs, rel) : new ComparisonPolicy(kind);
        return new(position, input, expected, policy.Describe(), kind, abs, rel);
    }

    private static AttemptQuestion Question(int hidden, params StudentTestCase[] visible) =>
        new(1, 10m, "Sum", "python", "<p>Add.</p>", "# start", new StudentTestView(visible, hidden));

    private static ExecutionResult Ok(string stdout) => new(ExecutionOutcome.Success, "", stdout, "", 0, TimeSpan.Zero, TimeSpan.FromMilliseconds(5));

    // ---- what is run ---------------------------------------------------------------------------------

    [Fact]
    public async Task Every_visible_test_is_run_in_order_with_the_code_the_language_its_input_and_the_hosts_limits()
    {
        _engine.Answer = r => Ok(r.StandardInput == "1 2" ? "3\n" : "9\n");
        var q = Question(0, Visible(1, "1 2", "3\n"), Visible(2, "4 5", "9\n"));

        var report = await Runner().RunAsync(q, "print(sum(map(int, input().split())))", Ct);

        Assert.Equal(["1 2", "4 5"], _engine.Requests.Select(r => r.StandardInput));
        Assert.All(_engine.Requests, r =>
        {
            Assert.Equal("python", r.Language);
            Assert.Equal("print(sum(map(int, input().split())))", r.SourceCode);
            Assert.Equal(ExecutionLimits.Default, r.Limits);   // the same limits as the host's grading
        });
        Assert.Equal([1, 2], report.Tests.Select(t => t.Position));
        Assert.Equal((2, 2, 0, false), (report.PassedCount, report.VisibleTotal, report.HiddenCount, report.CouldNotRun));
    }

    [Fact]
    public async Task Hidden_tests_are_never_run_only_counted()
    {
        _engine.Answer = _ => Ok("3\n");
        var q = Question(3, Visible(1, "1 2", "3\n"));

        var report = await Runner().RunAsync(q, "code", Ct);

        Assert.Single(_engine.Requests);
        Assert.Single(report.Tests);
        Assert.Equal(3, report.HiddenCount);
    }

    [Fact]
    public async Task A_question_with_no_visible_tests_runs_nothing()
    {
        var report = await Runner().RunAsync(Question(2), "code", Ct);

        Assert.Empty(_engine.Requests);
        Assert.Equal((0, 0, 2, false), (report.Tests.Count, report.VisibleTotal, report.HiddenCount, report.CouldNotRun));
    }

    // ---- judged by each test's own rule ----------------------------------------------------------------

    [Fact]
    public async Task Each_test_is_judged_by_its_own_rule()
    {
        // The program prints "7  " with trailing spaces and "0.30001" for every test.
        _engine.Answer = r => Ok(r.StandardInput == "num" ? "0.30001\n" : "7  \n");
        var q = Question(0,
            Visible(1, "a", "7\n", ComparisonKind.Exact),
            Visible(2, "b", "7\n", ComparisonKind.IgnoreTrailingWhitespace),
            Visible(3, "num", "0.3\n", ComparisonKind.NumericTolerance, abs: 0.001),
            Visible(4, "num", "0.3\n", ComparisonKind.NumericTolerance, abs: 0.000001));

        var report = await Runner().RunAsync(q, "code", Ct);

        Assert.Equal([false, true, true, false], report.Tests.Select(t => t.Passed));
        Assert.Equal(2, report.PassedCount);
    }

    [Fact]
    public async Task A_test_passes_only_when_the_program_succeeded_not_when_it_printed_the_answer_and_crashed()
    {
        _engine.Answer = _ => new ExecutionResult(ExecutionOutcome.RuntimeError, "", "3\n", "Traceback", 1, TimeSpan.Zero, TimeSpan.Zero);
        var report = await Runner().RunAsync(Question(0, Visible(1, "1 2", "3\n")), "code", Ct);

        var test = Assert.Single(report.Tests);
        Assert.False(test.Passed);
        Assert.Equal((ExecutionOutcome.RuntimeError, "3\n", "Traceback"), (test.Outcome, test.StdOut, test.StdErr));
    }

    [Fact]
    public async Task A_failing_test_does_not_stop_the_others()
    {
        _engine.Answer = r => r.StandardInput == "boom"
            ? new ExecutionResult(ExecutionOutcome.TimedOut, "", "", "", null, TimeSpan.Zero, TimeSpan.FromSeconds(5))
            : Ok("ok\n");
        var q = Question(0, Visible(1, "boom", "ok\n"), Visible(2, "fine", "ok\n"));

        var report = await Runner().RunAsync(q, "code", Ct);

        Assert.Equal([ExecutionOutcome.TimedOut, ExecutionOutcome.Success], report.Tests.Select(t => t.Outcome));
        Assert.Equal([false, true], report.Tests.Select(t => t.Passed));
    }

    [Fact]
    public async Task The_result_shows_the_tests_input_expected_output_and_rule_sentence()
    {
        _engine.Answer = _ => Ok("3\n");
        var visible = Visible(1, "1 2", "3\n", ComparisonKind.IgnoreTrailingWhitespace);

        var test = Assert.Single((await Runner().RunAsync(Question(0, visible), "code", Ct)).Tests);

        Assert.Equal((visible.Input, visible.ExpectedOutput, visible.ComparisonDescription), (test.Input, test.ExpectedOutput, test.ComparisonDescription));
    }

    // ---- compile error ------------------------------------------------------------------------------

    [Fact]
    public async Task A_compile_error_is_found_once_and_shown_on_every_test()
    {
        _engine.Answer = _ => new ExecutionResult(ExecutionOutcome.CompileError, "SyntaxError: line 1", "", "", null, TimeSpan.Zero, TimeSpan.Zero);
        var q = Question(0, Visible(1, "a", "1\n"), Visible(2, "b", "2\n"), Visible(3, "c", "3\n"));

        var report = await Runner().RunAsync(q, "if True print(", Ct);

        Assert.Single(_engine.Requests);
        Assert.Equal(3, report.Tests.Count);
        Assert.All(report.Tests, t => Assert.Equal((ExecutionOutcome.CompileError, false, "SyntaxError: line 1"), (t.Outcome, t.Passed, t.CompileOutput)));
        Assert.Equal([1, 2, 3], report.Tests.Select(t => t.Position));
        Assert.False(report.CouldNotRun);
    }

    // ---- Ad Astra's own failure -------------------------------------------------------------------

    [Fact]
    public async Task An_internal_error_stops_the_run_and_is_reported_as_could_not_run_without_its_detail()
    {
        _engine.Answer = r => r.StandardInput == "second"
            ? ExecutionResult.Internal(@"C:\Users\someone\AppData\Local\AdAstra\runs: access denied")
            : Ok("1\n");
        var q = Question(0, Visible(1, "first", "1\n"), Visible(2, "second", "1\n"), Visible(3, "third", "1\n"));

        var report = await Runner().RunAsync(q, "code", Ct);

        Assert.True(report.CouldNotRun);
        Assert.Equal([1], report.Tests.Select(t => t.Position));   // only what was really judged
        Assert.Equal(2, _engine.Requests.Count);                     // the third is not tried
        Assert.Equal(3, report.VisibleTotal);
        Assert.DoesNotContain("access denied", System.Text.Json.JsonSerializer.Serialize(report));
    }

    [Fact]
    public async Task An_internal_error_on_the_first_test_judges_nothing()
    {
        _engine.Answer = _ => ExecutionResult.Internal("python not found");
        var report = await Runner().RunAsync(Question(0, Visible(1, "a", "1\n"), Visible(2, "b", "2\n")), "code", Ct);

        Assert.True(report.CouldNotRun);
        Assert.Empty(report.Tests);
        Assert.Single(_engine.Requests);
    }

    // ---- cancel -------------------------------------------------------------------------------------

    [Fact]
    public async Task Cancelling_stops_the_run_and_no_further_test_starts()
    {
        using var cts = new CancellationTokenSource();
        _engine.Answer = _ => { cts.Cancel(); return Ok("1\n"); };
        var q = Question(0, Visible(1, "a", "1\n"), Visible(2, "b", "1\n"));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Runner().RunAsync(q, "code", cts.Token));

        Assert.Single(_engine.Requests);
    }

    // ---- the rule reaches the lab PC ---------------------------------------------------------------

    [Fact]
    public void The_student_view_carries_each_visible_tests_rule_and_nothing_of_a_hidden_one()
    {
        var view = TestCaseVisibility.ForStudent(new[]
        {
            new TestCase { Position = 1, Input = "a", ExpectedOutput = "1", ComparisonKind = "Exact" },
            new TestCase { Position = 2, Input = "b", ExpectedOutput = "0.3", ComparisonKind = "NumericTolerance", AbsoluteTolerance = 0.01, RelativeTolerance = 0.02 },
            new TestCase { Position = 3, Input = "c", ExpectedOutput = "x", ComparisonKind = "IgnoreTrailingWhitespace" },
            new TestCase { Position = 4, Input = "HIDDEN-IN", ExpectedOutput = "HIDDEN-OUT", ComparisonKind = "NumericTolerance", AbsoluteTolerance = 7, IsHidden = true },
        });

        Assert.Equal(
            [(ComparisonKind.Exact, 0d, 0d), (ComparisonKind.NumericTolerance, 0.01, 0.02), (ComparisonKind.IgnoreTrailingWhitespace, 0d, 0d)],
            view.Visible.Select(t => (t.Comparison, t.AbsoluteTolerance, t.RelativeTolerance)));
        Assert.Equal(ComparisonPolicy.NumericTolerance(0.01, 0.02), view.Visible[1].Policy());
        Assert.Equal(1, view.HiddenCount);
        var json = System.Text.Json.JsonSerializer.Serialize(view);
        Assert.DoesNotContain("HIDDEN", json);
    }

    /// <summary>The engine on this PC, scripted: records every request and answers with <see cref="Answer"/>.</summary>
    private sealed class ScriptedEngine : ICodeExecutor
    {
        public Func<ExecutionRequest, ExecutionResult> Answer { get; set; } = _ => Ok("");
        public List<ExecutionRequest> Requests { get; } = [];

        public Task<ExecutionResult> ExecuteAsync(ExecutionRequest request, CancellationToken ct = default)
        {
            lock (Requests) Requests.Add(request);
            return Task.FromResult(Answer(request));
        }
    }
}
