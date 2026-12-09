using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Application.SystemSettings;
using AdAstra.Application.Execution;
using AdAstra.Domain;
using AdAstra.IntegrationTests.Academic;
using Xunit;

namespace AdAstra.IntegrationTests.Assessments;

/// <summary>P05-F06 (owner, s80): a mode only SUGGESTS defaults in the editor. Picking a mode on a draft fills the rules
/// the teacher has not changed by hand; every rule stays editable (the submission limit included); nothing is forced.</summary>
[Trait("Category", "Integration")]
public sealed class AssessmentEditorModeTests : IDisposable
{
    private readonly AcademicTestBed _bed = new();
    private readonly CurrentSession _session = new();
    private readonly AssessmentService _svc;
    private Actor? _teacher;

    public AssessmentEditorModeTests()
    {
        var guard = new Guard(_bed.Factory, _bed.Clock);
        _svc = new AssessmentService(_bed.Factory, guard, _bed.Clock);
    }

    public void Dispose() => _bed.Dispose();

    private async Task<AssessmentEditorViewModel> NewDraftAsync()
    {
        var teacher = _teacher = _bed.Teacher();
        _session.SignIn(new SignedInUser(teacher.UserId, "someone", "Sample Teacher", teacher.Roles, false));
        var guard = new Guard(_bed.Factory, _bed.Clock);
        var vm = new AssessmentEditorViewModel(_svc, new QuestionService(_bed.Factory, guard, _bed.Clock), _bed.MyClasses, new SystemSettingsService(_bed.Factory, new Guard(_bed.Factory, _bed.Clock), _bed.Clock), _session, _bed.Clock);
        await vm.LoadAsync(null);
        return vm;
    }

    [Fact]
    public async Task Picking_Exam_on_an_untouched_draft_suggests_three_submissions_and_feedback_after_close()
    {
        var vm = await NewDraftAsync();

        vm.ChooseMode(AssessmentMode.Exam);

        Assert.Equal(AssessmentMode.Exam, vm.Mode);
        Assert.Equal(3m, vm.MaxSubmissions);
        Assert.Equal(0m, vm.PenaltyPercent);
        Assert.Equal(FeedbackRelease.AfterClose, vm.FeedbackRelease);
        Assert.NotNull(vm.ModeNote);
        Assert.Contains("3 submissions", vm.ModeNote);
    }

    [Fact]
    public async Task Picking_Exam_then_Practice_goes_back_to_the_practice_suggestion()
    {
        var vm = await NewDraftAsync();
        vm.ChooseMode(AssessmentMode.Exam);

        vm.ChooseMode(AssessmentMode.Practice);

        Assert.Null(vm.MaxSubmissions);
        Assert.Equal(FeedbackRelease.Immediately, vm.FeedbackRelease);
        Assert.Equal(AssessmentMode.Practice, vm.Mode);
    }

    [Fact]
    public async Task A_limit_the_teacher_set_by_hand_survives_a_mode_change_while_the_untouched_rules_follow()
    {
        var vm = await NewDraftAsync();
        vm.ChooseMode(AssessmentMode.Exam);
        vm.MaxSubmissions = 5m;                      // the teacher's own choice

        vm.ChooseMode(AssessmentMode.Practice);

        Assert.Equal(5m, vm.MaxSubmissions);                          // kept
        Assert.Equal(FeedbackRelease.Immediately, vm.FeedbackRelease); // still the suggestion, so it follows
    }

    [Fact]
    public async Task A_penalty_or_feedback_the_teacher_set_by_hand_also_survives()
    {
        var vm = await NewDraftAsync();
        vm.PenaltyPercent = 10m;
        vm.FeedbackRelease = FeedbackRelease.Never;

        vm.ChooseMode(AssessmentMode.Exam);

        Assert.Equal(10m, vm.PenaltyPercent);
        Assert.Equal(FeedbackRelease.Never, vm.FeedbackRelease);
        Assert.Equal(3m, vm.MaxSubmissions);          // this one was untouched
    }

    [Fact]
    public async Task The_teacher_can_clear_or_change_the_suggested_limit_and_save_it()
    {
        var vm = await NewDraftAsync();
        vm.ChooseMode(AssessmentMode.Exam);

        vm.MaxSubmissions = null;                    // unlimited, against the suggestion
        vm.Title = "Quiz 1";
        Assert.True(await vm.SaveAsync());
        var view = await _svc.GetAsync(_teacher, vm.Id!.Value);

        Assert.NotNull(view);
        Assert.Equal(AssessmentMode.Exam, view!.Mode);
        Assert.Null(view.MaxSubmissions);
    }

    [Fact]
    public async Task Picking_the_mode_that_is_already_chosen_changes_nothing_and_shows_no_note()
    {
        var vm = await NewDraftAsync();
        vm.MaxSubmissions = 7m;

        vm.ChooseMode(vm.Mode);

        Assert.Equal(7m, vm.MaxSubmissions);
        Assert.Null(vm.ModeNote);
    }

    [Fact]
    public async Task A_mode_change_that_alters_no_rule_shows_no_note()
    {
        var vm = await NewDraftAsync();               // Assignment, unlimited, 0 %, immediately

        vm.ChooseMode(AssessmentMode.Practice);       // same suggestion

        Assert.Equal(AssessmentMode.Practice, vm.Mode);
        Assert.Null(vm.ModeNote);
    }

    [Fact]
    public async Task A_published_assessment_is_never_touched_by_a_mode_pick()
    {
        var vm = await NewDraftAsync();
        vm.Title = "Done";
        Assert.True(await vm.SaveAsync());
        using (var db = _bed.Factory.Create())
        {
            db.Assessments.Single(a => a.Id == vm.Id).Status = AssessmentStatus.Published;
            db.SaveChanges();
        }
        await vm.LoadAsync(vm.Id);
        Assert.True(vm.IsReadOnly);
        var before = (vm.Mode, vm.MaxSubmissions, vm.PenaltyPercent, vm.FeedbackRelease);

        vm.ChooseMode(AssessmentMode.Exam);

        Assert.Equal(before, (vm.Mode, vm.MaxSubmissions, vm.PenaltyPercent, vm.FeedbackRelease));
        Assert.Null(vm.ModeNote);
    }

    [Fact]
    public async Task The_note_goes_away_when_the_teacher_changes_a_rule()
    {
        var vm = await NewDraftAsync();
        vm.ChooseMode(AssessmentMode.Exam);
        Assert.NotNull(vm.ModeNote);

        vm.ClearModeNote();

        Assert.Null(vm.ModeNote);
    }

    [Fact]
    public void The_suggestions_are_the_ones_the_owner_was_shown()
    {
        Assert.Equal(new ModeDefaults(null, 0m, FeedbackRelease.Immediately), ModeDefaults.For(AssessmentMode.Practice));
        Assert.Equal(new ModeDefaults(null, 0m, FeedbackRelease.Immediately), ModeDefaults.For(AssessmentMode.Assignment));
        Assert.Equal(new ModeDefaults(3m, 0m, FeedbackRelease.AfterClose), ModeDefaults.For(AssessmentMode.Exam));
    }
}
