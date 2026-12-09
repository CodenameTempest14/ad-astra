using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Application.SystemSettings;
using AdAstra.Domain;
using AdAstra.IntegrationTests.Academic;
using Xunit;

namespace AdAstra.IntegrationTests.Assessments;

/// <summary>P05-F12 (F-ADM-12): the defaults an administrator saves in System settings are what the assessment editor starts with
/// and suggests per mode. Still only a suggestion (s80): every rule stays editable and the service forces nothing.</summary>
[Trait("Category", "Integration")]
public sealed class AssessmentEditorDefaultsTests : IDisposable
{
    private readonly AcademicTestBed _bed = new();
    private readonly CurrentSession _session = new();

    private static readonly AssessmentDefaults Custom = new(
        new ModeDefaults(10m, 0m, FeedbackRelease.Immediately),
        new ModeDefaults(2m, 0m, FeedbackRelease.AfterClose),
        new ModeDefaults(5m, 10m, FeedbackRelease.Never));

    public void Dispose() => _bed.Dispose();

    private Guard NewGuard() => new(_bed.Factory, _bed.Clock);
    private SystemSettingsService Settings() => new(_bed.Factory, NewGuard(), _bed.Clock);

    private async Task SaveDefaultsAsync(AssessmentDefaults defaults)
        => Assert.True((await Settings().UpdateAsync(_bed.Admin(), new SystemSettingsValues("", 8), defaults)).Succeeded);

    private async Task<AssessmentEditorViewModel> OpenAsync(long? id = null)
    {
        if (_session.Actor is null)
        {
            var teacher = _bed.Teacher();
            _session.SignIn(new SignedInUser(teacher.UserId, "someone", "Sample Teacher", teacher.Roles, false));
        }
        var guard = NewGuard();
        var vm = new AssessmentEditorViewModel(new AssessmentService(_bed.Factory, guard, _bed.Clock), new QuestionService(_bed.Factory, guard, _bed.Clock),
            _bed.MyClasses, Settings(), _session, _bed.Clock);
        await vm.LoadAsync(id);
        return vm;
    }

    [Fact]
    public async Task An_administrators_exam_defaults_are_what_a_teacher_is_offered_and_saved_as_typed()
    {
        // Acceptance (F-ADM-12 default assessment policies): the admin sets the defaults once; the teacher sees them, may change them.
        await SaveDefaultsAsync(Custom);
        var vm = await OpenAsync();

        Assert.Equal((AssessmentMode.Assignment, 2m, 0m, FeedbackRelease.AfterClose), (vm.Mode, vm.MaxSubmissions, vm.PenaltyPercent, vm.FeedbackRelease));
        Assert.False(vm.IsChanged);   // a fresh form is not "changed" just because the defaults are not the built-in ones

        vm.ChooseMode(AssessmentMode.Exam);
        Assert.Equal((5m, 10m, FeedbackRelease.Never), (vm.MaxSubmissions, vm.PenaltyPercent, vm.FeedbackRelease));
        Assert.Contains("5 submissions", vm.ModeNote);

        vm.Title = "Sample exam";
        vm.MaxSubmissions = 7m;   // still the teacher's choice
        Assert.True(await vm.SaveAsync());
        var stored = await new AssessmentService(_bed.Factory, NewGuard(), _bed.Clock).GetAsync(_session.Actor, vm.Id!.Value);
        Assert.Equal((AssessmentMode.Exam, (int?)7, 10m, FeedbackRelease.Never), (stored!.Mode, stored.MaxSubmissions, stored.PenaltyPercent, stored.FeedbackRelease));
    }

    [Fact]
    public async Task With_nothing_set_the_editor_still_offers_the_built_in_values()
    {
        var vm = await OpenAsync();
        Assert.Equal((null, 0m, FeedbackRelease.Immediately), (vm.MaxSubmissions, vm.PenaltyPercent, vm.FeedbackRelease));
        vm.ChooseMode(AssessmentMode.Exam);
        Assert.Equal((3m, FeedbackRelease.AfterClose), (vm.MaxSubmissions, vm.FeedbackRelease));
    }

    [Fact]
    public async Task A_rule_the_teacher_changed_by_hand_stays_when_measured_against_the_configured_suggestion()
    {
        await SaveDefaultsAsync(Custom);
        var vm = await OpenAsync();
        vm.FeedbackRelease = FeedbackRelease.Immediately;   // by hand: differs from Assignment's configured AfterClose

        vm.ChooseMode(AssessmentMode.Exam);

        Assert.Equal(5m, vm.MaxSubmissions);                          // untouched (2 = the configured suggestion) → Exam's 5
        Assert.Equal(FeedbackRelease.Immediately, vm.FeedbackRelease); // hand-set → kept
    }

    [Fact]
    public async Task Going_back_to_practice_uses_practices_configured_values()
    {
        await SaveDefaultsAsync(Custom);
        var vm = await OpenAsync();
        vm.ChooseMode(AssessmentMode.Exam);
        vm.ChooseMode(AssessmentMode.Practice);
        Assert.Equal((10m, 0m, FeedbackRelease.Immediately), (vm.MaxSubmissions, vm.PenaltyPercent, vm.FeedbackRelease));
    }

    [Fact]
    public async Task An_existing_assessment_keeps_its_own_rules_and_mode_suggestions_measure_from_its_stored_mode()
    {
        var first = await OpenAsync();
        first.Title = "Sample draft";
        Assert.True(await first.SaveAsync());   // saved with the built-in Assignment values (unlimited, Immediately)

        await SaveDefaultsAsync(Custom);
        var vm = await OpenAsync(first.Id);
        Assert.Equal((null, FeedbackRelease.Immediately), (vm.MaxSubmissions, vm.FeedbackRelease));   // opening changes nothing
        Assert.False(vm.IsChanged);
    }
}
