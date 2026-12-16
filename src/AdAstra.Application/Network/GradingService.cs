using AdAstra.Application.Assessments;
using AdAstra.Application.Data;
using AdAstra.Application.Execution;
using AdAstra.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AdAstra.Application.Network;

/// <summary>
/// The one door through which the host runs a student's code against a frozen test (D-049). Student code on the host runs
/// only through this seam; the low-privilege account and firewall rule of D-035 are built behind it (P09), without
/// touching the grading code.
/// </summary>
public interface IHiddenTestRunner
{
    Task<ExecutionResult> RunAsync(ExecutionRequest request, CancellationToken ct = default);
}

/// <summary>The default runner: the one shared <see cref="ICodeExecutor"/> (a <see cref="ConcurrencyLimitedExecutor"/>, D-036).</summary>
public sealed class ExecutorHiddenTestRunner(ICodeExecutor executor) : IHiddenTestRunner
{
    public Task<ExecutionResult> RunAsync(ExecutionRequest request, CancellationToken ct = default) => executor.ExecuteAsync(request, ct);
}

/// <summary>What one call of <see cref="GradingService.GradeNextAsync"/> did.</summary>
public enum GradeOutcome
{
    /// <summary>No Queued submission to take (or none outside the skip set).</summary>
    NothingQueued,
    /// <summary>One submission was graded and saved.</summary>
    Graded,
    /// <summary>One was taken but could not be graded now (Ad Astra's own failure, a cancellation, or it vanished): it is Queued again.</summary>
    Requeued,
}

/// <summary>
/// P06-10: the grading step of the host's submission queue, one submission per call.
/// <list type="bullet">
/// <item>The oldest Queued row is claimed with one conditional update (Queued → Grading), so two workers never take the same row.</item>
/// <item>It runs against EVERY frozen test of the question (hidden included, in position order): the first test alone (a build
/// failure fails every test without running the rest), then the others side by side. The live bank tests are never read.</item>
/// <item>Score = <see cref="ScoreCalculator"/> (frozen mode, question points, frozen weights) × <see cref="SubmissionRules.ScoreFactor"/>
/// (assessment penalty, submission number), rounded to 2 decimals, halves up.</item>
/// <item>Status Graded, GradedUtc, Score and one result row per test are written in ONE transaction; earlier half-written
/// result rows of the same submission are replaced.</item>
/// <item>A test Ad Astra could not run (InternalError, a cancelled run, an exception) is not the student's failure: nothing is
/// graded and the row goes back to Queued; the caller decides when to try again (the skip set).</item>
/// <item>A row left in Grading by a crash goes back to Queued at start-up (<see cref="RecoverInterruptedAsync"/>).</item>
/// </list>
/// One <c>SubmissionGraded</c> audit row (actor null: the host) is written in the same transaction as the mark; it holds the attempt, the
/// number and the mark only. Nothing here logs code, input or output.
/// </summary>
public sealed class GradingService(IAppDbContextFactory factory, IHiddenTestRunner runner, TimeProvider clock, ILogger<GradingService> log)
{
    public const string GradedAction = "SubmissionGraded";

    private const int ClaimRounds = 10;

