using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Application.Execution;
using AdAstra.Domain;
using AdAstra.IntegrationTests.Academic;
using Xunit;

namespace AdAstra.IntegrationTests.Assessments;

/// <summary>P05-UI-06: the preview screen's state against the REAL AssessmentService and a real SQLite file, without a browser.
/// The service decides what a student may see (AssessmentPreviewTests prove the filter); these tests show the screen walks the
/// questions it was given, says "not found" and "not allowed" like the editor, and holds nothing more than the service returned.</summary>
[Trait("Category", "Integration")]
public sealed class AssessmentPreviewViewModelTests : IDisposable
{
    private const string HiddenInput = "HIDDEN-INPUT-5f1d";
    private const string HiddenExpected = "HIDDEN-EXPECTED-c2e8";
    private const string Solution = "print('REFERENCE-SOLUTION-0b7a')";

    private readonly AcademicTestBed _bed = new();
    private readonly CurrentSession _session = new();
    private readonly AssessmentService _svc;
    private readonly QuestionService _questions;
    private readonly TestCaseService _tests;

    public AssessmentPreviewViewModelTests()
    {
        var guard = new Guard(_bed.Factory, _bed.Clock);
        _svc = new AssessmentService(_bed.Factory, guard, _bed.Clock);
        _questions = new QuestionService(_bed.Factory, guard, _bed.Clock);
        _tests = new TestCaseService(_bed.Factory, guard, _bed.Clock);
    }

    public void Dispose() => _bed.Dispose();

    private AssessmentPreviewViewModel NewViewModel() => new(_svc, _session);

    private void SignIn(Actor actor) =>
        _session.SignIn(new SignedInUser(actor.UserId, "someone", "Sample Teacher", actor.Roles, false));

    private async Task<long> QuestionAsync(Actor owner, string title, string language = "python", bool withHidden = true)
    {
        var id = (await _questions.CreateAsync(owner, new(title, "Add **two** numbers.", "# starter for " + title, language,
            QuestionDifficulty.Easy, "", false, ScoringMode.PartialCredit, Solution))).Id!.Value;
        Assert.True((await _tests.AddAsync(owner, id, new("1 2", "3", false, ComparisonKind.IgnoreTrailingWhitespace, 0, 0, 1m))).Succeeded);
        if (withHidden) Assert.True((await _tests.AddAsync(owner, id, new(HiddenInput, HiddenExpected, true, ComparisonKind.Exact, 0, 0, 2m))).Succeeded);
        using var db = _bed.Factory.Create();
        db.Questions.Single(q => q.Id == id).IsReady = true;
        db.SaveChanges();
        return id;
    }

    private async Task<long> AssessmentAsync(Actor owner, params long[] questions)
    {
        var id = (await _svc.CreateAsync(owner, new("Loops quiz", "Answer all.", AssessmentMode.Exam, 3, 10m, FeedbackRelease.AfterClose))).Id!.Value;
        var points = 10m;
        foreach (var q in questions) Assert.True((await _svc.AddQuestionAsync(owner, id, q, points++)).Succeeded);
        return id;
    }

    private static string Json(object? value) => System.Text.Json.JsonSerializer.Serialize(value);

    [Fact]
    public async Task A_draft_opens_on_its_first_question_with_the_saved_statement_starter_code_and_visible_tests()
    {
        var teacher = _bed.Teacher();
        var id = await AssessmentAsync(teacher, await QuestionAsync(teacher, "Sum"), await QuestionAsync(teacher, "Reverse", "cpp"));
        SignIn(teacher);
        var vm = NewViewModel();

        await vm.LoadAsync(id);

        Assert.True(vm.Loaded);
        Assert.False(vm.NotFound);
        Assert.False(vm.AccessDenied);
        Assert.Equal(id, vm.Id);
        Assert.Equal("Loops quiz", vm.Preview!.Title);
        Assert.True(vm.HasQuestions);
        Assert.Equal(2, vm.Count);
        Assert.Equal(0, vm.Index);
        Assert.Equal("Question 1 of 2", vm.QuestionLabel);
        var q = vm.Current!;
        Assert.Equal(("Sum", "python", 10m, "# starter for Sum"), (q.Title, q.Language, q.Points, q.StarterCode));
        Assert.Contains("<strong>two</strong>", q.StatementHtml);
        var visible = Assert.Single(q.Tests.Visible);
        Assert.Equal(("1 2", "3"), (visible.Input, visible.ExpectedOutput));
        Assert.Equal(1, q.Tests.HiddenCount);
    }

    [Fact]
    public async Task Nothing_the_screen_holds_carries_hidden_test_text_or_the_reference_solution()
    {
        var teacher = _bed.Teacher();
        var id = await AssessmentAsync(teacher, await QuestionAsync(teacher, "Sum"), await QuestionAsync(teacher, "Reverse"));
        SignIn(teacher);
        var vm = NewViewModel();

        await vm.LoadAsync(id);
        var seen = Json(vm.Preview) + Json(vm.Current);
        vm.Next();
        seen += Json(vm.Current);

        Assert.DoesNotContain(HiddenInput, seen);
        Assert.DoesNotContain(HiddenExpected, seen);
        Assert.DoesNotContain("REFERENCE-SOLUTION", seen);
    }

