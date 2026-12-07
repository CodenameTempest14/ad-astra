using AdAstra.Application.Execution;
using AdAstra.Domain;

namespace AdAstra.Application.Assessments;

/// <summary>The fields a teacher fills in for a question (F-TCH-04). Tags are one comma-separated string, as typed.</summary>
public sealed record QuestionInput(
    string Title,
    string Statement,
    string StarterCode,
    string Language,
    QuestionDifficulty Difficulty,
    string Tags,
    bool IsShared,
    ScoringMode ScoringMode,
    string ReferenceSolution);

/// <summary>Which field a validation message belongs to, so the screen can put it beside the field.</summary>
public enum QuestionField { Title, Statement, StarterCode, Language, Tags, ReferenceSolution }

/// <summary>One validation message. <see cref="Message"/> is written for the teacher.</summary>
public sealed record QuestionProblem(QuestionField Field, string Message);

public enum QuestionError
{
    /// <summary>One or more fields are not acceptable; <see cref="QuestionResult.Problems"/> says which.</summary>
    Invalid,

    /// <summary>No such question, or it is another teacher's private one (the answer is the same, so ids don't leak).</summary>
    NotFound,

    /// <summary>An assessment uses the question, so it can't be deleted.</summary>
    InUse,
}

/// <summary>How a change ended. A refusal changes nothing and writes no audit row.</summary>
public sealed record QuestionResult(QuestionError? Error, long? Id, IReadOnlyList<QuestionProblem> Problems)
{
    public static QuestionResult Ok(long id) => new(null, id, []);

    public static QuestionResult Refused(QuestionError error) => new(error, null, []);

    public static QuestionResult Invalid(IReadOnlyList<QuestionProblem> problems) => new(QuestionError.Invalid, null, problems);

    public bool Succeeded => Error is null;
}

/// <summary>A question as the editor shows it. <see cref="ReferenceSolution"/> is empty unless the reader owns the question.</summary>
public sealed record QuestionView(
    long Id,
    long OwnerUserId,
    string OwnerName,
    bool IsMine,
    string Title,
    string Statement,
    string StarterCode,
    string Language,
    QuestionDifficulty Difficulty,
    IReadOnlyList<string> Tags,
    bool IsShared,
    ScoringMode ScoringMode,
    string ReferenceSolution,
    bool IsReady,
    int TestCount,
    DateTime CreatedUtc,
    DateTime UpdatedUtc);

/// <summary>A row of the question bank list.</summary>
public sealed record QuestionSummary(
    long Id,
    string Title,
    string Language,
    QuestionDifficulty Difficulty,
    IReadOnlyList<string> Tags,
    bool IsShared,
    bool IsMine,
    string OwnerName,
    bool IsReady,
    int TestCount,
    DateTime UpdatedUtc);

public enum QuestionScope { Mine, Shared, MineAndShared }

/// <summary>What the bank list is narrowed by. Null / empty means "no narrowing". <see cref="Shared"/> means other teachers' shared questions.</summary>
public sealed record QuestionFilter(
    QuestionScope Scope = QuestionScope.MineAndShared,
    string? Text = null,
    string? Language = null,
    QuestionDifficulty? Difficulty = null,
    string? Tag = null);

/// <summary>The limits a question must keep. The database holds the keys and word lists; these sizes are the service's (s65 decision 5).</summary>
public static class QuestionRules
{
    public const int MaxTitleLength = 200;
    public const int MaxStatementLength = 20_000;
    public const int MaxCodeLength = 50_000;
    public const int MaxTagsLength = 500;

    /// <summary>The toolchain ids, the same five the execution engine uses.</summary>
    public static readonly IReadOnlyList<string> Languages = ["c", "cpp", "java", "python", "csharp"];
}
