using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Application.Execution;
using AdAstra.Domain;
using AdAstra.IntegrationTests.Academic;
using Xunit;

namespace AdAstra.IntegrationTests.Assessments;

/// <summary>
/// P05-03, F-TCH-07: the test cases of a bank question, against a real SQLite file. The acceptance test is first
/// (acceptance 21): whatever a student can be shown never carries a hidden test's input or expected output.
/// The secrets below are placeholder strings, so a leak can be searched for in the serialised answer.
/// </summary>
[Trait("Category", "Integration")]
public sealed class TestCaseServiceTests : IDisposable
{
    private const string HiddenInput = "HIDDEN-INPUT-7f3a";
    private const string HiddenExpected = "HIDDEN-EXPECTED-91c2";

    private readonly AcademicTestBed _bed = new();
    private readonly QuestionService _questions;
    private readonly TestCaseService _svc;

    public TestCaseServiceTests()
    {
        var guard = new Guard(_bed.Factory, _bed.Clock);
        _questions = new QuestionService(_bed.Factory, guard, _bed.Clock);
        _svc = new TestCaseService(_bed.Factory, guard, _bed.Clock);
    }

    public void Dispose() => _bed.Dispose();

    private async Task<long> NewQuestionAsync(Actor owner, bool shared = false) =>
        (await _questions.CreateAsync(owner, new QuestionInput("Sum", "Add two numbers.", "", "python", QuestionDifficulty.Easy, "", shared, ScoringMode.PartialCredit, "print(1)"))).Id!.Value;

    private static TestCaseInput Visible(string input = "1 2", string expected = "3") =>
        new(input, expected, false, ComparisonKind.IgnoreTrailingWhitespace, 0, 0, 1m);

    private static TestCaseInput Hidden() =>
        new(HiddenInput, HiddenExpected, true, ComparisonKind.Exact, 0, 0, 2m);

    // ---- acceptance 21 ---------------------------------------------------------------------------------------

    [Fact]
    public async Task A_student_view_never_carries_the_input_or_expected_output_of_a_hidden_test()
    {
        var owner = _bed.Teacher();
        var id = await NewQuestionAsync(owner);
        Assert.True((await _svc.AddAsync(owner, id, Visible())).Succeeded);
        Assert.True((await _svc.AddAsync(owner, id, Hidden())).Succeeded);

        var view = await _svc.StudentViewAsync(owner, id);

        Assert.NotNull(view);
        Assert.Single(view.Visible);
        Assert.Equal("1 2", view.Visible[0].Input);
        Assert.Equal("3", view.Visible[0].ExpectedOutput);
        Assert.Equal(1, view.HiddenCount);

        // Nothing about the hidden test, in any field, however the answer is read.
        var everything = System.Text.Json.JsonSerializer.Serialize(view);
        Assert.DoesNotContain(HiddenInput, everything);
        Assert.DoesNotContain(HiddenExpected, everything);
    }

    // ---- the teacher's own list -----------------------------------------------------------------------------

    [Fact]
    public async Task Tests_are_saved_in_order_and_reopened_intact_by_a_fresh_service()
    {
        var owner = _bed.Teacher();
        var id = await NewQuestionAsync(owner);
        await _svc.AddAsync(owner, id, Visible());
        await _svc.AddAsync(owner, id, new("0.1 0.2", "0.3", false, ComparisonKind.NumericTolerance, 0.001, 0.01, 2.5m));
        await _svc.AddAsync(owner, id, Hidden());

        var fresh = new TestCaseService(_bed.Factory, new Guard(_bed.Factory, _bed.Clock), _bed.Clock);
        var list = await fresh.ListAsync(owner, id);

        Assert.NotNull(list);
        Assert.Equal([1, 2, 3], list.Select(t => t.Position));
        Assert.Equal(ComparisonKind.NumericTolerance, list[1].Comparison);
        Assert.Equal(0.001, list[1].AbsoluteTolerance);
        Assert.Equal(0.01, list[1].RelativeTolerance);
        Assert.Equal(2.5m, list[1].Weight);
        Assert.Contains("Numeric tolerance", list[1].ComparisonDescription);   // the rule is shown, never silent
        Assert.True(list[2].IsHidden);
        Assert.Equal(HiddenInput, list[2].Input);
        Assert.Equal(3, (await _questions.GetAsync(owner, id))!.TestCount);
    }

