using System.Globalization;
using AdAstra.Application.Accounts;
using AdAstra.Application.Data;
using AdAstra.Application.Execution;
using AdAstra.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AdAstra.Application.Assessments;

/// <summary>
/// F-TCH-05 / F-TCH-06 (P05-F04/F05): runs the teacher's reference solution against the question's tests through the one
/// shared <see cref="ICodeExecutor"/> (a <see cref="ConcurrencyLimitedExecutor"/>, D-036). Rules held here:
/// <list type="bullet">
/// <item>only the question's owner checks or generates (<see cref="Permission.ManageQuestions"/>); a foreign, shared or missing id answers NotFound;</item>
/// <item><b>check:</b> the question becomes ready only when every test passed under its own comparison rule; a failed test
/// takes ready away; a run Ad Astra itself could not do (<see cref="ExecutionOutcome.InternalError"/>) decides nothing;</item>
/// <item><b>generate:</b> fills the empty expected outputs (or all of them when asked) from what the solution prints; all or
/// nothing; never sets ready itself (the outputs changed, so the check must run, which also catches a solution that prints
/// something different each time);</item>
/// <item>the question and tests are read once before the runs and again inside the write transaction: if anything changed
/// meanwhile, nothing is saved (<see cref="ReferenceSolutionError.Changed"/>), so a stale "ready" can never be written;</item>
/// <item>the first test runs alone: a solution that does not build is reported once instead of being compiled for every test;</item>
/// <item>audit rows carry the title and counts only, never a test's input or output; an internal error's detail (it may hold
/// paths) goes to the log only.</item>
/// </list>
/// </summary>
public sealed class ReferenceSolutionService(IAppDbContextFactory factory, Guard guard, ICodeExecutor executor, TimeProvider clock, ILogger<ReferenceSolutionService> log)
{
    // ---- the check (F-TCH-05) --------------------------------------------------------------------------------

    public async Task<ReferenceCheckResult> CheckAsync(Actor? actor, long questionId, CancellationToken ct = default)
    {
        await guard.RequireAsync(actor, Permission.ManageQuestions, "CheckReferenceSolution");

        var snapshot = await LoadAsync(actor!, questionId);
        if (snapshot is null) return ReferenceCheckResult.Refused(ReferenceSolutionError.NotFound);
        if (string.IsNullOrWhiteSpace(snapshot.Solution)) return ReferenceCheckResult.Refused(ReferenceSolutionError.NoSolution);
        if (snapshot.Tests.Count == 0) return ReferenceCheckResult.Refused(ReferenceSolutionError.NoTests);

        var batch = await RunAsync(snapshot, snapshot.Tests, ct);
        if (batch.Cancelled) return ReferenceCheckResult.Refused(ReferenceSolutionError.Cancelled);

        ReferenceCheckResult result;
        string details;
        if (batch.CompileFailure is { } failure)
        {
            result = new(null, false, Shown(failure.CompileOutput), []);
            details = $"{snapshot.Title}: does not compile";
        }
        else
        {
            var runs = snapshot.Tests.Select((t, i) => Judge(snapshot, t, batch.Results[i])).ToList();
            var passed = runs.Count(r => r.Verdict == TestVerdict.Passed);
            var notGraded = runs.Count(r => r.Verdict == TestVerdict.NotGraded);
            result = new(null, notGraded == 0 && passed == runs.Count, null, runs);
            details = $"{snapshot.Title}: {passed.ToString(CultureInfo.InvariantCulture)} of {runs.Count.ToString(CultureInfo.InvariantCulture)} tests passed"
                      + (notGraded > 0 ? $", {notGraded.ToString(CultureInfo.InvariantCulture)} could not run" : "");
        }

        var decided = result.CompileOutput is not null || result.Runs.All(r => r.Verdict != TestVerdict.NotGraded);
        var saved = await SaveAsync(actor!, snapshot, "ReferenceSolutionChecked", details, (question, _) =>
        {
            if (decided) question.IsReady = result.IsReady;   // an application error leaves the earlier answer standing
        });
        return saved ? result : ReferenceCheckResult.Refused(ReferenceSolutionError.Changed);
    }

    // ---- the generator (F-TCH-06) ----------------------------------------------------------------------------

