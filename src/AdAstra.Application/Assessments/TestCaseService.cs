using System.Globalization;
using AdAstra.Application.Accounts;
using AdAstra.Application.Data;
using AdAstra.Application.Execution;
using AdAstra.Domain;
using Microsoft.EntityFrameworkCore;

namespace AdAstra.Application.Assessments;

/// <summary>
/// F-TCH-07 / D-012 (P05-03): the test cases of a bank question. Same permissions as <see cref="QuestionService"/>:
/// writes need <see cref="Permission.ManageQuestions"/>, reads need <see cref="Permission.ViewQuestionBank"/>.
/// Rules held here:
/// <list type="bullet">
/// <item>only the question's owner adds, edits or deletes tests; a foreign or missing id answers NotFound;</item>
/// <item>hidden tests: a reader who does not own the question never gets them, and <see cref="StudentViewAsync"/> gives
/// only the visible ones plus a count (acceptance 21);</item>
/// <item>weight above zero and at most <see cref="TestCaseRules.MaxWeight"/>; tolerances finite, zero or more, and stored as 0
/// unless the rule is numeric tolerance;</item>
/// <item>any change to the tests clears the question's "ready" mark (the reference solution must be checked again);</item>
/// <item>audit rows name the question and the test's place, never its input or expected output.</item>
/// </list>
/// </summary>
public sealed class TestCaseService(IAppDbContextFactory factory, Guard guard, TimeProvider clock)
{
    // ---- reading ---------------------------------------------------------------------------------------------

    /// <summary>The tests of a question, or null when it doesn't exist or is another teacher's private one. A non-owner gets visible tests only.</summary>
    public async Task<IReadOnlyList<TestCaseView>?> ListAsync(Actor? actor, long questionId)
    {
        await guard.RequireAsync(actor, Permission.ViewQuestionBank, "ListTestCases");

        using var db = factory.Create();
        var question = await db.Questions.AsNoTracking().SingleOrDefaultAsync(q => q.Id == questionId);
        if (question is null || !CanRead(question, actor!)) return null;

        var tests = await db.TestCases.AsNoTracking().Where(t => t.QuestionId == questionId).OrderBy(t => t.Position).ToListAsync();
        var owns = question.OwnerUserId == actor!.UserId;
        return tests.Where(t => owns || !t.IsHidden).Select(ToView).ToList();
    }

    /// <summary>What a student would see of the question's tests (the teacher's preview). Null when the question can't be read.</summary>
    public async Task<StudentTestView?> StudentViewAsync(Actor? actor, long questionId)
    {
        await guard.RequireAsync(actor, Permission.ViewQuestionBank, "StudentViewTestCases");

        using var db = factory.Create();
        var question = await db.Questions.AsNoTracking().SingleOrDefaultAsync(q => q.Id == questionId);
        if (question is null || !CanRead(question, actor!)) return null;

        return TestCaseVisibility.ForStudent(await db.TestCases.AsNoTracking().Where(t => t.QuestionId == questionId).OrderBy(t => t.Position).ToListAsync());
    }

    // ---- writing ---------------------------------------------------------------------------------------------

    public async Task<TestCaseResult> AddAsync(Actor? actor, long questionId, TestCaseInput input)
    {
        await guard.RequireAsync(actor, Permission.ManageQuestions, "AddTestCase");

        using var db = factory.Create();
        var question = await db.Questions.SingleOrDefaultAsync(q => q.Id == questionId && q.OwnerUserId == actor!.UserId);
        if (question is null) return TestCaseResult.Refused(TestCaseError.NotFound);

        var problems = Validate(input);
        if (problems.Count > 0) return TestCaseResult.Invalid(problems);

        var existing = await db.TestCases.Where(t => t.QuestionId == questionId).Select(t => t.Position).ToListAsync();
        if (existing.Count >= TestCaseRules.MaxPerQuestion) return TestCaseResult.Refused(TestCaseError.TooMany);

        var test = new TestCase { QuestionId = questionId, Position = existing.Count == 0 ? 1 : existing.Max() + 1 };
        Apply(test, input);

        using var transaction = await db.Database.BeginTransactionAsync();
        db.TestCases.Add(test);
        MarkChanged(question);
        await db.SaveChangesAsync();   // the audit row needs the new id
        db.AuditEvents.Add(Audit(actor!, "TestCaseAdded", test.Id, question.Title, test.Position));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return TestCaseResult.Ok(test.Id);
    }

    public async Task<TestCaseResult> UpdateAsync(Actor? actor, long testId, TestCaseInput input)
    {
        await guard.RequireAsync(actor, Permission.ManageQuestions, "UpdateTestCase");

        using var db = factory.Create();
        var (test, question) = await FindOwnedAsync(db, actor!, testId);
        if (test is null || question is null) return TestCaseResult.Refused(TestCaseError.NotFound);

        var problems = Validate(input);
        if (problems.Count > 0) return TestCaseResult.Invalid(problems);

        Apply(test, input);
        MarkChanged(question);

        using var transaction = await db.Database.BeginTransactionAsync();
        db.AuditEvents.Add(Audit(actor!, "TestCaseUpdated", test.Id, question.Title, test.Position));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return TestCaseResult.Ok(test.Id);
    }