    [Fact]
    public async Task Another_teacher_sees_only_the_visible_tests_of_a_shared_question_and_nothing_of_a_private_one()
    {
        var alice = _bed.Teacher();
        var bob = _bed.Teacher();
        var id = await NewQuestionAsync(alice);
        await _svc.AddAsync(alice, id, Visible());
        await _svc.AddAsync(alice, id, Hidden());

        Assert.Null(await _svc.ListAsync(bob, id));          // private: same answer as "not there"
        Assert.Null(await _svc.StudentViewAsync(bob, id));
        await _questions.UpdateAsync(alice, id, new QuestionInput("Sum", "Add two numbers.", "", "python", QuestionDifficulty.Easy, "", true, ScoringMode.PartialCredit, "print(1)"));

        var seen = await _svc.ListAsync(bob, id);
        Assert.NotNull(seen);
        Assert.Single(seen);
        Assert.False(seen[0].IsHidden);
        Assert.DoesNotContain(HiddenInput, System.Text.Json.JsonSerializer.Serialize(seen));
    }

    // ---- writing ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task Only_the_owner_adds_edits_or_deletes_and_a_foreign_or_missing_id_answers_not_found()
    {
        var alice = _bed.Teacher();
        var bob = _bed.Teacher();
        var id = await NewQuestionAsync(alice, shared: true);
        var testId = (await _svc.AddAsync(alice, id, Visible())).Id!.Value;

        Assert.Equal(TestCaseError.NotFound, (await _svc.AddAsync(bob, id, Visible())).Error);
        Assert.Equal(TestCaseError.NotFound, (await _svc.UpdateAsync(bob, testId, Visible("9", "9"))).Error);
        Assert.Equal(TestCaseError.NotFound, (await _svc.DeleteAsync(bob, testId)).Error);
        Assert.Equal(TestCaseError.NotFound, (await _svc.AddAsync(alice, 9999, Visible())).Error);
        Assert.Equal(TestCaseError.NotFound, (await _svc.DeleteAsync(alice, 9999)).Error);
        Assert.Equal(1, _bed.Count(db => db.TestCases));
        Assert.Equal("1 2", (await _svc.ListAsync(alice, id))![0].Input);
    }

    [Fact]
    public async Task A_student_or_nobody_is_refused_every_method_and_the_refusal_is_audited()
    {
        var teacher = _bed.Teacher();
        var id = await NewQuestionAsync(teacher);
        var testId = (await _svc.AddAsync(teacher, id, Visible())).Id!.Value;
        var student = _bed.Student();

        foreach (var actor in new Actor?[] { student, null })
        {
            await Assert.ThrowsAsync<NotAuthorizedException>(() => _svc.AddAsync(actor, id, Visible()));
            await Assert.ThrowsAsync<NotAuthorizedException>(() => _svc.UpdateAsync(actor, testId, Visible()));
            await Assert.ThrowsAsync<NotAuthorizedException>(() => _svc.DeleteAsync(actor, testId));
            await Assert.ThrowsAsync<NotAuthorizedException>(() => _svc.ListAsync(actor, id));
            await Assert.ThrowsAsync<NotAuthorizedException>(() => _svc.StudentViewAsync(actor, id));
        }
        Assert.Equal(1, _bed.Count(db => db.TestCases));
        Assert.True(_bed.Audits("AddTestCase").Count(a => a.Outcome == AuditOutcome.Refused) >= 1);
    }

    [Fact]
    public async Task Bad_values_are_refused_with_a_message_per_field_and_nothing_is_saved()
    {
        var owner = _bed.Teacher();
        var id = await NewQuestionAsync(owner);

        var bad = new TestCaseInput(new string('x', TestCaseRules.MaxTextLength + 1), new string('y', TestCaseRules.MaxTextLength + 1),
            false, ComparisonKind.NumericTolerance, -1, double.NaN, 0m);
        var result = await _svc.AddAsync(owner, id, bad);

        Assert.Equal(TestCaseError.Invalid, result.Error);
        var fields = result.Problems.Select(p => p.Field).ToHashSet();
        Assert.Contains(TestCaseField.Input, fields);
        Assert.Contains(TestCaseField.ExpectedOutput, fields);
        Assert.Contains(TestCaseField.Tolerance, fields);
        Assert.Contains(TestCaseField.Weight, fields);
        Assert.Equal(0, _bed.Count(db => db.TestCases));

        foreach (var weight in new[] { 0m, -1m, TestCaseRules.MaxWeight + 1 })
            Assert.Equal(TestCaseError.Invalid, (await _svc.AddAsync(owner, id, Visible() with { Weight = weight })).Error);
        Assert.Equal(TestCaseError.Invalid, (await _svc.AddAsync(owner, id, Visible() with { Comparison = (ComparisonKind)99 })).Error);
        Assert.Equal(0, _bed.Count(db => db.TestCases));
    }