    public async Task<GenerateResult> GenerateExpectedOutputsAsync(Actor? actor, long questionId, bool overwrite, CancellationToken ct = default)
    {
        await guard.RequireAsync(actor, Permission.ManageQuestions, "GenerateExpectedOutputs");

        var snapshot = await LoadAsync(actor!, questionId);
        if (snapshot is null) return GenerateResult.Refused(ReferenceSolutionError.NotFound);
        if (string.IsNullOrWhiteSpace(snapshot.Solution)) return GenerateResult.Refused(ReferenceSolutionError.NoSolution);
        var targets = snapshot.Tests.Where(t => overwrite || t.ExpectedOutput.Length == 0).ToList();
        if (targets.Count == 0) return GenerateResult.Refused(ReferenceSolutionError.NoTests);

        var batch = await RunAsync(snapshot, targets, ct);
        if (batch.Cancelled) return GenerateResult.Refused(ReferenceSolutionError.Cancelled);
        if (batch.CompileFailure is { } failure) return new(ReferenceSolutionError.RunFailed, Shown(failure.CompileOutput), []);

        var runs = targets.Select((t, i) =>
        {
            var r = batch.Results[i];
            var fits = r.StdOut.Length <= TestCaseRules.MaxTextLength;
            var problem = r.Outcome != ExecutionOutcome.Success ? Explain(snapshot, t, r)
                : !fits ? $"The output is longer than {TestCaseRules.MaxTextLength.ToString("N0", CultureInfo.InvariantCulture)} characters, so it can't be stored as an expected output."
                : "";
            return new GeneratedOutput(t.Position, t.IsHidden, r.Outcome == ExecutionOutcome.Success && fits, r.Outcome, problem);
        }).ToList();

        if (runs.Any(r => !r.Filled))
            return new(ReferenceSolutionError.RunFailed, null, runs.Select(r => r with { Filled = false }).ToList());

        var outputs = targets.Select((t, i) => (t.Id, batch.Results[i].StdOut)).ToDictionary(x => x.Id, x => x.StdOut);
        var details = $"{snapshot.Title}: {targets.Count.ToString(CultureInfo.InvariantCulture)} expected output{(targets.Count == 1 ? "" : "s")} filled";
        var saved = await SaveAsync(actor!, snapshot, "ExpectedOutputsGenerated", details, (question, tests) =>
        {
            foreach (var test in tests)
                if (outputs.TryGetValue(test.Id, out var output)) test.ExpectedOutput = output;
            question.IsReady = false;   // the tests changed: the check must run again
            question.UpdatedUtc = clock.GetUtcNow().UtcDateTime;
        });
        return saved ? new(null, null, runs) : GenerateResult.Refused(ReferenceSolutionError.Changed);
    }

    // ---- running ---------------------------------------------------------------------------------------------

    private sealed record Snapshot(long Id, string Title, string Language, string Solution, IReadOnlyList<TestKey> Tests);

    /// <summary>Everything about a test that a check or a generation depends on. Compared field by field before saving.</summary>
    private sealed record TestKey(long Id, int Position, string Input, string ExpectedOutput, bool IsHidden, string ComparisonKind, double AbsoluteTolerance, double RelativeTolerance, decimal Weight)
    {
        public static TestKey Of(TestCase t) => new(t.Id, t.Position, t.Input, t.ExpectedOutput, t.IsHidden, t.ComparisonKind, t.AbsoluteTolerance, t.RelativeTolerance, t.Weight);
    }

    private sealed record Batch(bool Cancelled, ExecutionResult? CompileFailure, ExecutionResult[] Results);

    private async Task<Snapshot?> LoadAsync(Actor actor, long questionId)
    {
        using var db = factory.Create();
        var q = await db.Questions.AsNoTracking().SingleOrDefaultAsync(x => x.Id == questionId && x.OwnerUserId == actor.UserId);
        if (q is null) return null;
        var tests = await db.TestCases.AsNoTracking().Where(t => t.QuestionId == questionId).OrderBy(t => t.Position).ToListAsync();
        return new Snapshot(q.Id, q.Title, q.Language, q.ReferenceSolution, tests.Select(TestKey.Of).ToList());
    }