    /// <summary>Puts every Grading row back to Queued. Call once at host start-up, before the worker's first round. Returns how many.</summary>
    public async Task<int> RecoverInterruptedAsync()
    {
        using var db = factory.Create();
        return await db.Submissions.Where(s => s.Status == SubmissionStatus.Grading)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.Status, SubmissionStatus.Queued));
    }

    /// <summary>Takes the oldest Queued submission (not one in <paramref name="skip"/>) and grades it.</summary>
    public async Task<(GradeOutcome Outcome, long? SubmissionId)> GradeNextAsync(IReadOnlySet<long>? skip = null, CancellationToken ct = default)
    {
        var id = await ClaimAsync(skip, ct);
        if (id is null) return (GradeOutcome.NothingQueued, null);

        try
        {
            var job = await LoadAsync(id.Value);
            if (job is null) return (await RequeueAsync(id.Value), id);

            var results = await RunAllAsync(job, ct);
            if (results is null) return (await RequeueAsync(id.Value), id);

            return (await SaveAsync(job, results) ? GradeOutcome.Graded : await RequeueAsync(id.Value), id);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            log.LogWarning(ex, "Grading submission {SubmissionId} failed; it goes back to the queue.", id);
            return (await RequeueAsync(id.Value), id);
        }
        catch (OperationCanceledException)
        {
            await RequeueAsync(id.Value);
            throw;
        }
    }

    // ---- claim -----------------------------------------------------------------------------------------------

    private async Task<long?> ClaimAsync(IReadOnlySet<long>? skip, CancellationToken ct)
    {
        for (var round = 0; round < ClaimRounds; round++)
        {
            using var db = factory.Create();
            var query = db.Submissions.AsNoTracking().Where(s => s.Status == SubmissionStatus.Queued);
            if (skip is { Count: > 0 }) query = query.Where(s => !skip.Contains(s.Id));
            var next = await query.OrderBy(s => s.ReceivedUtc).ThenBy(s => s.Id).Select(s => (long?)s.Id).FirstOrDefaultAsync(ct);
            if (next is null) return null;

            var taken = await db.Submissions.Where(s => s.Id == next && s.Status == SubmissionStatus.Queued)
                .ExecuteUpdateAsync(u => u.SetProperty(s => s.Status, SubmissionStatus.Grading), ct);
            if (taken == 1) return next;
            // someone else took it between the read and the update: look again
        }
        return null;
    }

    private async Task<GradeOutcome> RequeueAsync(long id)
    {
        using var db = factory.Create();
        await db.Submissions.Where(s => s.Id == id && s.Status == SubmissionStatus.Grading)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.Status, SubmissionStatus.Queued));
        return GradeOutcome.Requeued;
    }

    // ---- load ------------------------------------------------------------------------------------------------

    private sealed record Test(long Id, string Input, string ExpectedOutput, string ComparisonKind, double AbsoluteTolerance, double RelativeTolerance, decimal Weight);

    private sealed record Job(long SubmissionId, long AttemptId, int Number, string Code, string Language, ScoringMode Mode, decimal Points, decimal Penalty, IReadOnlyList<Test> Tests);

    private async Task<Job?> LoadAsync(long id)
    {
        using var db = factory.Create();
        var s = await db.Submissions.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id);
        if (s is null) return null;
        var row = await db.AssessmentQuestions.AsNoTracking().SingleOrDefaultAsync(q => q.Id == s.AssessmentQuestionId);
        var attempt = await db.Attempts.AsNoTracking().SingleOrDefaultAsync(a => a.Id == s.AttemptId);
        if (row is null || attempt is null) return null;
        var penalty = await db.Assessments.AsNoTracking().Where(a => a.Id == attempt.AssessmentId).Select(a => a.PenaltyPercent).SingleAsync();
        var tests = await db.AssessmentTestCases.AsNoTracking().Where(t => t.AssessmentQuestionId == row.Id).OrderBy(t => t.Position)
            .Select(t => new Test(t.Id, t.Input, t.ExpectedOutput, t.ComparisonKind, t.AbsoluteTolerance, t.RelativeTolerance, t.Weight)).ToListAsync();
        var mode = Enum.TryParse<ScoringMode>(row.FrozenScoringMode, out var m) && Enum.IsDefined(m) ? m : ScoringMode.PartialCredit;
        return new Job(s.Id, s.AttemptId, s.Number, s.Code, row.FrozenLanguage ?? "", mode, row.Points, penalty, tests);
    }

    // ---- run -------------------------------------------------------------------------------------------------

    /// <summary>One result per test, in order; null when anything could not be graded now (the row is then retried).</summary>
    private async Task<ExecutionResult[]?> RunAllAsync(Job job, CancellationToken ct)
    {
        var results = new ExecutionResult[job.Tests.Count];
        if (results.Length == 0) return results;

        results[0] = await runner.RunAsync(Request(job, job.Tests[0]), ct);
        if (NotUsable(results[0])) return Report(job, results[0]);
        if (results[0].Outcome == ExecutionOutcome.CompileError)
        {
            Array.Fill(results, results[0]);   // the program does not build: every test fails the same way
            return results;
        }

        var options = new ParallelOptions { MaxDegreeOfParallelism = ReferenceSolutionRules.MaxParallelRuns, CancellationToken = ct };
        await Parallel.ForEachAsync(Enumerable.Range(1, results.Length - 1), options,
            async (i, token) => results[i] = await runner.RunAsync(Request(job, job.Tests[i]), token));
        return results.Any(NotUsable) ? Report(job, results.First(NotUsable)) : results;
    }

    private static bool NotUsable(ExecutionResult r) => r.Outcome is ExecutionOutcome.InternalError or ExecutionOutcome.Cancelled;

    /// <summary>The detail of an internal error may hold paths: it goes to the log only, never to a student.</summary>
    private ExecutionResult[]? Report(Job job, ExecutionResult failure)
    {
        log.LogWarning("Submission {SubmissionId}: a test could not be run ({Outcome}): {Message}", job.SubmissionId, failure.Outcome, failure.InternalMessage);
        return null;
    }

    private static ExecutionRequest Request(Job job, Test test) => new(job.Language, job.Code, test.Input, ExecutionLimits.Default);

    // ---- save ------------------------------------------------------------------------------------------------

    private async Task<bool> SaveAsync(Job job, ExecutionResult[] results)
    {
        var verdicts = job.Tests.Select((t, i) => ScoreCalculator.Verdict(results[i], t.ExpectedOutput,
            TestCaseService.PolicyOf(t.ComparisonKind, t.AbsoluteTolerance, t.RelativeTolerance))).ToList();
        var outcomes = job.Tests.Select((t, i) => TestCaseOutcome.From(t.Weight, verdicts[i])).ToList();
        var earned = ScoreCalculator.Calculate(job.Points, job.Mode, outcomes).Earned;
        var score = Math.Round(SubmissionRules.ApplyPenalty(earned, job.Penalty, job.Number), 2, MidpointRounding.AwayFromZero);

        using var db = factory.Create();
        using var transaction = await db.Database.BeginTransactionAsync();
        var done = await db.Submissions.Where(s => s.Id == job.SubmissionId && s.Status == SubmissionStatus.Grading)
            .ExecuteUpdateAsync(u => u
                .SetProperty(s => s.Status, SubmissionStatus.Graded)
                .SetProperty(s => s.GradedUtc, clock.GetUtcNow().UtcDateTime)
                .SetProperty(s => s.Score, (decimal?)score));
        if (done != 1) return false;   // it vanished or someone else settled it: nothing is written

        await db.SubmissionResults.Where(r => r.SubmissionId == job.SubmissionId).ExecuteDeleteAsync();
        db.SubmissionResults.AddRange(job.Tests.Select((t, i) => new SubmissionResult
        {
            SubmissionId = job.SubmissionId,
            AssessmentTestCaseId = t.Id,
            Outcome = results[i].Outcome.ToString(),
            Verdict = verdicts[i].ToString(),
        }));
        // The mark is the only result in the row: no code, no output, no per-test or hidden-test detail (D-049).
        db.AuditEvents.Add(new AuditEvent
        {
            OccurredUtc = clock.GetUtcNow().UtcDateTime,
            ActorUserId = null,                       // the host itself, not a person
            Action = GradedAction,
            TargetType = "Submission",
            TargetId = job.SubmissionId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Outcome = AuditOutcome.Succeeded,
            Details = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"attempt {job.AttemptId}, number {job.Number}, score {score:F2}"),
        });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return true;
    }
}