    [Fact]
    public async Task A_tolerance_on_a_rule_that_does_not_use_one_is_stored_as_zero()
    {
        var owner = _bed.Teacher();
        var id = await NewQuestionAsync(owner);
        await _svc.AddAsync(owner, id, Visible() with { Comparison = ComparisonKind.Exact, AbsoluteTolerance = 5, RelativeTolerance = 0.5 });

        var test = (await _svc.ListAsync(owner, id))![0];
        Assert.Equal(0, test.AbsoluteTolerance);
        Assert.Equal(0, test.RelativeTolerance);
    }

    [Fact]
    public async Task A_question_holds_at_most_the_allowed_number_of_tests()
    {
        var owner = _bed.Teacher();
        var id = await NewQuestionAsync(owner);
        using (var db = _bed.Factory.Create())
        {
            for (var i = 1; i <= TestCaseRules.MaxPerQuestion; i++)
                db.TestCases.Add(new TestCase { QuestionId = id, Position = i, Input = "", ExpectedOutput = "" });
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        Assert.Equal(TestCaseError.TooMany, (await _svc.AddAsync(owner, id, Visible())).Error);
        Assert.Equal(TestCaseRules.MaxPerQuestion, _bed.Count(db => db.TestCases));
    }

    [Fact]
    public async Task Editing_changes_the_test_and_any_change_to_the_tests_clears_ready()
    {
        var owner = _bed.Teacher();
        var id = await NewQuestionAsync(owner);
        var testId = (await _svc.AddAsync(owner, id, Visible())).Id!.Value;

        async Task MarkReady()
        {
            using var db = _bed.Factory.Create();
            db.Questions.Single(q => q.Id == id).IsReady = true;
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await MarkReady();
        await _svc.UpdateAsync(owner, testId, Visible("5 5", "10") with { IsHidden = true, Weight = 3m });
        Assert.False((await _questions.GetAsync(owner, id))!.IsReady);
        var edited = (await _svc.ListAsync(owner, id))![0];
        Assert.Equal(("5 5", "10", true, 3m), (edited.Input, edited.ExpectedOutput, edited.IsHidden, edited.Weight));
        Assert.Equal(1, edited.Position);   // an edit keeps the place

        await MarkReady();
        await _svc.AddAsync(owner, id, Visible());
        Assert.False((await _questions.GetAsync(owner, id))!.IsReady);

        await MarkReady();
        await _svc.DeleteAsync(owner, testId);
        Assert.False((await _questions.GetAsync(owner, id))!.IsReady);
    }

    [Fact]
    public async Task Deleting_a_test_removes_only_that_one_and_a_new_test_goes_to_the_end()
    {
        var owner = _bed.Teacher();
        var id = await NewQuestionAsync(owner);
        var first = (await _svc.AddAsync(owner, id, Visible("a", "a"))).Id!.Value;
        await _svc.AddAsync(owner, id, Visible("b", "b"));

        Assert.True((await _svc.DeleteAsync(owner, first)).Succeeded);
        await _svc.AddAsync(owner, id, Visible("c", "c"));

        var list = (await _svc.ListAsync(owner, id))!;
        Assert.Equal(["b", "c"], list.Select(t => t.Input));
        Assert.True(list[0].Position < list[1].Position);
    }

    [Fact]
    public async Task Audit_rows_name_the_question_and_place_but_never_the_test_content()
    {
        var owner = _bed.Teacher();
        var id = await NewQuestionAsync(owner);
        var testId = (await _svc.AddAsync(owner, id, Hidden())).Id!.Value;
        await _svc.UpdateAsync(owner, testId, Hidden());
        await _svc.DeleteAsync(owner, testId);

        var rows = _bed.Audits("TestCaseAdded").Concat(_bed.Audits("TestCaseUpdated")).Concat(_bed.Audits("TestCaseDeleted")).ToList();
        Assert.Equal(3, rows.Count);
        Assert.All(rows, r =>
        {
            Assert.DoesNotContain(HiddenInput, r.Details ?? "");
            Assert.DoesNotContain(HiddenExpected, r.Details ?? "");
            Assert.Contains("Sum", r.Details ?? "");
        });
    }

    [Fact]
    public async Task A_clone_keeps_the_hidden_flag_and_the_student_view_of_the_copy_still_hides_them()
    {
        var owner = _bed.Teacher();
        var id = await NewQuestionAsync(owner);
        await _svc.AddAsync(owner, id, Hidden());
        var copy = (await _questions.CloneAsync(owner, id)).Id!.Value;

        var view = await _svc.StudentViewAsync(owner, copy);
        Assert.Empty(view!.Visible);
        Assert.Equal(1, view.HiddenCount);
    }
}