    /// <summary>The first test alone (a build failure stops everything), then the rest side by side, at most <see cref="ReferenceSolutionRules.MaxParallelRuns"/> at once.</summary>
    private async Task<Batch> RunAsync(Snapshot s, IReadOnlyList<TestKey> tests, CancellationToken ct)
    {
        var results = new ExecutionResult[tests.Count];
        try
        {
            results[0] = await executor.ExecuteAsync(Request(s, tests[0]), ct);
            if (results[0].Outcome == ExecutionOutcome.CompileError) return new(false, results[0], results);

            var options = new ParallelOptions { MaxDegreeOfParallelism = ReferenceSolutionRules.MaxParallelRuns, CancellationToken = ct };
            await Parallel.ForEachAsync(Enumerable.Range(1, tests.Count - 1), options,
                async (i, token) => results[i] = await executor.ExecuteAsync(Request(s, tests[i]), token));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return new(true, null, results);
        }
        var cancelled = ct.IsCancellationRequested || results.Any(r => r.Outcome == ExecutionOutcome.Cancelled);
        return new(cancelled, null, results);
    }

    private static ExecutionRequest Request(Snapshot s, TestKey t) => new(s.Language, s.Solution, t.Input, ExecutionLimits.Default);

    private ReferenceTestRun Judge(Snapshot s, TestKey t, ExecutionResult r)
    {
        var verdict = ScoreCalculator.Verdict(r, t.ExpectedOutput, TestCaseService.PolicyOf(t.ComparisonKind, t.AbsoluteTolerance, t.RelativeTolerance));
        return new ReferenceTestRun(t.Position, t.IsHidden, verdict, r.Outcome, Shown(r.StdOut), verdict == TestVerdict.Passed ? Shown(r.StdErr) : Explain(s, t, r));
    }

    /// <summary>Why a run did not give a usable answer, in words for the teacher. An internal error's own message goes to the log only.</summary>
    private string Explain(Snapshot s, TestKey t, ExecutionResult r)
    {
        switch (r.Outcome)
        {
            case ExecutionOutcome.InternalError:
                log.LogWarning("Reference solution of question {QuestionId}, test {Position}: Ad Astra could not run it: {Message}", s.Id, t.Position, r.InternalMessage);
                return "Ad Astra could not run this test (see the log). This is not the solution's fault.";
            case ExecutionOutcome.TimedOut:
                return $"Stopped: it ran longer than {ExecutionLimits.Default.RunTimeout.TotalSeconds.ToString(CultureInfo.InvariantCulture)} seconds.";
            case ExecutionOutcome.OutputLimitExceeded:
                return "Stopped: it printed more than the output limit.";
            case ExecutionOutcome.CompileError:
                return Shown(r.CompileOutput);
            default:
                return Shown(r.StdErr);
        }
    }

    private static string Shown(string text) => text.Length <= ReferenceSolutionRules.MaxShownOutput ? text : text[..ReferenceSolutionRules.MaxShownOutput];

    // ---- saving ----------------------------------------------------------------------------------------------

    /// <summary>
    /// Re-reads the question and its tests inside one transaction and applies <paramref name="change"/> only when they are exactly
    /// what the runs used. False (and nothing written) when anything changed meanwhile.
    /// </summary>
    private async Task<bool> SaveAsync(Actor actor, Snapshot snapshot, string action, string details, Action<Question, List<TestCase>> change)
    {
        using var db = factory.Create();
        using var transaction = await db.Database.BeginTransactionAsync();
        var question = await db.Questions.SingleOrDefaultAsync(q => q.Id == snapshot.Id && q.OwnerUserId == actor.UserId);
        if (question is null || question.Language != snapshot.Language || question.ReferenceSolution != snapshot.Solution) return false;
        var tests = await db.TestCases.Where(t => t.QuestionId == snapshot.Id).OrderBy(t => t.Position).ToListAsync();
        if (!tests.Select(TestKey.Of).SequenceEqual(snapshot.Tests)) return false;

        change(question, tests);
        db.AuditEvents.Add(new AuditEvent
        {
            OccurredUtc = clock.GetUtcNow().UtcDateTime,
            ActorUserId = actor.UserId,
            Action = action,
            TargetType = "Question",
            TargetId = snapshot.Id.ToString(CultureInfo.InvariantCulture),
            Outcome = AuditOutcome.Succeeded,
            Details = details,
        });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return true;
    }
}
