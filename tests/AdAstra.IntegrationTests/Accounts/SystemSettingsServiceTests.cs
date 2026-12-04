using AdAstra.Application.Accounts;
using AdAstra.Application.SystemSettings;
using AdAstra.Domain;
using AdAstra.Infrastructure.Security;
using AdAstra.IntegrationTests.Academic;
using Xunit;

namespace AdAstra.IntegrationTests.Accounts;

/// <summary>
/// P04-F05 (F-ADM-12) system settings: school name and minimum password length. Real SQLite through the normal
/// start-up path; the rules a screen could not enforce alone. Placeholder names only.
/// </summary>
[Trait("Category", "Integration")]
public sealed class SystemSettingsServiceTests : IDisposable
{
    private readonly AcademicTestBed _bed = new();
    private SystemSettingsService Svc => new(_bed.Factory, new Guard(_bed.Factory, _bed.Clock), _bed.Clock);

    public void Dispose() => _bed.Dispose();

    [Fact]
    public async Task A_new_database_has_no_school_name_and_the_lowest_allowed_length()
    {
        var values = await Svc.GetAsync(_bed.Admin());
        Assert.Equal("", values.SchoolName);
        Assert.Equal(8, values.PasswordMinimumLength);
    }

    [Fact]
    public async Task A_saved_change_is_read_back_by_a_fresh_service_and_trimmed()
    {
        var admin = _bed.Admin();
        var result = await Svc.UpdateAsync(admin, new SystemSettingsValues("  Sample High School ", 12));
        Assert.True(result.Succeeded);

        var again = await Svc.GetAsync(admin);   // new service object = nothing kept in memory
        Assert.Equal(new SystemSettingsValues("Sample High School", 12), again);
    }

    [Theory]
    [InlineData(7)]
    [InlineData(0)]
    [InlineData(-3)]
    [InlineData(65)]
    public async Task A_minimum_length_outside_8_to_64_is_refused_and_nothing_changes(int length)
    {
        var admin = _bed.Admin();
        var result = await Svc.UpdateAsync(admin, new SystemSettingsValues("Sample School", length));

        Assert.Equal(SystemSettingsError.MinimumLengthOutOfRange, result.Error);
        Assert.Equal("", (await Svc.GetAsync(admin)).SchoolName);
        Assert.Empty(_bed.Audits("SystemSettingsUpdated"));
    }

    [Theory]
    [InlineData(8)]
    [InlineData(64)]
    public async Task The_edges_8_and_64_are_accepted(int length)
    {
        Assert.True((await Svc.UpdateAsync(_bed.Admin(), new SystemSettingsValues("", length))).Succeeded);
    }

    [Fact]
    public async Task A_school_name_longer_than_100_characters_is_refused()
    {
        var admin = _bed.Admin();
        Assert.True((await Svc.UpdateAsync(admin, new SystemSettingsValues(new string('a', 100), 8))).Succeeded);
        var result = await Svc.UpdateAsync(admin, new SystemSettingsValues(new string('a', 101), 8));
        Assert.Equal(SystemSettingsError.SchoolNameTooLong, result.Error);
    }

    [Fact]
    public async Task The_saved_length_is_the_one_the_password_rules_use()
    {
        var admin = _bed.Admin();
        await Svc.UpdateAsync(admin, new SystemSettingsValues("", 14));

        // "Abcdef1!" is fine at 8 and too short at 14: the same stored value drives the real service.
        var target = _bed.AddUser("learner1", UserStatus.Active, Role.Student);
        var result = await new AccountAdministrationService(_bed.Factory, new Guard(_bed.Factory, _bed.Clock), new Pbkdf2PasswordHasher(), _bed.Clock)
            .ResetPasswordAsync(admin, target);
        Assert.True(result.Result.Succeeded);
        Assert.True(result.TemporaryPassword!.Length >= 14);
        Assert.Equal(14, await Svc.PasswordMinimumLengthAsync());
    }

    [Fact]
    public async Task A_value_below_8_found_in_an_older_database_reads_as_8()
    {
        using (var db = _bed.Factory.Create())
        {
            db.SystemSettings.Add(new SystemSetting { Key = AuthenticationService.MinimumLengthSettingKey, Value = "5" });
            db.SaveChanges();
        }
        Assert.Equal(8, (await Svc.GetAsync(_bed.Admin())).PasswordMinimumLength);
        Assert.Equal(8, await Svc.PasswordMinimumLengthAsync());
    }

    [Fact]
    public async Task A_change_writes_one_audit_row_naming_what_changed_and_no_change_writes_none()
    {
        var admin = _bed.Admin();
        await Svc.UpdateAsync(admin, new SystemSettingsValues("Sample School", 10));
        var audit = Assert.Single(_bed.Audits("SystemSettingsUpdated"));
        Assert.Equal(admin.UserId, audit.ActorUserId);
        Assert.Contains("School.Name", audit.Details);
        Assert.Contains("Accounts.PasswordMinimumLength", audit.Details);

        await Svc.UpdateAsync(admin, new SystemSettingsValues("Sample School", 10));   // identical
        Assert.Single(_bed.Audits("SystemSettingsUpdated"));

        await Svc.UpdateAsync(admin, new SystemSettingsValues("Sample School", 11));   // only the length
        var second = _bed.Audits("SystemSettingsUpdated").OrderBy(a => a.Id).Last();
        Assert.DoesNotContain("School.Name", second.Details);
    }

    [Fact]
    public async Task Only_an_administrator_may_read_or_change_the_settings_and_a_refusal_is_audited()
    {
        var teacher = _bed.Teacher();
        await Assert.ThrowsAsync<NotAuthorizedException>(() => Svc.GetAsync(teacher));
        await Assert.ThrowsAsync<NotAuthorizedException>(() => Svc.UpdateAsync(teacher, new SystemSettingsValues("X", 9)));
        await Assert.ThrowsAsync<NotAuthorizedException>(() => Svc.UpdateAsync(null, new SystemSettingsValues("X", 9)));
        await Assert.ThrowsAsync<NotAuthorizedException>(() => Svc.UpdateAsync(_bed.Student(), new SystemSettingsValues("X", 9)));

        Assert.Equal(0, _bed.Count(db => db.SystemSettings));
        Assert.Equal(4, _bed.Count(db => db.AuditEvents.Where(a => a.Outcome == AuditOutcome.Refused)));
    }

    [Fact]
    public async Task The_school_name_is_public_for_the_sign_in_and_first_run_pages_but_only_as_name_and_length()
    {
        await Svc.UpdateAsync(_bed.Admin(), new SystemSettingsValues("Sample School", 9));
        var shown = await Svc.PublicAsync();   // nobody signed in
        Assert.Equal(("Sample School", 9), (shown.SchoolName, shown.PasswordMinimumLength));
    }
}
