using System.Globalization;
using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Application.Data;
using AdAstra.Application.Execution;
using AdAstra.Domain;
using Microsoft.EntityFrameworkCore;

namespace AdAstra.Application.Network;

/// <summary>Why a start was refused. One answer per case the student can act on; nothing more (D-042).</summary>
public enum StartAttemptError
{
    /// <summary>Not given to this student: unknown, a draft, another class, an archived term. One answer for all.</summary>
    NotFound,
    /// <summary>Given to the student, but their own window has not opened yet.</summary>
    NotOpenYet,
    /// <summary>The own window has ended, the assessment was closed, or the student's attempt is over.</summary>
    Ended,
}

/// <summary>The attempt (new or resumed), or why not.</summary>
public sealed record StartAttemptResult(AttemptResponse? Attempt, StartAttemptError? Error)
{
    public bool Succeeded => Error is null;

    internal static readonly StartAttemptResult NotFound = new(null, StartAttemptError.NotFound);
    internal static readonly StartAttemptResult NotOpenYet = new(null, StartAttemptError.NotOpenYet);
    internal static readonly StartAttemptResult Ended = new(null, StartAttemptError.Ended);
}

/// <summary>Why a draft was not kept (s96).</summary>
public enum SaveDraftError
{
    /// <summary>Not this student's attempt (unknown, another student's, no longer given to them) or no such question in it.</summary>
    NotFound,
    /// <summary>The attempt is over: its stored deadline is reached, it is no longer in progress, or the assessment was closed.</summary>
    Ended,
    /// <summary>The code is longer than <see cref="QuestionRules.MaxCodeLength"/> characters.</summary>
    CodeTooLong,
}

/// <summary>The time the host kept the draft, or why not.</summary>
public sealed record SaveDraftResult(DraftSavedResponse? Saved, SaveDraftError? Error)
{
    public bool Succeeded => Error is null;

    internal static readonly SaveDraftResult NotFound = new(null, SaveDraftError.NotFound);
    internal static readonly SaveDraftResult Ended = new(null, SaveDraftError.Ended);
    internal static readonly SaveDraftResult CodeTooLong = new(null, SaveDraftError.CodeTooLong);
}

/// <summary>Why a submission was not received (s97).</summary>
public enum SubmitError
{
    /// <summary>Not this student's attempt (unknown, another student's, no longer given to them) or no such question in it.</summary>
    NotFound,
    /// <summary>The attempt is over: its stored deadline is reached, it is no longer in progress, or the assessment was closed.</summary>
    Ended,
    /// <summary>The code is longer than <see cref="QuestionRules.MaxCodeLength"/> characters.</summary>
    CodeTooLong,
    /// <summary>Every submission the assessment allows for this question has been made (<see cref="SubmissionRules.CheckNext"/>).</summary>
    LimitReached,
    /// <summary>The idempotency key was already used in this attempt for another question or other code: a lab PC fault.</summary>
    KeyReused,
}

/// <summary>The receipt (a new submission, or the first one again for a re-sent key), or why not.</summary>
public sealed record SubmitResult(SubmissionReceipt? Receipt, SubmitError? Error)
{
    public bool Succeeded => Error is null;

    internal static readonly SubmitResult NotFound = new(null, SubmitError.NotFound);
    internal static readonly SubmitResult Ended = new(null, SubmitError.Ended);
    internal static readonly SubmitResult CodeTooLong = new(null, SubmitError.CodeTooLong);
    internal static readonly SubmitResult LimitReached = new(null, SubmitError.LimitReached);
    internal static readonly SubmitResult KeyReused = new(null, SubmitError.KeyReused);
}

/// <summary>Why results were not given (s98): one answer, as for a draft.</summary>
public enum ResultsError
{
    /// <summary>Not this student's attempt (unknown, another student's, no longer given to them).</summary>
    NotFound,
}

