using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Application.Execution;
using AdAstra.Domain;
using AdAstra.IntegrationTests.Academic;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AdAstra.IntegrationTests.Assessments;

/// <summary>P05-UI-05: the question editor's state against the REAL services (questions, tests, reference-solution check on a
/// scripted engine) and a real SQLite file, without a browser. The services decide what is valid and allowed; these tests show the
/// screen puts each answer in the right place, keeps what the teacher typed, and never offers or shows more than the services allow
/// (a shared question of another teacher: no reference solution, no hidden tests, nothing to change). Placeholder strings only.</summary>
[Trait("Category", "Integration")]
public sealed class QuestionEditorViewModelTests : IDisposable
{
    private readonly AcademicTestBed _bed = new();
    private readonly CurrentSession _session = new();
    private readonly ScriptedExecutor _engine = new();
    private readonly QuestionService _questions;
    private readonly TestCaseService _tests;
    private readonly ReferenceSolutionService _reference;

    public QuestionEditorViewModelTests()
    {
        var guard = new Guard(_bed.Factory, _bed.Clock);
        _questions = new QuestionService(_bed.Factory, guard, _bed.Clock);
        _tests = new TestCaseService(_bed.Factory, guard, _bed.Clock);
        _reference = new ReferenceSolutionService(_bed.Factory, guard, _engine, _bed.Clock, NullLogger<ReferenceSolutionService>.Instance);
    }

    public void Dispose() => _bed.Dispose();

    private QuestionEditorViewModel NewViewModel() => new(_questions, _tests, _reference, _session);

    private void SignIn(Actor actor) =>
        _session.SignIn(new SignedInUser(actor.UserId, "someone", "Sample Teacher", actor.Roles, false));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<long> QuestionAsync(Actor owner, string title = "Sum", string solution = ScriptedExecutor.Sum, bool shared = false)
    {
        var result = await _questions.CreateAsync(owner, new QuestionInput(title, "Add two numbers.", "# start", "python", QuestionDifficulty.Medium,
            "loops, input", shared, ScoringMode.AllOrNothing, solution));
        Assert.True(result.Succeeded);
        return result.Id!.Value;
    }

    private async Task<long> AddTestAsync(Actor owner, long questionId, string input, string expected, bool hidden = false)
    {
        var result = await _tests.AddAsync(owner, questionId, new(input, expected, hidden, ComparisonKind.IgnoreTrailingWhitespace, 0, 0, 1m));
        Assert.True(result.Succeeded);
        return result.Id!.Value;
    }

    private string StoredTitle(long id)
    {
        using var db = _bed.Factory.Create();
        return db.Questions.Single(q => q.Id == id).Title;
    }

    // ---- create, reopen, edit --------------------------------------------------------------------------------

    [Fact]
    public async Task A_new_question_starts_empty_refuses_a_missing_title_beside_its_field_then_saves()
    {
        var teacher = _bed.Teacher();
        SignIn(teacher);
        var vm = NewViewModel();

        await vm.LoadAsync(null);

        Assert.True(vm.Loaded);
        Assert.True(vm.IsNew);
        Assert.False(vm.IsReadOnly);
        Assert.Equal("", vm.Title);
        Assert.Equal("python", vm.Language);
        Assert.Equal(QuestionDifficulty.Easy, vm.Difficulty);
        Assert.Equal(ScoringMode.PartialCredit, vm.ScoringMode);
        Assert.False(vm.IsShared);
        Assert.False(vm.CanEditTests);

        vm.Title = "  ";
        Assert.False(await vm.SaveAsync());
        Assert.Equal("Give the question a title.", vm.Error(QuestionField.Title));
        Assert.Equal(QuestionEditorText.FixErrors, vm.Message);
        Assert.True(vm.MessageIsError);
        Assert.Equal(QuestionEditorViewModel.DetailsTab, vm.Tab);
        Assert.True(vm.IsNew);
        Assert.Empty(await _questions.ListAsync(teacher, new QuestionFilter(QuestionScope.Mine)));

        vm.Title = "Sum of two numbers";
        vm.Statement = "Read **a** and **b**.";
        vm.StarterCode = "import sys";
        vm.ReferenceSolution = "print(3)";
        vm.Language = "cpp";
        Assert.True(await vm.SaveAsync());

        Assert.False(vm.IsNew);
        Assert.NotNull(vm.Id);
        Assert.Equal(QuestionEditorText.Created, vm.Message);
        Assert.False(vm.MessageIsError);
        Assert.False(vm.HasErrors);
        Assert.False(vm.IsChanged);
        Assert.True(vm.CanEditTests);
        var stored = await _questions.GetAsync(teacher, vm.Id!.Value);
        Assert.Equal("Sum of two numbers", stored!.Title);
        Assert.Equal("import sys", stored.StarterCode);
        Assert.Equal("print(3)", stored.ReferenceSolution);
        Assert.Equal("cpp", stored.Language);
    }

