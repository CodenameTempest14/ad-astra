using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Application.Execution;
using AdAstra.Application.Settings;
using AdAstra.Domain;
using AdAstra.Execution.Languages;
using AdAstra.Execution.Running;
using AdAstra.Execution.Toolchains;
using AdAstra.IntegrationTests.Academic;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AdAstra.IntegrationTests.Assessments;

/// <summary>
/// P05-F04 / P05-F05 end to end: the service on the real engine (real toolchain detection, Job Object runner, Python on this
/// PC) behind the same <see cref="ConcurrencyLimitedExecutor"/> the app registers. Generate the expected outputs, check, and
/// see a wrong solution caught.
/// </summary>
[Trait("Category", "Integration")]
public sealed class ReferenceSolutionPythonTests : IDisposable
{
    private const string Solution = "a, b = map(int, input().split())\nprint(a + b)\n";

    private readonly string _runsRoot = Path.Combine(Path.GetTempPath(), "adastra-it-refsol-" + Guid.NewGuid().ToString("N"));
    private readonly AcademicTestBed _bed = new();
    private readonly ConcurrencyLimitedExecutor _engine;
    private readonly QuestionService _questions;
    private readonly TestCaseService _tests;
    private readonly ReferenceSolutionService _svc;

    public ReferenceSolutionPythonTests()
    {
        var toolchains = new ToolchainService(new PathExecutableLocator(), new SystemProcessRunner(), new AppSettings());
        _engine = new ConcurrencyLimitedExecutor(new LanguageExecutor(toolchains, new UntrustedProcessRunner(), [new PythonAdapter()], _runsRoot), 4);
        var guard = new Guard(_bed.Factory, _bed.Clock);
        _questions = new QuestionService(_bed.Factory, guard, _bed.Clock);
        _tests = new TestCaseService(_bed.Factory, guard, _bed.Clock);
        _svc = new ReferenceSolutionService(_bed.Factory, guard, _engine, _bed.Clock, NullLogger<ReferenceSolutionService>.Instance);
    }

    public void Dispose()
    {
        _engine.Dispose();
        _bed.Dispose();
        if (Directory.Exists(_runsRoot)) Directory.Delete(_runsRoot, recursive: true);
    }

    private Task<ReferenceCheckResult> Check(Actor actor, long q) => _svc.CheckAsync(actor, q, TestContext.Current.CancellationToken);

    private Task<GenerateResult> Generate(Actor actor, long q, bool overwrite) => _svc.GenerateExpectedOutputsAsync(actor, q, overwrite, TestContext.Current.CancellationToken);

    [Fact]
    public async Task Real_python_fills_the_expected_outputs_then_passes_the_check_and_a_wrong_solution_is_caught()
    {
        var owner = _bed.Teacher();
        var q = (await _questions.CreateAsync(owner, new QuestionInput("Sum", "Add two numbers.", "", "python", QuestionDifficulty.Easy, "", false, ScoringMode.PartialCredit, Solution))).Id!.Value;
        await _tests.AddAsync(owner, q, new("1 2", "", false, ComparisonKind.Exact, 0, 0, 1m));
        await _tests.AddAsync(owner, q, new("40 2", "", true, ComparisonKind.Exact, 0, 0, 1m));
        await _tests.AddAsync(owner, q, new("-5 5", "", true, ComparisonKind.Exact, 0, 0, 1m));

        var generated = await Generate(owner, q, overwrite: false);
        Assert.True(generated.Succeeded, generated.Runs.FirstOrDefault(r => !r.Filled)?.ErrorOutput);
        Assert.Equal(["3\n", "42\n", "0\n"], (await _tests.ListAsync(owner, q))!.Select(t => t.ExpectedOutput));   // LF, whatever the platform

        var check = await Check(owner, q);
        Assert.True(check.IsReady, check.Summary);

        await _questions.UpdateAsync(owner, q, new QuestionInput("Sum", "Add two numbers.", "", "python", QuestionDifficulty.Easy, "", false, ScoringMode.PartialCredit, "a, b = map(int, input().split())\nprint(a - b)\n"));
        var wrong = await Check(owner, q);
        Assert.False(wrong.IsReady);
        Assert.Equal([TestVerdict.Failed, TestVerdict.Failed, TestVerdict.Failed], wrong.Runs.Select(r => r.Verdict));
        Assert.Empty(Directory.Exists(_runsRoot) ? Directory.EnumerateDirectories(_runsRoot) : []);   // every run folder cleaned up
    }
}
