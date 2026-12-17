using AdAstra.Application.Execution;
using AdAstra.Domain;

namespace AdAstra.Application.Assessments;

/// <summary>The fields a teacher fills in for one test case (F-TCH-07, D-012). Tolerances count only for <see cref="ComparisonKind.NumericTolerance"/>.</summary>
public sealed record TestCaseInput(
    string Input,
    string ExpectedOutput,
    bool IsHidden,
    ComparisonKind Comparison,
    double AbsoluteTolerance,
    double RelativeTolerance,
    decimal Weight);

public enum TestCaseField { Input, ExpectedOutput, Comparison, Tolerance, Weight }

public sealed record TestCaseProblem(TestCaseField Field, string Message);

public enum TestCaseError
{
    /// <summary>A field is not acceptable; <see cref="TestCaseResult.Problems"/> says which.</summary>
    Invalid,

    /// <summary>No such question or test, or it is another teacher's (the answer is the same, so ids don't leak).</summary>
    NotFound,

    /// <summary>The question already holds <see cref="TestCaseRules.MaxPerQuestion"/> tests.</summary>
    TooMany,
}

public sealed record TestCaseResult(TestCaseError? Error, long? Id, IReadOnlyList<TestCaseProblem> Problems)
{
    public static TestCaseResult Ok(long id) => new(null, id, []);

    public static TestCaseResult Refused(TestCaseError error) => new(error, null, []);

    public static TestCaseResult Invalid(IReadOnlyList<TestCaseProblem> problems) => new(TestCaseError.Invalid, null, problems);

    public bool Succeeded => Error is null;
}

/// <summary>A test as the teacher's editor shows it. A reader who does not own the question is only given the visible ones.</summary>
public sealed record TestCaseView(
    long Id,
    int Position,
    string Input,
    string ExpectedOutput,
    bool IsHidden,
    ComparisonKind Comparison,
    double AbsoluteTolerance,
    double RelativeTolerance,
    decimal Weight,
    string ComparisonDescription);

/// <summary>
/// A visible test as a student may see it. There is no hidden flag: a hidden test has no shape here at all.
/// The comparison rule travels with it (kind and tolerances, s107): a lab PC runs visible tests on its own, with no
/// network (P06-15), and must judge pass / fail exactly as the host does. The rule says nothing a student cannot
/// already read in <paramref name="ComparisonDescription"/>.
/// </summary>
public sealed record StudentTestCase(
    int Position,
    string Input,
    string ExpectedOutput,
    string ComparisonDescription,
    ComparisonKind Comparison,
    double AbsoluteTolerance,
    double RelativeTolerance)
{
    /// <summary>The rule this test is judged by, the same one the host uses for it.</summary>
    public ComparisonPolicy Policy() => Comparison == ComparisonKind.NumericTolerance
        ? ComparisonPolicy.NumericTolerance(AbsoluteTolerance, RelativeTolerance)
        : new ComparisonPolicy(Comparison);
}

/// <summary>
/// What a student may be shown of a question's tests: the visible ones in full and only the NUMBER of hidden ones.
/// The one place that decides this is <see cref="TestCaseVisibility.ForStudent"/>; the preview (P05-05) and the student path (P07) use it.
/// </summary>
public sealed record StudentTestView(IReadOnlyList<StudentTestCase> Visible, int HiddenCount);

/// <summary>The limits a test case must keep (s67 decision 3).</summary>
public static class TestCaseRules
{
    public const int MaxTextLength = 100_000;
    public const int MaxPerQuestion = 200;
    public const decimal MaxWeight = 1000m;
}

/// <summary>
/// The single filter between stored tests and a student: visible tests copied field by field into a type with no hidden flag,
/// hidden tests reduced to a count. Pure, so every caller (the teacher's preview, P05-05, and the student path, P07) gets the same answer.
/// </summary>
public static class TestCaseVisibility
{
    /// <summary>A bank question's tests (the teacher's preview of a draft).</summary>
    public static StudentTestView ForStudent(IEnumerable<TestCase> tests) =>
        Filter(tests.Select(t => new Row(t.Position, t.IsHidden, t.Input, t.ExpectedOutput, t.ComparisonKind, t.AbsoluteTolerance, t.RelativeTolerance)));

    /// <summary>A published assessment's frozen tests (D-044): the same filter, so a frozen hidden test is hidden the same way.</summary>
    public static StudentTestView ForStudent(IEnumerable<AssessmentTestCase> tests) =>
        Filter(tests.Select(t => new Row(t.Position, t.IsHidden, t.Input, t.ExpectedOutput, t.ComparisonKind, t.AbsoluteTolerance, t.RelativeTolerance)));

    /// <summary>The fields both kinds of stored test share. Private: callers only ever get a <see cref="StudentTestView"/>.</summary>
    private readonly record struct Row(int Position, bool IsHidden, string Input, string ExpectedOutput, string ComparisonKind, double AbsoluteTolerance, double RelativeTolerance);

    private static StudentTestView Filter(IEnumerable<Row> tests)
    {
        var all = tests.OrderBy(t => t.Position).ToList();
        var visible = all.Where(t => !t.IsHidden)
            .Select(t => ToStudent(t, TestCaseService.PolicyOf(t.ComparisonKind, t.AbsoluteTolerance, t.RelativeTolerance)))
            .ToList();
        return new StudentTestView(visible, all.Count(t => t.IsHidden));
    }

    private static StudentTestCase ToStudent(Row t, ComparisonPolicy policy) =>
        new(t.Position, t.Input, t.ExpectedOutput, policy.Describe(), policy.Kind, policy.AbsoluteTolerance, policy.RelativeTolerance);
}
