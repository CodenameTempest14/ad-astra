using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Application.Execution;
using AdAstra.Application.Network;
using AdAstra.Application.Settings;
using AdAstra.Domain;
using AdAstra.Execution.Languages;
using AdAstra.Execution.Running;
using AdAstra.Execution.Toolchains;
using AdAstra.IntegrationTests.Academic;
using AdAstra.LabClient;
using Xunit;

namespace AdAstra.IntegrationTests.Network;

/// <summary>
/// P06-15 (s107): Run works on the lab PC with no network. The lab PC gets its attempt from a REAL host over the pinned link
/// (the student's view only: visible tests with their rules, hidden tests as a number), then the host is STOPPED (a ping
/// proves nobody answers) and the Run goes through this PC's real engine (<see cref="LanguageExecutor"/>, real Python).
/// A recording wrapper around the engine shows every input it was given: only the visible tests' inputs, never the hidden one.
/// </summary>
[Trait("Category", "Integration")]
public sealed class VisibleRunOfflineTests : IDisposable
{
    private const string Password = "Student-2026a";
    private const string HiddenInput = "HIDDEN-SENTINEL-INPUT 40 2";
    private const string HiddenExpected = "HIDDEN-SENTINEL-EXPECTED";

    private readonly AcademicTestBed _bed = new();
    private readonly string _runsRoot = Path.Combine(Path.GetTempPath(), "adastra-it-visible-run-" + Guid.NewGuid().ToString("N"));
    private readonly RecordingEngine _engine;

    public VisibleRunOfflineTests()
    {
        var toolchains = new ToolchainService(new PathExecutableLocator(), new SystemProcessRunner(), new AppSettings());
        _engine = new RecordingEngine(new ConcurrencyLimitedExecutor(
            new LanguageExecutor(toolchains, new UntrustedProcessRunner(), [new PythonAdapter()], _runsRoot), ConcurrencyLimitedExecutor.DefaultLimit));
    }

