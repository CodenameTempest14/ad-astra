using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Application.SystemSettings;
using AdAstra.Application.Execution;
using AdAstra.Domain;
using AdAstra.IntegrationTests.Academic;
using Xunit;

namespace AdAstra.IntegrationTests.Assessments;

/// <summary>P05-F13 / F-TCH-11b (owner, s81): the teacher sets how many runs a student may make on EACH question; empty = unlimited;
/// any mode; no mode suggests a number; frozen on publish. The P07 run service enforces it; here the service stores and refuses.</summary>
[Trait("Category", "Integration")]
public sealed class AssessmentRunLimitTests : IDisposable
{
    private readonly AcademicTestBed _bed = new();
    private readonly CurrentSession _session = new();
    private readonly QuestionService _questions;
    private readonly TestCaseService _tests;
    private readonly AssessmentService _svc;

    public AssessmentRunLimitTests()
    {
        var guard = new Guard(_bed.Factory, _bed.Clock);
        _questions = new QuestionService(_bed.Factory, guard, _bed.Clock);
        _tests = new TestCaseService(_bed.Factory, guard, _bed.Clock);
        _svc = new AssessmentService(_bed.Factory, guard, _bed.Clock);
    }

    public void Dispose() => _bed.Dispose();

    private static AssessmentInput A(int? runs, AssessmentMode mode = AssessmentMode.Exam) =>
        new("Quiz 1", "", mode, 3, 0m, FeedbackRelease.AfterClose, runs);

    private async Task<long> CreateAsync(Actor owner, int? runs)
    {
        var result = await _svc.CreateAsync(owner, A(runs));
        Assert.True(result.Succeeded, string.Join("; ", result.Problems.Select(p => p.Message)));
        return result.Id!.Value;
    }

    private async Task<long> ReadyQuestionAsync(Actor owner)
    {
        var id = (await _questions.CreateAsync(owner, new("Sum", "Add.", "", "python", QuestionDifficulty.Easy, "", false, ScoringMode.PartialCredit, "print(3)"))).Id!.Value;
        Assert.True((await _tests.AddAsync(owner, id, new("1 2", "3", false, ComparisonKind.IgnoreTrailingWhitespace, 0, 0, 1m))).Succeeded);
        using var db = _bed.Factory.Create();
        db.Questions.Single(q => q.Id == id).IsReady = true;
        db.SaveChanges();
        return id;
    }

    // ---- the service ------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_run_limit_is_stored_and_read_back()
    {
        var owner = _bed.Teacher();
        var id = await CreateAsync(owner, 10);

        Assert.Equal(10, (await _svc.GetAsync(owner, id))!.MaxRunsPerQuestion);
    }

    [Fact]
    public async Task No_run_limit_means_unlimited()
    {
        var owner = _bed.Teacher();
        var id = await CreateAsync(owner, null);

        Assert.Null((await _svc.GetAsync(owner, id))!.MaxRunsPerQuestion);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(501)]
    public async Task A_run_limit_outside_1_to_500_is_refused_in_its_own_field_and_nothing_is_saved(int runs)
    {
        var owner = _bed.Teacher();

        var result = await _svc.CreateAsync(owner, A(runs));

        Assert.False(result.Succeeded);
        var problem = Assert.Single(result.Problems);
        Assert.Equal(AssessmentField.MaxRuns, problem.Field);
        Assert.Equal("Allow from 1 to 500 runs per question, or leave it unlimited.", problem.Message);
        Assert.Empty(await _svc.ListAsync(owner));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(500)]
    public async Task The_ends_of_the_range_are_accepted(int runs)
    {
        var owner = _bed.Teacher();
        var id = await CreateAsync(owner, runs);

        Assert.Equal(runs, (await _svc.GetAsync(owner, id))!.MaxRunsPerQuestion);
    }

    [Theory]
    [InlineData(AssessmentMode.Practice)]
    [InlineData(AssessmentMode.Assignment)]
    [InlineData(AssessmentMode.Exam)]
    public async Task Every_mode_may_have_a_run_limit(AssessmentMode mode)
    {
        var owner = _bed.Teacher();

        var result = await _svc.CreateAsync(owner, A(7, mode));

        Assert.True(result.Succeeded);
        Assert.Equal(7, (await _svc.GetAsync(owner, result.Id!.Value))!.MaxRunsPerQuestion);
    }