/// <summary>The results the student may see now, or why not.</summary>
public sealed record ResultsResult(ResultsResponse? Results, ResultsError? Error)
{
    public bool Succeeded => Error is null;

    internal static readonly ResultsResult NotFound = new(null, ResultsError.NotFound);
}

/// <summary>
/// P6 plan step 5 (s95): a student starts, or comes back to, their attempt at an assessment (<c>POST /api/attempts</c>,
/// P06-08). The first student data the host writes. The rules:
/// <list type="bullet">
/// <item>Students only (<see cref="Permission.TakeAssessments"/>), checked here (D-047).</item>
/// <item>Which assessments and which window: <see cref="StudentWindows"/>, the same rule as "my assessments". Not given
/// to the student (unknown, draft, another class, archived term, left the class) = NotFound, one answer for all, so a
/// student cannot probe for other classes' assessments.</item>
/// <item>A Closed assessment = Ended, also for a resume. Before the own opening time = NotOpenYet (the opening moment
/// counts as open). At or after the own closing time = Ended.</item>
/// <item>New attempt: the start is the HOST's clock now; the deadline is the earlier of start + own time limit and the
/// own closing time, none if neither exists. Both are recorded once (DATABASE.md §3.8): a resume returns them as
/// stored, even if the schedule or the accommodation changed since.</item>
/// <item>One attempt per student and assessment (unique index): a second call resumes it while it is in progress and
/// its deadline is not reached; otherwise Ended. Two starts at the same moment: the index refuses the second insert,
/// which then finds the first one's row.</item>
/// <item>Audit: one Succeeded row for a new attempt (assessment id, attempt id, deadline); none for a resume or a window
/// refusal (the student's ordinary use); a Guard refusal writes its own.</item>
/// </list>
/// What leaves: <see cref="StudentProjection.Attempt"/> over the frozen copy only (D-044, D-049).
/// </summary>
public sealed class AttemptService(IAppDbContextFactory factory, Guard guard, TimeProvider clock)
{
    public const string StartAction = "StartAttempt";
    public const string SaveDraftAction = "SaveDraft";
    public const string SubmitAction = "Submit";
    public const string ResultsAction = "Results";

