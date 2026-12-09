using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Application.Execution;
using AdAstra.Domain;
using AdAstra.IntegrationTests.Academic;
using Xunit;

namespace AdAstra.IntegrationTests.Acceptance;

/// <summary>
/// P05-F02 (F-TCH-03 question bank) and P05-F03 (F-TCH-04 coding questions), one story each, through the real services
/// and a real SQLite file. These sit above the service tests (<c>QuestionServiceTests</c>, <c>TestCaseServiceTests</c>):
/// they say what the owner approved in FEATURES.md, in a teacher's words. Written in s84 to settle that the s67 service
/// tests passed on their first run; proven able to fail by mutation (s84 Close Report). Placeholder text only.
/// </summary>
[Trait("Category", "Integration")]
public sealed class QuestionBankAcceptanceTests : IDisposable
{
    private const string HiddenInput = "HIDDEN-INPUT-5b21";
    private const string HiddenExpected = "HIDDEN-EXPECTED-c0d4";

    private readonly AcademicTestBed _bed = new();
    private readonly QuestionService _questions;
    private readonly TestCaseService _tests;

    public QuestionBankAcceptanceTests()
    {
        var guard = new Guard(_bed.Factory, _bed.Clock);
        _questions = new QuestionService(_bed.Factory, guard, _bed.Clock);
        _tests = new TestCaseService(_bed.Factory, guard, _bed.Clock);
    }

    public void Dispose() => _bed.Dispose();

    private static QuestionInput Question(string title, string language, QuestionDifficulty difficulty, string tags, bool shared) =>
        new(title, "Read **two** integers and print their sum.", "# starter", language, difficulty, tags, shared,
            ScoringMode.PartialCredit, "print(3)");

    // F-TCH-03: personal and shared; tags, difficulty, language; clone.
    [Fact]
    public async Task F_TCH_03_A_teacher_keeps_a_personal_bank_shares_a_question_finds_it_by_tag_and_clones_it()
    {
        var alice = _bed.Teacher();
        var bob = _bed.Teacher();
        var mine = (await _questions.CreateAsync(alice, Question("Sum", "python", QuestionDifficulty.Easy, "loops, input", shared: false))).Id!.Value;
        var shared = (await _questions.CreateAsync(alice, Question("Sorting", "java", QuestionDifficulty.Hard, "arrays", shared: true))).Id!.Value;

        // Personal: Bob does not see Alice's private question, only her shared one.
        Assert.Equal(["Sorting"], (await _questions.ListAsync(bob, new QuestionFilter())).Select(q => q.Title));
        Assert.Equal(["Sorting", "Sum"], (await _questions.ListAsync(alice, new QuestionFilter())).Select(q => q.Title).Order());

        Assert.Null(await _questions.GetAsync(bob, mine));   // nor can he open it by its id

        // Tags, difficulty and language narrow the list.
        Assert.Equal(["Sorting"], (await _questions.ListAsync(bob, new QuestionFilter(Tag: "arrays"))).Select(q => q.Title));
        Assert.Equal(["Sorting"], (await _questions.ListAsync(bob, new QuestionFilter(Language: "java", Difficulty: QuestionDifficulty.Hard))).Select(q => q.Title));
        Assert.Empty(await _questions.ListAsync(bob, new QuestionFilter(Language: "python")));

        // Clone: Bob gets his own private copy; Alice's original is untouched; Bob may now edit his copy.
        var clone = await _questions.CloneAsync(bob, shared);
        Assert.True(clone.Succeeded);
        var copy = (await _questions.GetAsync(bob, clone.Id!.Value))!;
        Assert.True(copy.IsMine);
        Assert.False(copy.IsShared);
        Assert.Equal("Sorting (copy)", copy.Title);
        Assert.True((await _questions.UpdateAsync(bob, clone.Id.Value, Question("Sorting v2", "java", QuestionDifficulty.Hard, "arrays", shared: false))).Succeeded);
        Assert.Equal("Sorting", (await _questions.GetAsync(alice, shared))!.Title);

        // A student has no bank at all.
        await Assert.ThrowsAsync<NotAuthorizedException>(() => _questions.ListAsync(_bed.Student(), new QuestionFilter()));
        Assert.NotEqual(mine, shared);
    }

    // F-TCH-04: a coding question with a Markdown statement, starter code, visible and hidden tests, points weights.
    [Fact]
    public async Task F_TCH_04_A_coding_question_carries_statement_starter_code_and_visible_and_hidden_tests_and_a_student_never_gets_the_hidden_ones()
    {
        var owner = _bed.Teacher();
        var id = (await _questions.CreateAsync(owner, Question("Sum", "python", QuestionDifficulty.Easy, "", shared: true))).Id!.Value;
        Assert.True((await _tests.AddAsync(owner, id, new("1 2", "3", false, ComparisonKind.IgnoreTrailingWhitespace, 0, 0, 1m))).Succeeded);
        Assert.True((await _tests.AddAsync(owner, id, new(HiddenInput, HiddenExpected, true, ComparisonKind.Exact, 0, 0, 3m))).Succeeded);

        // The owner reopens the whole question: statement, starter code, reference solution, both tests with their weights.
        var reopened = (await _questions.GetAsync(owner, id))!;
        Assert.Equal("# starter", reopened.StarterCode);
        Assert.Equal("print(3)", reopened.ReferenceSolution);
        var own = await _tests.ListAsync(owner, id);
        Assert.Equal([1m, 3m], own!.Select(t => t.Weight));
        Assert.Equal([false, true], own!.Select(t => t.IsHidden));

        // The statement is rendered as safe Markdown.
        Assert.Contains("<strong>two</strong>", StatementRenderer.ToHtml(reopened.Statement));

        // What a student may be shown: the visible test in full, the hidden one as a count, nothing of it anywhere.
        var student = await _tests.StudentViewAsync(owner, id);
        Assert.Equal(("1 2", "3"), (student!.Visible.Single().Input, student.Visible.Single().ExpectedOutput));
        Assert.Equal(1, student.HiddenCount);
        var everything = System.Text.Json.JsonSerializer.Serialize(student);
        Assert.DoesNotContain(HiddenInput, everything);
        Assert.DoesNotContain(HiddenExpected, everything);

        // Another teacher reading the shared question gets the same: visible tests only.
        var other = await _tests.ListAsync(_bed.Teacher(), id);
        Assert.Single(other!);
        Assert.DoesNotContain(HiddenInput, System.Text.Json.JsonSerializer.Serialize(other));
    }
}