    [Fact]
    public async Task Next_and_previous_walk_the_questions_in_order_and_stop_at_both_ends()
    {
        var teacher = _bed.Teacher();
        var id = await AssessmentAsync(teacher, await QuestionAsync(teacher, "One"), await QuestionAsync(teacher, "Two"), await QuestionAsync(teacher, "Three"));
        SignIn(teacher);
        var vm = NewViewModel();
        await vm.LoadAsync(id);

        Assert.False(vm.CanGoPrevious);
        Assert.True(vm.CanGoNext);
        vm.Previous();
        Assert.Equal("One", vm.Current!.Title);

        vm.Next();
        Assert.Equal(("Two", "Question 2 of 3"), (vm.Current!.Title, vm.QuestionLabel));
        Assert.True(vm.CanGoPrevious);
        Assert.True(vm.CanGoNext);

        vm.Next();
        Assert.Equal(("Three", 2), (vm.Current!.Title, vm.Index));
        Assert.False(vm.CanGoNext);
        vm.Next();
        Assert.Equal(("Three", "Question 3 of 3"), (vm.Current!.Title, vm.QuestionLabel));

        vm.Previous();
        vm.Previous();
        Assert.Equal("One", vm.Current!.Title);
        Assert.False(vm.CanGoPrevious);
    }

    [Fact]
    public async Task A_published_assessment_shows_its_frozen_copy_not_a_later_bank_edit()
    {
        var teacher = _bed.Teacher();
        var question = await QuestionAsync(teacher, "Sum");
        var id = await AssessmentAsync(teacher, question);
        Assert.True((await _svc.PublishAsync(teacher, id)).Succeeded);
        Assert.True((await _questions.UpdateAsync(teacher, question, new("Sum v2", "Changed.", "# changed", "python",
            QuestionDifficulty.Easy, "", false, ScoringMode.PartialCredit, Solution))).Succeeded);
        SignIn(teacher);
        var vm = NewViewModel();

        await vm.LoadAsync(id);

        Assert.Equal(AssessmentStatus.Published, vm.Preview!.Status);
        Assert.Equal(("Sum", "# starter for Sum"), (vm.Current!.Title, vm.Current.StarterCode));
    }

    [Fact]
    public async Task An_assessment_with_no_questions_is_found_but_has_nothing_to_show()
    {
        var teacher = _bed.Teacher();
        var id = await AssessmentAsync(teacher);
        SignIn(teacher);
        var vm = NewViewModel();

        await vm.LoadAsync(id);

        Assert.True(vm.Loaded);
        Assert.False(vm.NotFound);
        Assert.False(vm.HasQuestions);
        Assert.Equal(0, vm.Count);
        Assert.Null(vm.Current);
        Assert.False(vm.CanGoNext);
        Assert.False(vm.CanGoPrevious);
        vm.Next();
        Assert.Null(vm.Current);
    }

    [Fact]
    public async Task Another_teachers_assessment_and_a_missing_one_are_both_not_found()
    {
        var owner = _bed.Teacher();
        var id = await AssessmentAsync(owner, await QuestionAsync(owner, "Sum"));
        SignIn(_bed.Teacher());
        var vm = NewViewModel();

        await vm.LoadAsync(id);
        Assert.True(vm.NotFound);
        Assert.Null(vm.Preview);
        Assert.Null(vm.Current);

        await vm.LoadAsync(id + 999);
        Assert.True(vm.NotFound);
        Assert.False(vm.AccessDenied);
    }

    [Fact]
    public async Task A_student_is_refused_and_sees_why()
    {
        var teacher = _bed.Teacher();
        var id = await AssessmentAsync(teacher, await QuestionAsync(teacher, "Sum"));
        SignIn(_bed.Student());
        var vm = NewViewModel();

        await vm.LoadAsync(id);

        Assert.True(vm.Loaded);
        Assert.True(vm.AccessDenied);
        Assert.Equal(AssessmentPreviewViewModel.NotAllowedMessage, vm.Message);
        Assert.Null(vm.Preview);
        Assert.Null(vm.Current);
    }

    [Fact]
    public async Task Loading_another_assessment_starts_again_at_its_first_question()
    {
        var teacher = _bed.Teacher();
        var first = await AssessmentAsync(teacher, await QuestionAsync(teacher, "One"), await QuestionAsync(teacher, "Two"));
        var second = await AssessmentAsync(teacher, await QuestionAsync(teacher, "Alpha"), await QuestionAsync(teacher, "Beta"));
        SignIn(teacher);
        var vm = NewViewModel();
        await vm.LoadAsync(first);
        vm.Next();

        await vm.LoadAsync(second);

        Assert.Equal(("Alpha", 0), (vm.Current!.Title, vm.Index));
    }
}