    public async Task<TestCaseResult> DeleteAsync(Actor? actor, long testId)
    {
        await guard.RequireAsync(actor, Permission.ManageQuestions, "DeleteTestCase");

        using var db = factory.Create();
        var (test, question) = await FindOwnedAsync(db, actor!, testId);
        if (test is null || question is null) return TestCaseResult.Refused(TestCaseError.NotFound);

        using var transaction = await db.Database.BeginTransactionAsync();
        db.TestCases.Remove(test);
        MarkChanged(question);
        db.AuditEvents.Add(Audit(actor!, "TestCaseDeleted", test.Id, question.Title, test.Position));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return TestCaseResult.Ok(testId);
    }

    // ---- rules -----------------------------------------------------------------------------------------------

    private static bool CanRead(Question q, Actor actor) => q.OwnerUserId == actor.UserId || q.IsShared;

    private static async Task<(TestCase?, Question?)> FindOwnedAsync(IAppDbContext db, Actor actor, long testId)
    {
        var test = await db.TestCases.SingleOrDefaultAsync(t => t.Id == testId);
        if (test is null) return (null, null);
        var question = await db.Questions.SingleOrDefaultAsync(q => q.Id == test.QuestionId && q.OwnerUserId == actor.UserId);
        return question is null ? (null, null) : (test, question);
    }

    /// <summary>The reference solution was checked against the old tests: any change means it must be checked again.</summary>
    private void MarkChanged(Question question)
    {
        question.IsReady = false;
        question.UpdatedUtc = clock.GetUtcNow().UtcDateTime;
    }

    private static List<TestCaseProblem> Validate(TestCaseInput input)
    {
        var problems = new List<TestCaseProblem>();
        if ((input.Input?.Length ?? 0) > TestCaseRules.MaxTextLength)
            problems.Add(new(TestCaseField.Input, $"The input can be at most {TestCaseRules.MaxTextLength.ToString("N0", CultureInfo.InvariantCulture)} characters."));
        if ((input.ExpectedOutput?.Length ?? 0) > TestCaseRules.MaxTextLength)
            problems.Add(new(TestCaseField.ExpectedOutput, $"The expected output can be at most {TestCaseRules.MaxTextLength.ToString("N0", CultureInfo.InvariantCulture)} characters."));

        if (!Enum.IsDefined(input.Comparison))
            problems.Add(new(TestCaseField.Comparison, "Choose exact, ignore trailing whitespace, or numeric tolerance."));
        else if (input.Comparison == ComparisonKind.NumericTolerance
                 && (!double.IsFinite(input.AbsoluteTolerance) || input.AbsoluteTolerance < 0 || !double.IsFinite(input.RelativeTolerance) || input.RelativeTolerance < 0))
            problems.Add(new(TestCaseField.Tolerance, "A tolerance must be a number, zero or more."));

        if (input.Weight <= 0 || input.Weight > TestCaseRules.MaxWeight)
            problems.Add(new(TestCaseField.Weight, $"The weight must be above 0 and at most {TestCaseRules.MaxWeight.ToString("N0", CultureInfo.InvariantCulture)}."));
        return problems;
    }

    private static void Apply(TestCase t, TestCaseInput input)
    {
        t.Input = input.Input ?? "";
        t.ExpectedOutput = input.ExpectedOutput ?? "";
        t.IsHidden = input.IsHidden;
        t.ComparisonKind = input.Comparison.ToString();
        var numeric = input.Comparison == ComparisonKind.NumericTolerance;
        t.AbsoluteTolerance = numeric ? input.AbsoluteTolerance : 0;
        t.RelativeTolerance = numeric ? input.RelativeTolerance : 0;
        t.Weight = input.Weight;
    }

    internal static ComparisonPolicy PolicyOf(TestCase t) => PolicyOf(t.ComparisonKind, t.AbsoluteTolerance, t.RelativeTolerance);

    internal static ComparisonPolicy PolicyOf(string comparisonKind, double absoluteTolerance, double relativeTolerance)
    {
        var kind = Enum.Parse<ComparisonKind>(comparisonKind);
        return kind == ComparisonKind.NumericTolerance ? ComparisonPolicy.NumericTolerance(absoluteTolerance, relativeTolerance) : new ComparisonPolicy(kind);
    }

    private static TestCaseView ToView(TestCase t) => new(t.Id, t.Position, t.Input, t.ExpectedOutput, t.IsHidden,
        Enum.Parse<ComparisonKind>(t.ComparisonKind), t.AbsoluteTolerance, t.RelativeTolerance, t.Weight, PolicyOf(t).Describe());

    /// <summary>Question title and the test's place only (never input or expected output).</summary>
    private AuditEvent Audit(Actor actor, string action, long testId, string questionTitle, int position) => new()
    {
        OccurredUtc = clock.GetUtcNow().UtcDateTime,
        ActorUserId = actor.UserId,
        Action = action,
        TargetType = "TestCase",
        TargetId = testId.ToString(CultureInfo.InvariantCulture),
        Outcome = AuditOutcome.Succeeded,
        Details = $"{questionTitle} (test {position})",
    };
}
