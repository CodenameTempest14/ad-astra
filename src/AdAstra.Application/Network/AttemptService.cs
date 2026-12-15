using System.Globalization;
using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Application.Data;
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

    /// <summary>Adds the attempt with its audit row, or finds the row of a start that won the race to the unique index.</summary>
    private async Task<Attempt> CreateAsync(long studentUserId, long assessmentId, DateTime now, DateTime? deadline)
    {
        using (var db = factory.Create())
        {
            // One transaction: the attempt and its audit row are kept together or not at all.
            using var transaction = await db.Database.BeginTransactionAsync();
            var attempt = new Attempt { AssessmentId = assessmentId, StudentUserId = studentUserId, StartedUtc = now, DeadlineUtc = deadline };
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
        return StudentProjection.Attempt(assessment, attempt.Id, attempt.StartedUtc, attempt.DeadlineUtc, rows, tests);
    }
}
