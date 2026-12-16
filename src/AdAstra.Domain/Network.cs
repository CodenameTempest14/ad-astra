namespace AdAstra.Domain;

// P6 plan step 3 (s91): the classroom-network tables (documentation/DATABASE.md §2.3, decisions D-047 and D-048).
// Minimal persistence for the host: who is connected from where, a student's attempt with its host-recorded start,
// drafts, submissions and their per-test results. P07 builds the attempt rules on top of these rows.
// Plain classes: keys, CHECKs, unique indexes and delete behaviour are mapped in AdAstraDbContext. Every time is UTC
// from the HOST's clock (TimeProvider, D-030): a lab PC's clock is never written here.

/// <summary>Where an attempt stands. The database keeps <see cref="Attempt.FinishedUtc"/> in step with it.</summary>
public enum AttemptStatus
{
    /// <summary>The student is working; drafts and submissions are accepted (subject to the P07 rules).</summary>
    InProgress,
    /// <summary>The student handed the attempt in.</summary>
    Finished,
    /// <summary>The deadline passed and the host closed the attempt (D-013: the saved code is submitted for them).</summary>
    TimedOut,
}

/// <summary>Where a submission is in the host's grading queue (P06-10).</summary>
public enum SubmissionStatus
{
    /// <summary>Received and saved; waiting for the grading worker. A row left here by a crash is graded at the next start.</summary>
    Queued,
    /// <summary>The worker is running it. Found in this state at start-up = interrupted: put back to Queued.</summary>
    Grading,
    /// <summary>Every test has a result row and <see cref="Submission.Score"/> is set.</summary>
    Graded,
}

/// <summary>A lab PC known to the host (F-ADM-15). A session is bound to one (D-047).</summary>
public sealed class LabPc
{
    public long Id { get; set; }

    /// <summary>The name the lab PC registers with (usually its Windows computer name). Unique, letter case ignored.</summary>
    public required string Name { get; set; }

    public DateTime RegisteredUtc { get; set; }

    /// <summary>The last time a request came from it. Null = never since it registered.</summary>
    public DateTime? LastSeenUtc { get; set; }

    /// <summary>An administrator refused this PC: no sign-in from it is accepted.</summary>
    public bool IsBlocked { get; set; }
}

/// <summary>
/// A signed-in student on a lab PC (D-047). The token itself is never stored: only its SHA-256, so a copy of the
/// database cannot be used to act as a student. The expiry slides forward with use.
/// </summary>
public sealed class ClientSession
{
    public long Id { get; set; }
    public long UserId { get; set; }
    public long LabPcId { get; set; }

    /// <summary>SHA-256 of the token, 64 lower-case hex characters. Unique.</summary>
    public required string TokenHash { get; set; }

    public DateTime CreatedUtc { get; set; }
    public DateTime LastUsedUtc { get; set; }
    public DateTime ExpiresUtc { get; set; }

    /// <summary>Signed out or revoked. Null = still open until <see cref="ExpiresUtc"/>.</summary>
    public DateTime? EndedUtc { get; set; }
}

/// <summary>
/// One student's attempt at one assessment: at most one per pair, so a start sent twice resumes the first.
/// <see cref="StartedUtc"/> and <see cref="DeadlineUtc"/> are recorded by the host once, at start (DATABASE.md §3.8);
/// the timer trusts them, not a countdown on the lab PC.
/// </summary>
public sealed class Attempt
{
    public long Id { get; set; }
    public long AssessmentId { get; set; }
    public long StudentUserId { get; set; }
    public DateTime StartedUtc { get; set; }

    /// <summary>From the start, the time limit, the class window and the student's accommodation. Null = no deadline.</summary>
    public DateTime? DeadlineUtc { get; set; }

    public AttemptStatus Status { get; set; } = AttemptStatus.InProgress;

    /// <summary>Set exactly when <see cref="Status"/> leaves InProgress.</summary>
    public DateTime? FinishedUtc { get; set; }

    /// <summary>
    /// 32 random bytes made by the host when the attempt starts (s103). Sent only to this attempt's student, who keeps it
    /// in memory on the lab PC to encrypt drafts there: lab Windows accounts are shared, so the lab PC has no key of its own.
    /// </summary>
    public byte[] DraftKey { get; set; } = [];
}

/// <summary>The latest autosaved code of one question in one attempt (one row, overwritten).</summary>
public sealed class Draft
{
    public long AttemptId { get; set; }
    public long AssessmentQuestionId { get; set; }
    public string Code { get; set; } = "";
    public DateTime SavedUtc { get; set; }
}

/// <summary>
/// Code handed in for one question (D-048). <see cref="IdempotencyKey"/> is chosen by the lab PC and unique inside the
/// attempt: the same key sent again (a retry after a dropped link) finds this row instead of making a second one.
/// </summary>
public sealed class Submission
{
    public long Id { get; set; }
    public long AttemptId { get; set; }
    public long AssessmentQuestionId { get; set; }

    /// <summary>1 for the first submission of this question in this attempt, then 2, 3, … (penalty and limit, D-044).</summary>
    public int Number { get; set; }

    public string Code { get; set; } = "";
    public Guid IdempotencyKey { get; set; }
    public DateTime ReceivedUtc { get; set; }
    public SubmissionStatus Status { get; set; } = SubmissionStatus.Queued;
    public DateTime? GradedUtc { get; set; }

    /// <summary>Points earned, penalty applied (D-044). Set exactly when <see cref="Status"/> is Graded.</summary>
    public decimal? Score { get; set; }
}

/// <summary>How one submission did on one FROZEN test (D-044: the copy made at publish, never the live bank test).</summary>
public sealed class SubmissionResult
{
    public long Id { get; set; }
    public long SubmissionId { get; set; }
    public long AssessmentTestCaseId { get; set; }

    /// <summary>An <c>ExecutionOutcome</c> name (Success, CompileError, …, InternalError).</summary>
    public required string Outcome { get; set; }

    /// <summary>A <c>TestVerdict</c> name: Passed, Failed or NotGraded (InternalError is not the student's fault, P03-14).</summary>
    public required string Verdict { get; set; }
}
