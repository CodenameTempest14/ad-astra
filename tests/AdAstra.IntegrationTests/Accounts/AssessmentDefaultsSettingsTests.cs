using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Application.SystemSettings;
using AdAstra.Domain;
using AdAstra.IntegrationTests.Academic;
using Xunit;

namespace AdAstra.IntegrationTests.Accounts;

/// <summary>
/// P05-F12 (F-ADM-12): default assessment rules in System settings. An administrator sets what each mode suggests; the same
/// rules an assessment has apply (submissions 1–100 or unlimited, penalty 0–100 % and only with more than one submission);
/// all or nothing with the rest of the settings; one audit row; a teacher reads them, only an administrator changes them.
/// Real SQLite through the normal start-up path. Placeholder names only.
/// </summary>
[Trait("Category", "Integration")]
public sealed class AssessmentDefaultsSettingsTests : IDisposable
{
    private readonly AcademicTestBed _bed = new();
    private SystemSettingsService Svc => new(_bed.Factory, new Guard(_bed.Factory, _bed.Clock), _bed.Clock);
    private static readonly SystemSettingsValues Plain = new("", 8);

    private static readonly AssessmentDefaults Custom = new(
        new ModeDefaults(10m, 0m, FeedbackRelease.Immediately),
        new ModeDefaults(2m, 0m, FeedbackRelease.AfterClose),
        new ModeDefaults(5m, 10m, FeedbackRelease.Never));

    public void Dispose() => _bed.Dispose();

    [Fact]
    public async Task A_new_database_suggests_the_built_in_values()
    {
        Assert.Equal(AssessmentDefaults.BuiltIn, await Svc.AssessmentDefaultsAsync());
        Assert.Equal(new ModeDefaults(3m, 0m, FeedbackRelease.AfterClose), AssessmentDefaults.BuiltIn.Exam);
    }

    [Fact]
    public async Task Saved_defaults_are_read_back_by_a_fresh_service_without_anyone_signed_in()
    {
        var result = await Svc.UpdateAsync(_bed.Admin(), Plain, Custom);
        Assert.True(result.Succeeded);
        Assert.Equal(Custom, await Svc.AssessmentDefaultsAsync());   // new service object, no actor
    }