    /// <summary>
    /// s98: what the student may see of their marks for their own attempt (<c>GET /api/attempts/{id}/results</c>). The rules:
    /// <list type="bullet">
    /// <item>Students only (<see cref="Permission.TakeAssessments"/>). The same lookup as a draft: the caller's own attempt,
    /// still given to them; else NotFound, one answer.</item>
    /// <item>Every question of the frozen copy, in position order, from its LATEST graded submission (highest number with
    /// status Graded; owner, s98: latest, not best). A later one still Queued or Grading does not hide it.</item>
    /// <item>Visible tests: passed and total. Hidden tests: the total, and the passed count only once released; never
    /// anything else of them (D-049). Only a <c>Passed</c> verdict is a pass.</item>
    /// <item>Score and hidden passes only when <see cref="FeedbackRules.MayShow"/> says so, with "closed" =
    /// <see cref="AfterCloseReachedAsync"/>.</item>
    /// <item>No audit row: reading one's own results is ordinary use (as a listing).</item>
    /// </list>
    /// </summary>
    public async Task<ResultsResult> ResultsAsync(Actor? actor, long attemptId)
    {
        await guard.RequireAsync(actor, Permission.TakeAssessments, ResultsAction);
        var me = actor!.UserId;
        var now = clock.GetUtcNow().UtcDateTime;

        using var db = factory.Create();
        var attempt = await db.Attempts.AsNoTracking().SingleOrDefaultAsync(a => a.Id == attemptId && a.StudentUserId == me);
        if (attempt is null) return ResultsResult.NotFound;
        var window = (await StudentWindows.ForAsync(db, me, now, Takeable, attempt.AssessmentId)).SingleOrDefault();
        if (window is null) return ResultsResult.NotFound;

        var release = await db.Assessments.AsNoTracking().Where(a => a.Id == attempt.AssessmentId).Select(a => a.FeedbackRelease).SingleAsync();
        var released = FeedbackRules.MayShow(release,
            window.Status == AssessmentStatus.Closed || await AfterCloseReachedAsync(db, attempt.AssessmentId, now));

        var rows = await db.AssessmentQuestions.AsNoTracking().Where(q => q.AssessmentId == attempt.AssessmentId)
            .OrderBy(q => q.Position).Select(q => new { q.Id, q.Position, q.Points }).ToListAsync();
        var rowIds = rows.Select(r => r.Id).ToList();
        var hiddenByTest = await db.AssessmentTestCases.AsNoTracking().Where(t => rowIds.Contains(t.AssessmentQuestionId))
            .Select(t => new { t.Id, t.AssessmentQuestionId, t.IsHidden }).ToListAsync();

        // The latest graded submission of each question: the highest number among the Graded ones.
        var latest = (await db.Submissions.AsNoTracking()
                .Where(s => s.AttemptId == attempt.Id && s.Status == SubmissionStatus.Graded)
                .Select(s => new { s.Id, s.AssessmentQuestionId, s.Number, s.Score }).ToListAsync())
            .GroupBy(s => s.AssessmentQuestionId)
            .ToDictionary(g => g.Key, g => g.MaxBy(s => s.Number)!);
        var latestIds = latest.Values.Select(s => s.Id).ToList();
        var passedTests = (await db.SubmissionResults.AsNoTracking()
                .Where(r => latestIds.Contains(r.SubmissionId) && r.Verdict == nameof(TestVerdict.Passed))
                .Select(r => r.AssessmentTestCaseId).ToListAsync())
            .ToHashSet();

        var questions = rows.Select(row =>
        {
            var tests = hiddenByTest.Where(t => t.AssessmentQuestionId == row.Id).ToList();
            var visible = tests.Where(t => !t.IsHidden).ToList();
            var hidden = tests.Where(t => t.IsHidden).ToList();
            if (!latest.TryGetValue(row.Id, out var shown))
                return new QuestionResult(row.Position, row.Points, null, null, 0, visible.Count, null, hidden.Count);
            return new QuestionResult(row.Position, row.Points, shown.Number,
                released ? shown.Score : null,
                visible.Count(t => passedTests.Contains(t.Id)), visible.Count,
                released ? hidden.Count(t => passedTests.Contains(t.Id)) : null, hidden.Count);
        }).ToList();
        return new ResultsResult(new ResultsResponse(attempt.Id, released, questions), null);
    }

    /// <summary>
    /// "After close" by time (F-TCH-13): true once the LAST end of the assessment has passed for EVERY student it is given
    /// to, the end itself counting as passed. Each class window is taken with no accommodation and with every
    /// accommodation of the assessment applied to it. That over-counts (an accommodation applied to a class its student
    /// is not in), which can only make the release later, never earlier. A window with no end, or no window at all, is
    /// false: the feedback then waits for the teacher to close the assessment (fail-closed).
    /// </summary>
    private static async Task<bool> AfterCloseReachedAsync(IAppDbContext db, long assessmentId, DateTime now)
    {
        var windows = (await db.AssessmentSections.AsNoTracking().Where(w => w.AssessmentId == assessmentId)
                .Select(w => new { w.OpensUtc, w.ClosesUtc, w.TimeLimitMinutes }).ToListAsync())
            .Select(w => new ScheduleEntry(0, w.OpensUtc, w.ClosesUtc, w.TimeLimitMinutes)).ToList();
        if (windows.Count == 0) return false;
        var accommodations = (await db.Accommodations.AsNoTracking().Where(x => x.AssessmentId == assessmentId)
                .Select(x => new { x.StudentUserId, x.ExtraMinutes, x.OpensUtc, x.ClosesUtc }).ToListAsync())
            .Select(x => (AccommodationEntry?)new AccommodationEntry(x.StudentUserId, x.ExtraMinutes, x.OpensUtc, x.ClosesUtc))
            .Prepend(null).ToList();

        foreach (var w in windows)
            foreach (var a in accommodations)
                if (AccommodationRules.Effective(w, a).ClosesUtc is not { } closes || now < closes) return false;
        return true;
    }

