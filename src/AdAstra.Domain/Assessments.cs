namespace AdAstra.Domain;

// P05-01: the assessment-builder tables (documentation/DATABASE.md §2.2, decisions D-012 and D-044).
// Plain classes: keys, lengths, CHECKs and delete behaviour are mapped in AdAstraDbContext. Enum-like words that
// the execution engine owns (scoring mode, comparison kind) are stored as their names in text columns, because
// Domain cannot see AdAstra.Application; the database fences them with CHECK constraints built from those enums.

public enum QuestionDifficulty
{
    Easy,
    Medium,
    Hard,
}

public enum AssessmentMode
{
    Practice,
    Assignment,
    Exam,
}

public enum AssessmentStatus
{
    Draft,
    Published,
    Closed,
}

/// <summary>When a student may see the per-test feedback of a submission (F-TCH-13).</summary>
public enum FeedbackRelease
{
    Immediately,
    AfterClose,
    Never,
}

/// <summary>A coding question in a teacher's bank (F-TCH-03, F-TCH-04). Editing it never changes a published assessment (D-044).</summary>
public sealed class Question
{
    public long Id { get; set; }
    public long OwnerUserId { get; set; }
    public required string Title { get; set; }

    /// <summary>Markdown. Rendered only after sanitising (P05-02).</summary>
    public string Statement { get; set; } = "";

    public string StarterCode { get; set; } = "";

    /// <summary>The toolchain id: "c", "cpp", "java", "python" or "csharp".</summary>
    public required string Language { get; set; }

    public QuestionDifficulty Difficulty { get; set; } = QuestionDifficulty.Medium;

    /// <summary>Comma-separated tags, kept simple for V1.</summary>
    public string Tags { get; set; } = "";

    /// <summary>Other teachers may see and clone it (F-TCH-03).</summary>
    public bool IsShared { get; set; }

    /// <summary>A <c>ScoringMode</c> name: PartialCredit or AllOrNothing (D-012).</summary>
    public string ScoringMode { get; set; } = "PartialCredit";

    /// <summary>The teacher's own solution, run against every test before the question counts as ready (F-TCH-05). Teacher-only.</summary>
    public string ReferenceSolution { get; set; } = "";

    /// <summary>True only while the reference solution passed every test at the last check.</summary>
    public bool IsReady { get; set; }

    public DateTime CreatedUtc { get; set; }
    public DateTime UpdatedUtc { get; set; }
}

/// <summary>One input/expected-output pair of a bank question. Hidden ones never reach a student (acceptance P05-21).</summary>
public sealed class TestCase
{
    public long Id { get; set; }
    public long QuestionId { get; set; }
    public int Position { get; set; }
    public string Input { get; set; } = "";
    public string ExpectedOutput { get; set; } = "";
    public bool IsHidden { get; set; }

    /// <summary>A <c>ComparisonKind</c> name (F-TCH-07).</summary>
    public string ComparisonKind { get; set; } = "IgnoreTrailingWhitespace";

    public double AbsoluteTolerance { get; set; }
    public double RelativeTolerance { get; set; }

    /// <summary>Points share of this test (D-012). Greater than zero (service rule).</summary>
    public decimal Weight { get; set; } = 1m;
}

/// <summary>An assessment a teacher builds. Draft until published (P05-04).</summary>
public sealed class Assessment
{
    public long Id { get; set; }
    public long OwnerUserId { get; set; }
    public required string Title { get; set; }
    public string Instructions { get; set; } = "";
    public AssessmentMode Mode { get; set; } = AssessmentMode.Assignment;
    public AssessmentStatus Status { get; set; } = AssessmentStatus.Draft;

    /// <summary>Most submissions per question a student may make; null = unlimited (D-044).</summary>
    public int? MaxSubmissions { get; set; }

    /// <summary>Most runs a student may make on each question; null = unlimited (F-TCH-11b, owner s81). The P07 run service enforces it.</summary>
    public int? MaxRunsPerQuestion { get; set; }

    /// <summary>Percent taken off the score for each submission after the first, never below 0 (D-044). 0 = no penalty.</summary>
    public decimal PenaltyPercent { get; set; }

    public FeedbackRelease FeedbackRelease { get; set; } = FeedbackRelease.Immediately;
    public DateTime CreatedUtc { get; set; }
    public DateTime UpdatedUtc { get; set; }
    public DateTime? PublishedUtc { get; set; }
}

/// <summary>A question inside an assessment: its place and points, and, once published, the frozen copy (D-044 point 1).</summary>
public sealed class AssessmentQuestion
{
    public long Id { get; set; }
    public long AssessmentId { get; set; }

    /// <summary>The bank question it came from. A bank question that is used here cannot be deleted.</summary>
    public long QuestionId { get; set; }

    public int Position { get; set; }
    public decimal Points { get; set; } = 1m;

    // Filled in at publish; null while the assessment is a draft (the draft reads the live question).
    public string? FrozenTitle { get; set; }
    public string? FrozenStatement { get; set; }
    public string? FrozenStarterCode { get; set; }
    public string? FrozenLanguage { get; set; }
    public string? FrozenScoringMode { get; set; }
}

/// <summary>The frozen copy of one test case, made at publish. Same fields as <see cref="TestCase"/>.</summary>
public sealed class AssessmentTestCase
{
    public long Id { get; set; }
    public long AssessmentQuestionId { get; set; }
    public int Position { get; set; }
    public string Input { get; set; } = "";
    public string ExpectedOutput { get; set; } = "";
    public bool IsHidden { get; set; }
    public string ComparisonKind { get; set; } = "IgnoreTrailingWhitespace";
    public double AbsoluteTolerance { get; set; }
    public double RelativeTolerance { get; set; }
    public decimal Weight { get; set; } = 1m;
}

/// <summary>An assessment given to a class, with its window and time limit (F-TCH-09). All three are optional.</summary>
public sealed class AssessmentSection
{
    public long AssessmentId { get; set; }
    public long SectionId { get; set; }
    public DateTime? OpensUtc { get; set; }
    public DateTime? ClosesUtc { get; set; }
    public int? TimeLimitMinutes { get; set; }
}

/// <summary>Extra time or an own window for one student (F-TCH-10).</summary>
public sealed class Accommodation
{
    public long Id { get; set; }
    public long AssessmentId { get; set; }
    public long StudentUserId { get; set; }
    public int ExtraMinutes { get; set; }
    public DateTime? OpensUtc { get; set; }
    public DateTime? ClosesUtc { get; set; }
}