    [Fact]
    public async Task Unlimited_submissions_and_the_edges_are_accepted()
    {
        var edges = new AssessmentDefaults(
            new ModeDefaults(null, 100m, FeedbackRelease.Never),
            new ModeDefaults(1m, 0m, FeedbackRelease.Immediately),
            new ModeDefaults(100m, 0.5m, FeedbackRelease.AfterClose));
        Assert.True((await Svc.UpdateAsync(_bed.Admin(), Plain, edges)).Succeeded);
        Assert.Equal(edges, await Svc.AssessmentDefaultsAsync());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    [InlineData(-1)]
    [InlineData(2.5)]
    public async Task Submissions_outside_1_to_100_or_not_whole_are_refused_and_nothing_is_stored(double submissions)
    {
        var bad = Custom.With(AssessmentMode.Exam, new ModeDefaults((decimal)submissions, 0m, FeedbackRelease.AfterClose));
        var result = await Svc.UpdateAsync(_bed.Admin(), new SystemSettingsValues("Sample School", 10), bad);

        Assert.Equal(SystemSettingsError.AssessmentDefaultsInvalid, result.Error);
        var problem = Assert.Single(result.DefaultsProblems);
        Assert.Equal((AssessmentMode.Exam, DefaultsField.Submissions), (problem.Mode, problem.Field));
        Assert.Equal(0, _bed.Count(db => db.SystemSettings));   // all or nothing: not even the school name
        Assert.Empty(_bed.Audits("SystemSettingsUpdated"));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(100.5)]
    public async Task A_penalty_outside_0_to_100_is_refused(double penalty)
    {
        var bad = Custom.With(AssessmentMode.Practice, new ModeDefaults(null, (decimal)penalty, FeedbackRelease.Immediately));
        var result = await Svc.UpdateAsync(_bed.Admin(), Plain, bad);

        var problem = Assert.Single(result.DefaultsProblems);
        Assert.Equal((AssessmentMode.Practice, DefaultsField.Penalty), (problem.Mode, problem.Field));
        Assert.Equal(AssessmentDefaults.BuiltIn, await Svc.AssessmentDefaultsAsync());
    }

    [Fact]
    public async Task A_penalty_with_one_submission_is_refused_like_on_an_assessment_and_every_problem_is_named()
    {
        var bad = new AssessmentDefaults(
            new ModeDefaults(0m, 0m, FeedbackRelease.Immediately),               // Practice: submissions
            new ModeDefaults(1m, 5m, FeedbackRelease.Immediately),               // Assignment: penalty with one submission
            new ModeDefaults(3m, 0m, (FeedbackRelease)99));                      // Exam: no such feedback choice
        var result = await Svc.UpdateAsync(_bed.Admin(), Plain, bad);

        Assert.Equal(SystemSettingsError.AssessmentDefaultsInvalid, result.Error);
        Assert.Equal(
            [(AssessmentMode.Practice, DefaultsField.Submissions), (AssessmentMode.Assignment, DefaultsField.Penalty), (AssessmentMode.Exam, DefaultsField.FeedbackRelease)],
            result.DefaultsProblems.Select(p => (p.Mode, p.Field)).ToArray());
        Assert.All(result.DefaultsProblems, p => Assert.False(string.IsNullOrWhiteSpace(p.Message)));
        Assert.Equal(AssessmentDefaults.BuiltIn, await Svc.AssessmentDefaultsAsync());
    }

    [Fact]
    public async Task A_change_writes_one_audit_row_naming_the_changed_keys_and_an_identical_save_writes_none()
    {
        var admin = _bed.Admin();
        await Svc.UpdateAsync(admin, Plain, AssessmentDefaults.BuiltIn.With(AssessmentMode.Exam, new ModeDefaults(5m, 0m, FeedbackRelease.AfterClose)));

        var audit = Assert.Single(_bed.Audits("SystemSettingsUpdated"));
        Assert.Equal(admin.UserId, audit.ActorUserId);
        Assert.Contains("AssessmentDefaults.Exam.Submissions", audit.Details);
        Assert.DoesNotContain("Penalty", audit.Details);
        Assert.DoesNotContain("Practice", audit.Details);

        await Svc.UpdateAsync(admin, Plain, AssessmentDefaults.BuiltIn.With(AssessmentMode.Exam, new ModeDefaults(5m, 0m, FeedbackRelease.AfterClose)));
        Assert.Single(_bed.Audits("SystemSettingsUpdated"));
    }

    [Fact]
    public async Task Saving_without_defaults_leaves_the_saved_defaults_alone()
    {
        var admin = _bed.Admin();
        await Svc.UpdateAsync(admin, Plain, Custom);

        Assert.True((await Svc.UpdateAsync(admin, new SystemSettingsValues("Sample School", 9))).Succeeded);
        Assert.Equal(Custom, await Svc.AssessmentDefaultsAsync());
    }

    [Fact]
    public async Task Only_an_administrator_may_change_the_defaults_and_a_refusal_is_audited()
    {
        await Assert.ThrowsAsync<NotAuthorizedException>(() => Svc.UpdateAsync(_bed.Teacher(), Plain, Custom));
        await Assert.ThrowsAsync<NotAuthorizedException>(() => Svc.UpdateAsync(_bed.Student(), Plain, Custom));
        await Assert.ThrowsAsync<NotAuthorizedException>(() => Svc.UpdateAsync(null, Plain, Custom));

        Assert.Equal(0, _bed.Count(db => db.SystemSettings));
        Assert.Equal(3, _bed.Count(db => db.AuditEvents.Where(a => a.Outcome == AuditOutcome.Refused)));
    }

    [Fact]
    public async Task A_stored_value_that_is_not_valid_reads_as_the_built_in_value()
    {
        using (var db = _bed.Factory.Create())
        {
            db.SystemSettings.Add(new SystemSetting { Key = AssessmentDefaultsKeys.For(AssessmentMode.Exam, DefaultsField.Submissions), Value = "lots" });
            db.SystemSettings.Add(new SystemSetting { Key = AssessmentDefaultsKeys.For(AssessmentMode.Exam, DefaultsField.Penalty), Value = "250" });
            db.SystemSettings.Add(new SystemSetting { Key = AssessmentDefaultsKeys.For(AssessmentMode.Exam, DefaultsField.FeedbackRelease), Value = "Never" });
            db.SaveChanges();
        }

        var exam = (await Svc.AssessmentDefaultsAsync()).Exam;
        Assert.Equal(new ModeDefaults(3m, 0m, FeedbackRelease.Never), exam);   // the two bad values fall back, the good one is used
    }
}