    /// <summary>How often a submission that lost its number to another one reads again before giving up (one student's own requests).</summary>
    private const int SubmitRounds = 10;

    /// <summary>
    /// s97: hand in one question's code of the student's own attempt (D-048). The rules, in order:
    /// <list type="bullet">
    /// <item>Students only (<see cref="Permission.TakeAssessments"/>). A null code or an empty key is a programming error:
    /// a lab PC that forgot the key would otherwise fold all its submissions into one.</item>
    /// <item>The same lookup as a draft: the caller's own attempt, still given to them, a question it has; else NotFound.
    /// It comes first, so a key never answers for anyone else's attempt.</item>
    /// <item>A key already used in this attempt returns the FIRST receipt, before the deadline and the limit are looked
    /// at: a retry of a submission made in time is never refused because the link came back late. The same key for
    /// another question or other code is a lab PC fault: KeyReused.</item>
    /// <item>A Closed assessment, an attempt no longer in progress, or the STORED deadline reached = Ended.</item>
    /// <item>At most <see cref="QuestionRules.MaxCodeLength"/> characters, else CodeTooLong.</item>
    /// <item>The number is the submissions made for this question + 1; the assessment's frozen <c>MaxSubmissions</c>
    /// through <see cref="SubmissionRules.CheckNext"/>, else LimitReached.</item>
    /// <item>The row (Queued, host time) and one Succeeded audit row in one transaction. Ended and LimitReached write a
    /// Refused audit row: a hand-in that did not count is something a teacher may be asked about.</item>
    /// </list>
    /// Two requests at once: the database's unique keys decide. One that loses on the key returns the winner's receipt;
    /// one that loses its number reads again and takes the next one, the limit checked again.
    /// </summary>
    public async Task<SubmitResult> SubmitAsync(Actor? actor, SubmitRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(actor, Permission.TakeAssessments, SubmitAction);
        ArgumentNullException.ThrowIfNull(request.Code);
        if (request.IdempotencyKey == Guid.Empty)
            throw new ArgumentException("A submission needs an idempotency key chosen by the lab PC.", nameof(request));
        var me = actor!.UserId;
        var now = clock.GetUtcNow().UtcDateTime;

        for (var round = 1; round <= SubmitRounds; round++)
        {
            Submission row;
            using (var db = factory.Create())
            {
                var attempt = await db.Attempts.AsNoTracking().SingleOrDefaultAsync(a => a.Id == request.AttemptId && a.StudentUserId == me);
                if (attempt is null) return SubmitResult.NotFound;
                var window = (await StudentWindows.ForAsync(db, me, now, Takeable, attempt.AssessmentId)).SingleOrDefault();
                if (window is null) return SubmitResult.NotFound;
                var question = await db.AssessmentQuestions.AsNoTracking()
                    .Where(q => q.AssessmentId == attempt.AssessmentId && q.Position == request.QuestionPosition)
                    .Select(q => (long?)q.Id).SingleOrDefaultAsync();
                if (question is null) return SubmitResult.NotFound;

                var earlier = await db.Submissions.AsNoTracking()
                    .SingleOrDefaultAsync(s => s.AttemptId == attempt.Id && s.IdempotencyKey == request.IdempotencyKey);
                if (earlier is not null) return Resent(earlier, question.Value, request.Code);

                if (window.Status == AssessmentStatus.Closed || !IsRunning(attempt, now))
                    return await RefusedAsync(db, me, attempt.Id, now, $"question {request.QuestionPosition}: ended", SubmitResult.Ended);
                if (request.Code.Length > QuestionRules.MaxCodeLength) return SubmitResult.CodeTooLong;

                var made = await db.Submissions.CountAsync(s => s.AttemptId == attempt.Id && s.AssessmentQuestionId == question.Value);
                var max = await db.Assessments.Where(a => a.Id == attempt.AssessmentId).Select(a => a.MaxSubmissions).SingleAsync();
                var next = SubmissionRules.CheckNext(max, made);
                if (!next.Allowed)
                    return await RefusedAsync(db, me, attempt.Id, now, $"question {request.QuestionPosition}: limit reached", SubmitResult.LimitReached);

                row = new Submission
                {
                    AttemptId = attempt.Id,
                    AssessmentQuestionId = question.Value,
                    Number = next.SubmissionNumber,
                    Code = request.Code,
                    IdempotencyKey = request.IdempotencyKey,
                    ReceivedUtc = now,
                };
            }

            using (var db = factory.Create())
            {
                // One transaction: the submission and its audit row are kept together or not at all.
                using var transaction = await db.Database.BeginTransactionAsync();
                db.Submissions.Add(row);
                try
                {
                    await db.SaveChangesAsync();
                }
                catch (DbUpdateException)
                {
                    // Another request won by a hair: it took this key (the next round finds it and answers with its
                    // receipt) or this number (the next round counts it and takes the next number, or hits the limit).
                    continue;
                }

                db.AuditEvents.Add(new AuditEvent
                {
                    OccurredUtc = now,
                    ActorUserId = me,
                    Action = SubmitAction,
                    TargetType = "Submission",
                    TargetId = row.Id.ToString(CultureInfo.InvariantCulture),
                    Outcome = AuditOutcome.Succeeded,
                    Details = string.Create(CultureInfo.InvariantCulture,
                        $"attempt {row.AttemptId}, question {request.QuestionPosition}, number {row.Number}"),
                });
                await db.SaveChangesAsync();
                await transaction.CommitAsync();
                return new SubmitResult(new SubmissionReceipt(row.Id, row.Number, row.ReceivedUtc), null);
            }
        }

        throw new InvalidOperationException($"The submission lost its number {SubmitRounds} times in a row.");
    }

