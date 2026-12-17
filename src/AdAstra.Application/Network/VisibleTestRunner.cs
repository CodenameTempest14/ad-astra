using AdAstra.Application.Assessments;
using AdAstra.Application.Execution;
using Microsoft.Extensions.Logging;

namespace AdAstra.Application.Network;

/// <summary>One visible test after a local Run: what went in, what came out, and the verdict under the test's own rule.</summary>
/// <param name="Outcome">How the run ended (a compile error is the same for every test).</param>
/// <param name="Passed">Succeeded AND the output matches under the test's rule (<see cref="ScoreCalculator.Passed"/>), as the host judges it.</param>
public sealed record VisibleTestResult(
    int Position,
    string Input,
    string ExpectedOutput,
    string ComparisonDescription,
    ExecutionOutcome Outcome,
    bool Passed,
    string StdOut,
    string StdErr,
    string CompileOutput);

/// <summary>
/// What a Run on the lab PC gave. <see cref="Tests"/> holds a result for every visible test, in order, unless Ad Astra itself
/// could not run the program (<see cref="CouldNotRun"/>: a missing toolchain, a broken temp folder): then it holds only the
/// tests finished before that, and the student is told it was not their program's fault. The detail of such a failure
/// goes to the log only (it may hold paths).
/// </summary>
/// <param name="HiddenCount">How many hidden tests the question has. They are never run on the lab PC (D-049): only the host has them.</param>
public sealed record VisibleRunReport(IReadOnlyList<VisibleTestResult> Tests, int VisibleTotal, int HiddenCount, bool CouldNotRun)
{
    public int PassedCount => Tests.Count(t => t.Passed);
}

/// <summary>
/// P06-15 (D-048): Run on the lab PC. Runs the student's code against the question's VISIBLE tests through this PC's own
/// engine (the shared <see cref="ICodeExecutor"/>), with no network: it is given no host client, so a Run works the same with
/// the teacher's PC away. Each test is judged by its own rule with the same function the host's grading uses, so a visible
/// test that passes here passes there. Hidden tests do not exist on a lab PC (the question only holds their number).
/// </summary>
public sealed class VisibleTestRunner(ICodeExecutor executor, ILogger<VisibleTestRunner> log)
{
    /// <summary>
    /// Runs the visible tests one after another (one student on this PC; the shared executor limits the engine anyway).
    /// The first run decides whether the program builds: a compile error is shown on every test without running again.
    /// </summary>
    /// <exception cref="OperationCanceledException">The Run was cancelled; no further test starts.</exception>
    public async Task<VisibleRunReport> RunAsync(AttemptQuestion question, string code, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(code);
        var visible = question.Tests.Visible;
        var results = new List<VisibleTestResult>(visible.Count);

        foreach (var test in visible)
        {
            ct.ThrowIfCancellationRequested();
            // The host's own limits (GradingService uses the same): a visible test behaves here as it will there.
            var run = await executor.ExecuteAsync(new ExecutionRequest(question.Language, code, test.Input, ExecutionLimits.Default), ct);
            ct.ThrowIfCancellationRequested();
            if (run.Outcome is ExecutionOutcome.InternalError or ExecutionOutcome.Cancelled)
            {
                // The detail may hold paths: the log only, never the student (the report just says "could not run").
                log.LogWarning("Run: visible test {Position} could not be run ({Outcome}): {Message}", test.Position, run.Outcome, run.InternalMessage);
                return new VisibleRunReport(results, visible.Count, question.Tests.HiddenCount, CouldNotRun: true);
            }

            if (run.Outcome == ExecutionOutcome.CompileError)
                return new VisibleRunReport([.. visible.Select(t => Result(t, run))], visible.Count, question.Tests.HiddenCount, CouldNotRun: false);

            results.Add(Result(test, run));
        }
        return new VisibleRunReport(results, visible.Count, question.Tests.HiddenCount, CouldNotRun: false);
    }

    private static VisibleTestResult Result(StudentTestCase test, ExecutionResult run) => new(
        test.Position, test.Input, test.ExpectedOutput, test.ComparisonDescription, run.Outcome,
        ScoreCalculator.Passed(run, test.ExpectedOutput, test.Policy()),
        run.StdOut, run.StdErr, run.CompileOutput);
}