    [Fact]
    public async Task A_refused_field_opens_the_tab_it_is_on()
    {
        SignIn(_bed.Teacher());
        var vm = NewViewModel();
        await vm.LoadAsync(null);
        vm.Title = "Sum";

        vm.Statement = new string('x', QuestionRules.MaxStatementLength + 1);
        Assert.False(await vm.SaveAsync());
        Assert.Equal(QuestionEditorViewModel.StatementTab, vm.Tab);
        Assert.Equal(QuestionEditorViewModel.WriteView, vm.StatementView);
        Assert.NotNull(vm.Error(QuestionField.Statement));
        Assert.True(vm.TabHasErrors(QuestionEditorViewModel.StatementTab));
        Assert.False(vm.TabHasErrors(QuestionEditorViewModel.DetailsTab));

        vm.Statement = "";
        vm.Tab = QuestionEditorViewModel.DetailsTab;
        vm.CodeView = QuestionEditorViewModel.StarterView;
        vm.ReferenceSolution = new string('x', QuestionRules.MaxCodeLength + 1);
        Assert.False(await vm.SaveAsync());
        Assert.Equal(QuestionEditorViewModel.CodeTab, vm.Tab);
        Assert.Equal(QuestionEditorViewModel.SolutionView, vm.CodeView);
        Assert.Null(vm.Error(QuestionField.Statement));
        Assert.True(vm.TabHasErrors(QuestionEditorViewModel.CodeTab));
    }

    [Fact]
    public async Task Reopening_shows_every_stored_field_and_its_tests_and_Discard_puts_them_back()
    {
        var teacher = _bed.Teacher();
        SignIn(teacher);
        var id = await QuestionAsync(teacher, "Sum");
        await AddTestAsync(teacher, id, "1 2", "3");
        await AddTestAsync(teacher, id, "40 2", "42", hidden: true);
        var vm = NewViewModel();

        await vm.LoadAsync(id);

        Assert.False(vm.IsNew);
        Assert.False(vm.IsReadOnly);
        Assert.Equal("Sum", vm.Title);
        Assert.Equal("Add two numbers.", vm.Statement);
        Assert.Equal("# start", vm.StarterCode);
        Assert.Equal(ScriptedExecutor.Sum, vm.ReferenceSolution);
        Assert.Equal(QuestionDifficulty.Medium, vm.Difficulty);
        Assert.Equal("loops, input", vm.Tags);
        Assert.Equal(ScoringMode.AllOrNothing, vm.ScoringMode);
        Assert.Equal(2, vm.Tests.Count);
        Assert.True(vm.Tests[1].IsHidden);
        Assert.False(vm.IsReady);
        Assert.False(vm.IsChanged);

        vm.Title = "Sum (edited)";
        vm.StarterCode = "# changed";
        Assert.True(vm.IsChanged);
        vm.Discard();
        Assert.Equal("Sum", vm.Title);
        Assert.Equal("# start", vm.StarterCode);
        Assert.False(vm.IsChanged);

        vm.Title = "Sum (edited)";
        Assert.True(await vm.SaveAsync());
        Assert.Equal(QuestionEditorText.Saved, vm.Message);
        Assert.Equal("Sum (edited)", StoredTitle(id));
    }