    [Fact]
    public async Task A_draft_can_change_its_run_limit_but_a_published_one_cannot()
    {
        var owner = _bed.Teacher();
        var id = await CreateAsync(owner, 10);
        Assert.True((await _svc.UpdateAsync(owner, id, A(20))).Succeeded);
        Assert.Equal(20, (await _svc.GetAsync(owner, id))!.MaxRunsPerQuestion);

        Assert.True((await _svc.AddQuestionAsync(owner, id, await ReadyQuestionAsync(owner), 5m)).Succeeded);
        Assert.True((await _svc.PublishAsync(owner, id)).Succeeded);
        var refused = await _svc.UpdateAsync(owner, id, A(99));

        Assert.False(refused.Succeeded);
        Assert.Equal(20, (await _svc.GetAsync(owner, id))!.MaxRunsPerQuestion);
    }

    [Fact]
    public async Task The_preview_shows_the_run_limit_a_student_will_have()
    {
        var owner = _bed.Teacher();
        var id = await CreateAsync(owner, 12);

        Assert.Equal(12, (await _svc.PreviewAsync(owner, id))!.MaxRunsPerQuestion);
    }

    // ---- the editor -------------------------------------------------------------------------------------------

    private AssessmentEditorViewModel Editor(Actor teacher)
    {
        _session.SignIn(new SignedInUser(teacher.UserId, "someone", "Sample Teacher", teacher.Roles, false));
        return new AssessmentEditorViewModel(_svc, _questions, _bed.MyClasses, new SystemSettingsService(_bed.Factory, new Guard(_bed.Factory, _bed.Clock), _bed.Clock), _session, _bed.Clock);
    }

    [Fact]
    public async Task The_editor_starts_unlimited_saves_a_typed_limit_and_shows_it_after_reopening()
    {
        var owner = _bed.Teacher();
        var vm = Editor(owner);
        await vm.LoadAsync(null);
        Assert.Null(vm.MaxRunsPerQuestion);

        vm.Title = "Quiz 1";
        vm.MaxRunsPerQuestion = 15m;
        Assert.True(await vm.SaveAsync());
        Assert.Equal(15, (await _svc.GetAsync(owner, vm.Id!.Value))!.MaxRunsPerQuestion);

        var reopened = Editor(owner);
        await reopened.LoadAsync(vm.Id);
        Assert.Equal(15m, reopened.MaxRunsPerQuestion);
        Assert.False(reopened.IsChanged);
    }

    [Fact]
    public async Task The_editor_puts_a_refused_run_limit_on_the_rules_tab_and_Discard_brings_back_the_saved_one()
    {
        var owner = _bed.Teacher();
        var vm = Editor(owner);
        await vm.LoadAsync(await CreateAsync(owner, 10));

        vm.MaxRunsPerQuestion = 900m;
        Assert.True(vm.IsChanged);
        Assert.False(await vm.SaveAsync());

        Assert.Equal("Allow from 1 to 500 runs per question, or leave it unlimited.", vm.Error(AssessmentField.MaxRuns));
        Assert.True(vm.RulesHaveErrors);
        Assert.Equal(AssessmentEditorViewModel.RulesTab, vm.Tab);

        vm.Discard();
        Assert.Equal(10m, vm.MaxRunsPerQuestion);
        Assert.False(vm.IsChanged);
    }

    [Fact]
    public async Task Picking_a_mode_never_touches_the_run_limit()
    {
        var owner = _bed.Teacher();
        var vm = Editor(owner);
        await vm.LoadAsync(null);

        vm.ChooseMode(AssessmentMode.Exam);
        Assert.Null(vm.MaxRunsPerQuestion);

        vm.MaxRunsPerQuestion = 8m;
        vm.ChooseMode(AssessmentMode.Practice);
        Assert.Equal(8m, vm.MaxRunsPerQuestion);
    }
}