/// <summary>How the worker paces itself.</summary>
/// <param name="Parallelism">How many submissions are graded at once (each runs its tests side by side; the shared executor still limits what is inside the engine, D-036).</param>
/// <param name="IdleDelay">How long to wait when the queue is empty.</param>
/// <param name="RetryAfter">How long a row that could not be run waits before it is tried again the first time.</param>
/// <param name="MaxRetryAfter">The longest a row waits: each failed try doubles the wait up to this. Null = no growth (always <paramref name="RetryAfter"/>). A row is never given up on: a student's submission must not be lost because the compiler was missing for an hour.</param>
public sealed record GradingWorkerOptions(int Parallelism, TimeSpan IdleDelay, TimeSpan RetryAfter, TimeSpan? MaxRetryAfter = null)
{
    public static GradingWorkerOptions Default { get; } = new(Math.Max(2, Environment.ProcessorCount / 2), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(5));
}

/// <summary>
/// The loop around <see cref="GradingService"/> (P06-10). At start it puts rows left in Grading back to Queued, then
/// <see cref="GradingWorkerOptions.Parallelism"/> loops take submissions one at a time. A row Ad Astra could not run waits
/// <see cref="GradingWorkerOptions.RetryAfter"/> in a skip list, so it never blocks the rows behind it. A failure of the
/// loop itself (a locked database, say) is logged and the loop waits and goes on: the queue must outlive any one error.
/// Cancelling ends it without an exception; the run in flight is cut short and its row goes back to Queued.
/// </summary>
public sealed class GradingWorker(GradingService grading, GradingWorkerOptions options, TimeProvider clock, ILogger<GradingWorker> log)
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<long, DateTimeOffset> _retryAt = new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<long, int> _failures = new();

    public async Task RunAsync(CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(options.Parallelism, 1);
        try
        {
            var recovered = await grading.RecoverInterruptedAsync();
            if (recovered > 0) log.LogInformation("{Count} interrupted submission(s) put back in the queue.", recovered);
            await Task.WhenAll(Enumerable.Range(0, options.Parallelism).Select(_ => LoopAsync(ct)));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // asked to stop
        }
    }

    /// <summary>How long a row waits after its <paramref name="failures"/>-th failed try: the first wait, doubled each time, never over the cap.</summary>
    public static TimeSpan RetryDelay(GradingWorkerOptions options, int failures)
    {
        var cap = options.MaxRetryAfter ?? options.RetryAfter;
        var delay = options.RetryAfter;
        for (var i = 1; i < failures && delay < cap; i++) delay += delay;
        return delay < cap ? delay : cap;
    }

    private async Task LoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var wait = true;
            try
            {
                var now = clock.GetUtcNow();
                var skip = _retryAt.Where(r => r.Value > now).Select(r => r.Key).ToHashSet();
                var (outcome, id) = await grading.GradeNextAsync(skip, ct);
                switch (outcome)
                {
                    case GradeOutcome.Graded:
                        _retryAt.TryRemove(id!.Value, out _);
                        _failures.TryRemove(id.Value, out _);
                        wait = false;
                        break;
                    case GradeOutcome.Requeued:
                        var failures = _failures.AddOrUpdate(id!.Value, 1, (_, n) => n + 1);
                        _retryAt[id.Value] = clock.GetUtcNow() + RetryDelay(options, failures);
                        wait = false;
                        break;
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                log.LogError(ex, "The grading loop failed; waiting before it goes on.");
            }

            if (!wait) continue;
            try { await Task.Delay(options.IdleDelay, clock, ct); }
            catch (OperationCanceledException) { return; }
        }
    }
}