    public void Dispose()
    {
        _bed.Dispose();
        if (Directory.Exists(_runsRoot)) Directory.Delete(_runsRoot, recursive: true);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A published Python question with two visible tests (exact; trailing whitespace) and one hidden test.</summary>
    private async Task<(long Assessment, string UserName)> AssessmentAsync()
    {
        var guard = new Guard(_bed.Factory, _bed.Clock);
        var questions = new QuestionService(_bed.Factory, guard, _bed.Clock);
        var tests = new TestCaseService(_bed.Factory, guard, _bed.Clock);
        var assessments = new AssessmentService(_bed.Factory, guard, _bed.Clock);
        var admin = _bed.Admin();
        var teacher = _bed.Teacher();
        var student = _bed.Student();
        var ids = await _bed.BuildBasicAsync(admin);
        Assert.True((await _bed.Service.AssignTeacherAsync(admin, ids.Section, teacher.UserId)).Succeeded);
        Assert.True((await _bed.Service.EnrolAsync(admin, ids.Section, student.UserId)).Succeeded);

        var assessment = (await assessments.CreateAsync(teacher, new("Sums", "Add two numbers.", AssessmentMode.Assignment, 5, 0m, FeedbackRelease.Immediately))).Id!.Value;
        var question = (await questions.CreateAsync(teacher, new("Sum", "Read a and b, print a + b.", "# your code", "python", QuestionDifficulty.Easy, "", false,
            ScoringMode.PartialCredit, "a, b = map(int, input().split())\nprint(a + b)\n"))).Id!.Value;
        Assert.True((await tests.AddAsync(teacher, question, new("1 2", "3\n", false, ComparisonKind.Exact, 0, 0, 1m))).Succeeded);
        Assert.True((await tests.AddAsync(teacher, question, new("10 -4", "6", false, ComparisonKind.IgnoreTrailingWhitespace, 0, 0, 1m))).Succeeded);
        Assert.True((await tests.AddAsync(teacher, question, new(HiddenInput, HiddenExpected, true, ComparisonKind.Exact, 0, 0, 1m))).Succeeded);
        using (var db = _bed.Factory.Create()) { db.Questions.Single(q => q.Id == question).IsReady = true; db.SaveChanges(); }
        Assert.True((await assessments.AddQuestionAsync(teacher, assessment, question, 10m)).Succeeded);
        Assert.True((await assessments.PublishAsync(teacher, assessment)).Succeeded);
        using (var db = _bed.Factory.Create())
        {
            db.AssessmentSections.Add(new AssessmentSection { AssessmentId = assessment, SectionId = ids.Section });
            db.SaveChanges();
        }
        HostTestServer.SetPassword(_bed.Factory, student.UserId, Password);
        using var read = _bed.Factory.Create();
        return (assessment, read.Users.Single(u => u.Id == student.UserId).Username);
    }

    /// <summary>The lab PC signs in and starts the attempt over the real link; then the teacher's PC goes away.</summary>
    private async Task<AttemptQuestion> QuestionThenHostOffAsync()
    {
        var (assessment, userName) = await AssessmentAsync();
        await using var host = await HostTestServer.StartAsync(_bed.Factory, _bed.Clock);
        using var client = new HttpHostClient(host.Address, host.Code, HostTestServer.LabPc, TimeSpan.FromSeconds(5));
        var token = (await client.SignInAsync(new SignInRequest(userName, Password, HostTestServer.LabPc), Ct)).Value!.Token;
        var attempt = (await client.StartAttemptAsync(token, new StartAttemptRequest(assessment), Ct)).Value!;

        await host.StopAsync();
        var ping = await client.PingAsync(Ct);
        Assert.Equal(HostCallError.Unreachable, ping.Error);   // the network is really gone from here on
        return Assert.Single(attempt.Questions);
    }

    [Fact]
    public async Task A_right_program_passes_every_visible_test_with_the_host_off_and_the_hidden_test_is_never_run()
    {
        var question = await QuestionThenHostOffAsync();
        Assert.Equal(1, question.Tests.HiddenCount);

        var report = await new VisibleTestRunner(_engine, Microsoft.Extensions.Logging.Abstractions.NullLogger<VisibleTestRunner>.Instance).RunAsync(question, "a, b = map(int, input().split())\nprint(a + b)\n", Ct);

        Assert.False(report.CouldNotRun, "the local engine could not run Python on this PC");
        Assert.Equal((2, 2, 1), (report.PassedCount, report.VisibleTotal, report.HiddenCount));
        Assert.All(report.Tests, t => Assert.Equal(ExecutionOutcome.Success, t.Outcome));
        Assert.Equal(["1 2", "10 -4"], _engine.Inputs);   // the visible inputs only, in order
        Assert.DoesNotContain(_engine.Inputs, i => i.Contains("HIDDEN", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_wrong_program_fails_by_each_tests_own_rule_with_the_host_off()
    {
        var question = await QuestionThenHostOffAsync();

        // Prints the sum followed by two spaces: test 1 is Exact (fails), test 2 forgives trailing whitespace (passes).
        var report = await new VisibleTestRunner(_engine, Microsoft.Extensions.Logging.Abstractions.NullLogger<VisibleTestRunner>.Instance).RunAsync(question, "a, b = map(int, input().split())\nprint(str(a + b) + '  ')\n", Ct);

        Assert.False(report.CouldNotRun);
        Assert.Equal([false, true], report.Tests.Select(t => t.Passed));
        Assert.Equal("3  ", report.Tests[0].StdOut.Replace("\r\n", "\n").TrimEnd('\n'));
    }

    [Fact]
    public async Task A_syntax_error_is_shown_on_every_visible_test_after_one_run_with_the_host_off()
    {
        var question = await QuestionThenHostOffAsync();

        var report = await new VisibleTestRunner(_engine, Microsoft.Extensions.Logging.Abstractions.NullLogger<VisibleTestRunner>.Instance).RunAsync(question, "if True print('x')\n", Ct);

        Assert.Single(_engine.Inputs);
        Assert.Equal(2, report.Tests.Count);
        Assert.All(report.Tests, t =>
        {
            Assert.Equal(ExecutionOutcome.CompileError, t.Outcome);
            Assert.Contains("SyntaxError", t.CompileOutput);
            Assert.False(t.Passed);
        });
    }

    /// <summary>The real engine, with every input it is given written down.</summary>
    private sealed class RecordingEngine(ICodeExecutor inner) : ICodeExecutor
    {
        private readonly List<string> _inputs = [];

        public IReadOnlyList<string> Inputs { get { lock (_inputs) return [.. _inputs]; } }

        public Task<ExecutionResult> ExecuteAsync(ExecutionRequest request, CancellationToken ct = default)
        {
            lock (_inputs) _inputs.Add(request.StandardInput);
            return inner.ExecuteAsync(request, ct);
        }
    }
}