    /// <summary>The first receipt for a re-sent key, if it is the same hand-in (same question, same code).</summary>
    private static SubmitResult Resent(Submission earlier, long questionRowId, string code) =>
        earlier.AssessmentQuestionId == questionRowId && string.Equals(earlier.Code, code, StringComparison.Ordinal)
            ? new SubmitResult(new SubmissionReceipt(earlier.Id, earlier.Number, earlier.ReceivedUtc), null)
            : SubmitResult.KeyReused;

    private static async Task<SubmitResult> RefusedAsync(IAppDbContext db, long me, long attemptId, DateTime now, string details, SubmitResult answer)
    {
        db.AuditEvents.Add(new AuditEvent
        {
            OccurredUtc = now,
            ActorUserId = me,
            Action = SubmitAction,
            TargetType = "Attempt",
            TargetId = attemptId.ToString(CultureInfo.InvariantCulture),
            Outcome = AuditOutcome.Refused,
            Details = details,
        });
        await db.SaveChangesAsync();
        return answer;
    }

    /// <summary>
    /// s96: keep the code of one question of the student's own attempt (autosave). The rules, in order:
    /// <list type="bullet">
    /// <item>Students only (<see cref="Permission.TakeAssessments"/>).</item>
    /// <item>The attempt must be the caller's own AND its assessment still given to them (<see cref="StudentWindows"/>,
    /// as for a resume); the question position must exist in it. Anything else is one answer, NotFound, so a student
    /// cannot tell another student's attempt from one that does not exist.</item>
    /// <item>A Closed assessment, an attempt no longer in progress, or the STORED deadline reached = Ended. The window
    /// itself is not looked at again: a teacher moving it after the start neither locks the student out nor extends
    /// the attempt (s95 decision 6).</item>
    /// <item>At most <see cref="QuestionRules.MaxCodeLength"/> characters (the limit of a question's own code).</item>
    /// <item>One row per question, overwritten, stamped with the host's clock. No audit row: autosave is ordinary use
    /// and would flood the log; a Guard refusal writes its own.</item>
    /// </list>
    /// </summary>
    public async Task<SaveDraftResult> SaveDraftAsync(Actor? actor, SaveDraftRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(actor, Permission.TakeAssessments, SaveDraftAction);
        ArgumentNullException.ThrowIfNull(request.Code);
        var me = actor!.UserId;
        var now = clock.GetUtcNow().UtcDateTime;

        long questionRowId;
        using (var db = factory.Create())
        {
            var attempt = await db.Attempts.AsNoTracking().SingleOrDefaultAsync(a => a.Id == request.AttemptId && a.StudentUserId == me);
            if (attempt is null) return SaveDraftResult.NotFound;
            var window = (await StudentWindows.ForAsync(db, me, now, Takeable, attempt.AssessmentId)).SingleOrDefault();
            if (window is null) return SaveDraftResult.NotFound;
            var question = await db.AssessmentQuestions.AsNoTracking()
                .Where(q => q.AssessmentId == attempt.AssessmentId && q.Position == request.QuestionPosition)
                .Select(q => (long?)q.Id).SingleOrDefaultAsync();
            if (question is null) return SaveDraftResult.NotFound;
            if (window.Status == AssessmentStatus.Closed || !IsRunning(attempt, now)) return SaveDraftResult.Ended;
            if (request.Code.Length > QuestionRules.MaxCodeLength) return SaveDraftResult.CodeTooLong;
            questionRowId = question.Value;

            // Overwrite the row if there is one (one statement, so it cannot half-happen) ...
            if (await OverwriteAsync(db, request.AttemptId, questionRowId, request.Code, now))
                return new SaveDraftResult(new DraftSavedResponse(now), null);
        }

        // ... else add it. A second save of the same question may add it first (two autosaves crossing on a slow link):
        // the key refuses this insert, and the code is then written over that row instead.
        using (var db = factory.Create())
        {
            db.Drafts.Add(new Draft { AttemptId = request.AttemptId, AssessmentQuestionId = questionRowId, Code = request.Code, SavedUtc = now });
            try
            {
                await db.SaveChangesAsync();
                return new SaveDraftResult(new DraftSavedResponse(now), null);
            }
            catch (DbUpdateException)
            {
                // Lost the insert: overwrite the winner's row below, from a fresh context.
            }
        }

        using var again = factory.Create();
        if (!await OverwriteAsync(again, request.AttemptId, questionRowId, request.Code, now))
            throw new InvalidOperationException("The draft row was neither added nor found.");
        return new SaveDraftResult(new DraftSavedResponse(now), null);
    }