    [Fact]
    public async Task The_statement_preview_is_the_services_safe_html()
    {
        SignIn(_bed.Teacher());
        var vm = NewViewModel();
        await vm.LoadAsync(null);

        vm.Statement = "Read **a**.<script>alert(1)</script>";

        Assert.Equal(StatementRenderer.ToHtml(vm.Statement), vm.StatementHtml);
        Assert.DoesNotContain("<script>", vm.StatementHtml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Another_teachers_private_question_is_not_found_and_a_student_is_refused()
    {
        var owner = _bed.Teacher();
        var id = await QuestionAsync(owner);
        SignIn(_bed.Teacher());
        var vm = NewViewModel();

        await vm.LoadAsync(id);
        Assert.True(vm.NotFound);
        Assert.False(await vm.SaveAsync());

        SignIn(_bed.Student());
        var student = NewViewModel();
        await student.LoadAsync(null);
        Assert.True(student.AccessDenied);
        Assert.Equal(QuestionEditorViewModel.NotAllowedMessage, student.Message);
    }

    [Fact]
    public async Task A_shared_question_of_another_teacher_opens_read_only_without_its_solution_or_hidden_tests()
    {
        var owner = _bed.Teacher();
        var id = await QuestionAsync(owner, "Shared sum", shared: true);
        await AddTestAsync(owner, id, "1 2", "3");
        await AddTestAsync(owner, id, "40 2", "42", hidden: true);
        SignIn(_bed.Teacher());
        var vm = NewViewModel();

        await vm.LoadAsync(id);

        Assert.True(vm.IsReadOnly);
        Assert.False(vm.NotFound);
        Assert.Equal("", vm.ReferenceSolution);
        Assert.Single(vm.Tests);
        Assert.DoesNotContain(vm.Tests, t => t.IsHidden || t.Input == "40 2");
        Assert.False(vm.CanEditTests);
        Assert.False(vm.CanCheck);

        vm.Title = "Mine now";
        Assert.False(await vm.SaveAsync());
        vm.OpenNewTest();
        Assert.False(vm.TestOpen);
        Assert.Equal("Shared sum", StoredTitle(id));
    }

    // ---- test cases ------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_test_is_added_in_the_dialog_a_refusal_stays_beside_its_field_and_typed_question_fields_are_kept()
    {
        var teacher = _bed.Teacher();
        SignIn(teacher);
        var id = await QuestionAsync(teacher);
        var vm = NewViewModel();
        await vm.LoadAsync(id);
        vm.Title = "Typed but not saved";

        vm.OpenNewTest();
        Assert.True(vm.TestOpen);
        Assert.Null(vm.TestPosition);
        Assert.Equal(ComparisonKind.IgnoreTrailingWhitespace, vm.TestComparison);
        Assert.Equal(1m, vm.TestWeight);

        vm.TestInput = "3 4";
        vm.TestExpected = "7";
        vm.TestWeight = 0m;
        Assert.False(await vm.SaveTestAsync());
        Assert.True(vm.TestOpen);
        Assert.NotNull(vm.TestError(TestCaseField.Weight));
        Assert.Empty((await _tests.ListAsync(teacher, id))!);

        vm.TestWeight = 2m;
        vm.TestHidden = true;
        Assert.True(await vm.SaveTestAsync());
        Assert.False(vm.TestOpen);
        var test = Assert.Single(vm.Tests);
        Assert.Equal("3 4", test.Input);
        Assert.True(test.IsHidden);
        Assert.Equal(2m, test.Weight);
        Assert.Equal(QuestionEditorText.TestAdded(1), vm.Message);
        Assert.Equal("Typed but not saved", vm.Title);
        Assert.True(vm.IsChanged);
    }

    [Fact]
    public async Task A_test_is_edited_and_deleted_from_its_dialog()
    {
        var teacher = _bed.Teacher();
        SignIn(teacher);
        var id = await QuestionAsync(teacher);
        var testId = await AddTestAsync(teacher, id, "1 2", "3");
        var vm = NewViewModel();
        await vm.LoadAsync(id);

        vm.OpenEditTest(testId);
        Assert.True(vm.TestOpen);
        Assert.Equal(1, vm.TestPosition);
        Assert.Equal("1 2", vm.TestInput);
        Assert.Equal("3", vm.TestExpected);

        vm.TestComparison = ComparisonKind.NumericTolerance;
        vm.AbsoluteTolerance = 0.001m;
        Assert.True(await vm.SaveTestAsync());
        Assert.Equal(QuestionEditorText.TestSaved(1), vm.Message);
        Assert.Equal(ComparisonKind.NumericTolerance, vm.Tests[0].Comparison);
        Assert.Equal(0.001, vm.Tests[0].AbsoluteTolerance, 9);

        vm.OpenEditTest(testId);
        Assert.True(await vm.DeleteTestAsync());
        Assert.False(vm.TestOpen);
        Assert.Empty(vm.Tests);
        Assert.Equal(QuestionEditorText.TestDeleted(1), vm.Message);
        Assert.Empty((await _tests.ListAsync(teacher, id))!);
    }

    [Fact]
    public async Task A_new_question_offers_no_tests_until_it_is_saved()
    {
        SignIn(_bed.Teacher());
        var vm = NewViewModel();
        await vm.LoadAsync(null);

        vm.OpenNewTest();

        Assert.False(vm.TestOpen);
        Assert.False(await vm.SaveTestAsync());
    }

    // ---- the reference-solution check -------------------------------------------------------------------------

    [Fact]
    public async Task The_check_says_why_it_cannot_run_and_runs_what_is_saved()
    {
        var teacher = _bed.Teacher();
        SignIn(teacher);
        var id = await QuestionAsync(teacher, solution: "");
        var vm = NewViewModel();
        await vm.LoadAsync(id);

        Assert.Equal(QuestionEditorText.NeedSolution, vm.CheckBlockedReason);
        vm.ReferenceSolution = ScriptedExecutor.Sum;
        Assert.Equal(QuestionEditorText.SaveBeforeCheck, vm.CheckBlockedReason);
        Assert.True(await vm.SaveAsync());
        Assert.Equal(QuestionEditorText.NeedTests, vm.CheckBlockedReason);
        await AddTestAsync(teacher, id, "1 2", "3");
        await vm.LoadAsync(id);
        Assert.Null(vm.CheckBlockedReason);
        Assert.True(vm.CanCheck);

        vm.Title = "Unsaved";
        Assert.False(await vm.CheckAsync(Ct));
        Assert.Null(vm.CheckResult);
        vm.Discard();

        Assert.True(await vm.CheckAsync(Ct));
        Assert.True(vm.IsReady);
        Assert.NotNull(vm.CheckResult);
        Assert.True(vm.CheckResult!.IsReady);
        Assert.Single(_engine.Requests);
    }

    [Fact]
    public async Task A_failing_check_names_the_test_and_leaves_the_question_not_ready()
    {
        var teacher = _bed.Teacher();
        SignIn(teacher);
        var id = await QuestionAsync(teacher);
        await AddTestAsync(teacher, id, "1 2", "3");
        await AddTestAsync(teacher, id, "40 2", "41", hidden: true);
        var vm = NewViewModel();
        await vm.LoadAsync(id);

        Assert.True(await vm.CheckAsync(Ct));

        Assert.False(vm.IsReady);
        Assert.Equal("The reference solution failed test 2. The question is not ready.", vm.CheckResult!.Summary);

        vm.OpenEditTest(vm.Tests[1].Id);
        vm.TestExpected = "42";
        Assert.True(await vm.SaveTestAsync());
        Assert.Null(vm.CheckResult);   // a stale result is not left on screen
        Assert.True(await vm.CheckAsync(Ct));
        Assert.True(vm.IsReady);
    }

    [Fact]
    public async Task Fill_expected_outputs_writes_them_in_and_reloads_the_table()
    {
        var teacher = _bed.Teacher();
        SignIn(teacher);
        var id = await QuestionAsync(teacher);
        await AddTestAsync(teacher, id, "3 4", "");
        var vm = NewViewModel();
        await vm.LoadAsync(id);

        Assert.True(await vm.GenerateAsync(Ct));

        Assert.Equal("7\n", vm.Tests[0].ExpectedOutput);
        Assert.Equal("Filled in 1 expected output from the reference solution. Run the check to mark the question ready.", vm.Message);
        Assert.False(vm.MessageIsError);

        Assert.False(await vm.GenerateAsync(Ct));
        Assert.Equal("Every test already has an expected output, so nothing was filled in.", vm.Message);
        Assert.True(vm.MessageIsError);
    }

    [Fact]
    public async Task Saving_a_changed_reference_solution_takes_ready_away_on_screen()
    {
        var teacher = _bed.Teacher();
        SignIn(teacher);
        var id = await QuestionAsync(teacher);
        await AddTestAsync(teacher, id, "1 2", "3");
        var vm = NewViewModel();
        await vm.LoadAsync(id);
        Assert.True(await vm.CheckAsync(Ct));
        Assert.True(vm.IsReady);

        vm.ReferenceSolution = ScriptedExecutor.Echo;
        Assert.True(await vm.SaveAsync());

        Assert.False(vm.IsReady);
        Assert.Null(vm.CheckResult);
    }
}
