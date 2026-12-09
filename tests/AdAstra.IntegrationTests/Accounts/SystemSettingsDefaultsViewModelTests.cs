using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Application.SystemSettings;
using AdAstra.Domain;
using AdAstra.IntegrationTests.Academic;
using Xunit;

namespace AdAstra.IntegrationTests.Accounts;

/// <summary>
/// P05-F12 (F-ADM-12): the "Assessment defaults" card of the System settings screen, tested without a browser against the
/// REAL service and a real SQLite file. One row per mode; typed text that is not a number, the service's refusals beside the
/// right row and field, the changed flag, one Save for the whole form. Placeholder names only.
/// </summary>
[Trait("Category", "Integration")]
public sealed class SystemSettingsDefaultsViewModelTests : IDisposable
{
    private readonly AcademicTestBed _bed = new();
    private readonly CurrentSession _session = new();

    public void Dispose() => _bed.Dispose();

    private SystemSettingsService Svc => new(_bed.Factory, new Guard(_bed.Factory, _bed.Clock), _bed.Clock);

    private async Task<SystemSettingsViewModel> OpenAsync(Actor? actor = null)
    {
        actor ??= _bed.Admin();
        _session.SignIn(new SignedInUser(actor.UserId, "someone", "Sample Person", actor.Roles, false));
        var vm = new SystemSettingsViewModel(Svc, _session);
        await vm.LoadAsync();
        return vm;
    }

    private static DefaultsRow Row(SystemSettingsViewModel vm, AssessmentMode mode) => vm.Defaults.Single(r => r.Mode == mode);

    [Fact]
    public async Task The_card_shows_one_row_per_mode_with_the_saved_values()
    {
        var vm = await OpenAsync();

        Assert.Equal([AssessmentMode.Practice, AssessmentMode.Assignment, AssessmentMode.Exam], vm.Defaults.Select(r => r.Mode).ToArray());
        var exam = Row(vm, AssessmentMode.Exam);
        Assert.Equal(("3", "0", FeedbackRelease.AfterClose), (exam.Submissions, exam.Penalty, exam.FeedbackRelease));
        Assert.Equal("", Row(vm, AssessmentMode.Practice).Submissions);   // empty = unlimited
        Assert.False(vm.IsChanged);
    }

    [Fact]
    public async Task Changing_a_default_marks_the_form_changed_and_saving_stores_it()
    {
        var vm = await OpenAsync();
        var exam = Row(vm, AssessmentMode.Exam);
        exam.Submissions = " 5 ";
        exam.Penalty = "10";
        exam.FeedbackRelease = FeedbackRelease.Never;
        Assert.True(vm.IsChanged);

        Assert.True(await vm.SaveAsync());

        Assert.Equal(SystemSettingsViewModel.SavedMessage, vm.Message);
        Assert.False(vm.IsChanged);
        Assert.Equal(new ModeDefaults(5m, 10m, FeedbackRelease.Never), (await Svc.AssessmentDefaultsAsync()).Exam);
        Assert.Equal("5", Row(vm, AssessmentMode.Exam).Submissions);
    }

    [Fact]
    public async Task Text_that_is_not_a_number_is_explained_beside_its_row_and_nothing_is_saved()
    {
        var vm = await OpenAsync();
        vm.SchoolName = "Sample School";
        Row(vm, AssessmentMode.Exam).Submissions = "five";
        Row(vm, AssessmentMode.Practice).Penalty = "ten";

        Assert.False(await vm.SaveAsync());

        Assert.NotNull(Row(vm, AssessmentMode.Exam).SubmissionsError);
        Assert.NotNull(Row(vm, AssessmentMode.Practice).PenaltyError);
        Assert.Null(Row(vm, AssessmentMode.Assignment).SubmissionsError);
        Assert.Null(Row(vm, AssessmentMode.Exam).PenaltyError);
        Assert.Equal(0, _bed.Count(db => db.SystemSettings));   // not even the school name
    }

    [Fact]
    public async Task The_services_refusal_is_shown_beside_the_right_mode_and_field()
    {
        var vm = await OpenAsync();
        var assignment = Row(vm, AssessmentMode.Assignment);
        assignment.Submissions = "1";
        assignment.Penalty = "5";
        Row(vm, AssessmentMode.Exam).Submissions = "101";

        Assert.False(await vm.SaveAsync());

        Assert.Contains("more than one submission", assignment.PenaltyError);
        Assert.Null(assignment.SubmissionsError);
        Assert.Contains("1 to 100", Row(vm, AssessmentMode.Exam).SubmissionsError);
        Assert.True(vm.HasDefaultsErrors);
        Assert.Equal(AssessmentDefaults.BuiltIn, await Svc.AssessmentDefaultsAsync());
    }

    [Fact]
    public async Task An_empty_penalty_is_read_as_0_and_fixing_a_mistake_clears_its_message()
    {
        var vm = await OpenAsync();
        var exam = Row(vm, AssessmentMode.Exam);
        exam.Submissions = "0";
        Assert.False(await vm.SaveAsync());
        Assert.NotNull(exam.SubmissionsError);

        exam.Submissions = "4";
        exam.Penalty = "";
        Assert.True(await vm.SaveAsync());
        Assert.Null(Row(vm, AssessmentMode.Exam).SubmissionsError);
        Assert.False(vm.HasDefaultsErrors);
        Assert.Equal(new ModeDefaults(4m, 0m, FeedbackRelease.AfterClose), (await Svc.AssessmentDefaultsAsync()).Exam);
    }

    [Fact]
    public async Task Discard_puts_the_saved_defaults_back_and_clears_their_messages()
    {
        var vm = await OpenAsync();
        Row(vm, AssessmentMode.Exam).Submissions = "zero";
        await vm.SaveAsync();
        Row(vm, AssessmentMode.Practice).FeedbackRelease = FeedbackRelease.Never;

        vm.Discard();

        Assert.Equal("3", Row(vm, AssessmentMode.Exam).Submissions);
        Assert.Null(Row(vm, AssessmentMode.Exam).SubmissionsError);
        Assert.Equal(FeedbackRelease.Immediately, Row(vm, AssessmentMode.Practice).FeedbackRelease);
        Assert.False(vm.IsChanged);
    }

    [Fact]
    public async Task A_teacher_is_refused_and_their_save_stores_no_default()
    {
        var vm = await OpenAsync(_bed.Teacher());
        Assert.True(vm.AccessDenied);
        Row(vm, AssessmentMode.Exam).Submissions = "9";

        Assert.False(await vm.SaveAsync());
        Assert.Equal(0, _bed.Count(db => db.SystemSettings));
    }

    [Fact]
    public async Task The_screen_opens_on_the_general_group_and_a_refused_save_shows_the_group_with_the_message()
    {
        var vm = await OpenAsync();
        Assert.Equal(SystemSettingsViewModel.GeneralGroup, vm.Group);

        Row(vm, AssessmentMode.Exam).Submissions = "0";   // typed on the defaults group, then the admin went back to General
        vm.Group = SystemSettingsViewModel.GeneralGroup;
        Assert.False(await vm.SaveAsync());
        Assert.Equal(SystemSettingsViewModel.DefaultsGroup, vm.Group);

        vm.MinimumLength = "abc";   // a message on both groups: General first
        Assert.False(await vm.SaveAsync());
        Assert.Equal(SystemSettingsViewModel.GeneralGroup, vm.Group);
    }
}