    private static bool IsRunning(Attempt attempt, DateTime now) =>
        attempt.Status == AttemptStatus.InProgress && (attempt.DeadlineUtc is not { } deadline || now < deadline);

    private static async Task<bool> OverwriteAsync(IAppDbContext db, long attemptId, long questionRowId, string code, DateTime now) =>
        await db.Drafts.Where(d => d.AttemptId == attemptId && d.AssessmentQuestionId == questionRowId)
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.Code, code).SetProperty(d => d.SavedUtc, now)) == 1;

    private static readonly AssessmentStatus[] Takeable = [AssessmentStatus.Published, AssessmentStatus.Closed];

    public async Task<StartAttemptResult> StartAsync(Actor? actor, long assessmentId)
    {
        await guard.RequireAsync(actor, Permission.TakeAssessments, StartAction);
        var me = actor!.UserId;
        var now = clock.GetUtcNow().UtcDateTime;

        StudentWindow? window;
        Attempt? existing;
        using (var db = factory.Create())
        {
            window = (await StudentWindows.ForAsync(db, me, now, Takeable, assessmentId)).SingleOrDefault();
            if (window is null) return StartAttemptResult.NotFound;
            if (window.Status == AssessmentStatus.Closed) return StartAttemptResult.Ended;
            existing = await db.Attempts.AsNoTracking().SingleOrDefaultAsync(a => a.AssessmentId == assessmentId && a.StudentUserId == me);
        }

        if (existing is null)
        {
            if (window.NotOpenYet(now)) return StartAttemptResult.NotOpenYet;
            if (window.Ended) return StartAttemptResult.Ended;
            existing = await CreateAsync(me, assessmentId, now, DeadlineOf(now, window));
        }

        if (!IsRunning(existing, now)) return StartAttemptResult.Ended;
        return new StartAttemptResult(await ProjectAsync(existing), null);
    }

    /// <summary>The earlier of start + limit and the closing time; null when neither exists.</summary>
    private static DateTime? DeadlineOf(DateTime start, StudentWindow window)
    {
        var byLimit = window.Window.TimeLimitMinutes is { } minutes ? start.AddMinutes(minutes) : (DateTime?)null;
        var closes = window.Window.ClosesUtc;
        if (byLimit is null) return closes;
        if (closes is null) return byLimit;
        return byLimit < closes ? byLimit : closes;
    }

    /// <summary>Size of an attempt's draft key (AES-256 on the lab PC).</summary>
    public const int DraftKeyBytes = 32;

    /// <summary>Adds the attempt with its audit row, or finds the row of a start that won the race to the unique index.</summary>
    private async Task<Attempt> CreateAsync(long studentUserId, long assessmentId, DateTime now, DateTime? deadline)
    {
        using (var db = factory.Create())
        {
            // One transaction: the attempt and its audit row are kept together or not at all.
            using var transaction = await db.Database.BeginTransactionAsync();
            var attempt = new Attempt
            {
                AssessmentId = assessmentId, StudentUserId = studentUserId, StartedUtc = now, DeadlineUtc = deadline,
                DraftKey = System.Security.Cryptography.RandomNumberGenerator.GetBytes(DraftKeyBytes),
            };
            db.Attempts.Add(attempt);
            try
            {
                await db.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                // Lost the race to a start sent at the same moment: its row is there now (read below, after this
                // context and its rolled-back transaction are gone).
                attempt = null;
            }

            if (attempt is not null)
            {
                db.AuditEvents.Add(new AuditEvent
                {
                    OccurredUtc = now,
                    ActorUserId = studentUserId,
                    Action = StartAction,
                    TargetType = "Assessment",
                    TargetId = assessmentId.ToString(CultureInfo.InvariantCulture),
                    Outcome = AuditOutcome.Succeeded,
                    Details = string.Create(CultureInfo.InvariantCulture,
                        $"attempt {attempt.Id}, deadline {(deadline is { } d ? d.ToString("O", CultureInfo.InvariantCulture) : "none")}"),
                });
                await db.SaveChangesAsync();
                await transaction.CommitAsync();
                return attempt;
            }
        }

        using var again = factory.Create();
        return await again.Attempts.AsNoTracking().SingleAsync(a => a.AssessmentId == assessmentId && a.StudentUserId == studentUserId);
    }

    private async Task<AttemptResponse> ProjectAsync(Attempt attempt)
    {
        using var db = factory.Create();
        var assessment = await db.Assessments.AsNoTracking().SingleAsync(a => a.Id == attempt.AssessmentId);
        var rows = await db.AssessmentQuestions.AsNoTracking().Where(r => r.AssessmentId == attempt.AssessmentId).ToListAsync();
        var rowIds = rows.Select(r => r.Id).ToList();
        var tests = (await db.AssessmentTestCases.AsNoTracking().Where(t => rowIds.Contains(t.AssessmentQuestionId)).ToListAsync())
            .ToLookup(t => t.AssessmentQuestionId);
        return StudentProjection.Attempt(assessment, attempt.Id, attempt.StartedUtc, attempt.DeadlineUtc, attempt.DraftKey, rows, tests);
    }
}
