using AdAstra.Application.Accounts;
using AdAstra.Application.Data;
using AdAstra.Application.SystemSettings;
using AdAstra.Domain;
using AdAstra.Infrastructure.Database;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace AdAstra.IntegrationTests.Accounts;

/// <summary>
/// P04-UI-03 (forced change-password dialog, template change-password-dialog): without the browser. The view model must
/// (1) list the D-041 rules with met / unmet and allow Save only when all are met, (2) never call the service when the
/// confirmation differs, (3) clear the session's must-change flag only after the service accepted the password,
/// (4) forget the typed passwords after every attempt. Placeholder names only.
/// </summary>
[Trait("Category", "Integration")]
public sealed class ChangePasswordViewModelTests : IDisposable
{
    private const string TemporaryPassword = "Start-2026a";
    private const string NewPassword = "Second-2026b";
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "adastra-it-" + Guid.NewGuid().ToString("N"));
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 4, 8, 0, 0, TimeSpan.Zero));
    private readonly IAppDbContextFactory _factory;
    private readonly AuthenticationService _auth;
    private readonly CurrentSession _session = new();
    private readonly long _studentId;

    public ChangePasswordViewModelTests()
    {
        var db = Path.Combine(_folder, "adastra.db");
        Assert.True(new DatabaseInitializer(db, NullLogger<DatabaseInitializer>.Instance).Initialize().Success);
        _factory = new AppDbContextFactory(db);
        _auth = new AuthenticationService(_factory, new PlainHasher(), _clock, new Guard(_factory, _clock));
        Assert.True(_auth.CreateFirstAdministratorAsync("ada.admin", "Ada Admin", TemporaryPassword).GetAwaiter().GetResult().Succeeded);
        using var ctx = _factory.Create();
        var admin = ctx.Users.Single();
        admin.MustChangePassword = true;
        ctx.SaveChanges();
        _studentId = admin.Id;
        _session.SignIn(_auth.SignInAsync("ada.admin", TemporaryPassword).GetAwaiter().GetResult().User!);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private sealed class PlainHasher : IPasswordHasher
    {
        public string Hash(string password) => "plain$" + password;
        public PasswordVerification Verify(string password, string storedHash) =>
            storedHash == "plain$" + password ? PasswordVerification.Succeeded : PasswordVerification.Failed;
    }

    private ChangePasswordViewModel Model(string password, string? confirmation = null) =>
        new(_auth, _session) { NewPassword = password, Confirmation = confirmation ?? password };

    [Fact]
    public async Task The_dialog_follows_the_minimum_length_an_administrator_saved()
    {
        var settings = new SystemSettingsService(_factory, new Guard(_factory, _clock), _clock);
        var admin = new Actor(_studentId, new HashSet<Role> { Role.Administrator });
        Assert.True((await settings.UpdateAsync(admin, new SystemSettingsValues("", 12))).Succeeded);

        var model = new ChangePasswordViewModel(_auth, _session, settings) { NewPassword = "Short-2026b", Confirmation = "Short-2026b" };   // 11 characters, every other rule met
        Assert.Equal(8, model.MinimumLength);   // until it has asked
        await model.LoadAsync();

        Assert.Equal(12, model.MinimumLength);
        Assert.False(model.Rules.Single(r => r.Rule == PasswordProblem.TooShort).Met);
        Assert.False(model.CanSave);

        model.NewPassword = "Longer-2026bc";   // 13
        Assert.True(model.CanSave);
    }

    [Fact]
    public async Task Without_a_settings_service_or_a_saved_value_the_minimum_is_8()
    {
        var model = new ChangePasswordViewModel(_auth, _session);
        await model.LoadAsync();
        Assert.Equal(8, model.MinimumLength);
    }

    [Fact]
    public void The_session_starts_out_required_to_change()
    {
        Assert.True(_session.User!.MustChangePassword);
    }

    [Fact]
    public void An_empty_field_shows_every_rule_unmet_and_cannot_be_saved()
    {
        var model = Model("");

        Assert.False(model.CanSave);
        Assert.Equal(5, model.Rules.Count);
        Assert.All(model.Rules, r => Assert.False(r.Met));
    }

    [Fact]
    public void Rules_turn_met_one_by_one_as_the_password_improves()
    {
        var model = Model("Abcdefgh");   // long enough, upper, lower; no digit, no special

        var unmet = model.Rules.Where(r => !r.Met).Select(r => r.Rule).ToList();
        Assert.Equal([PasswordProblem.NoDigit, PasswordProblem.NoSpecialCharacter], unmet);
        Assert.False(model.CanSave);
    }

    [Fact]
    public void A_password_that_meets_every_rule_can_be_saved_even_before_the_confirmation_is_typed()
    {
        Assert.True(Model(NewPassword, confirmation: "").CanSave);
    }

    [Fact]
    public async Task A_different_confirmation_is_refused_without_asking_the_service()
    {
        var model = Model(NewPassword, "Second-2026X");

        var outcome = await model.SaveAsync();

        Assert.Equal(ChangePasswordOutcome.Mismatch, outcome);
        Assert.Equal(ChangePasswordViewModel.MismatchMessage, model.Message);
        Assert.True(_session.User!.MustChangePassword);
        Assert.True((await _auth.SignInAsync("ada.admin", TemporaryPassword)).Succeeded);   // password unchanged
    }

    [Fact]
    public async Task A_good_new_password_is_saved_the_session_stops_requiring_a_change_and_the_fields_are_cleared()
    {
        var model = Model(NewPassword);

        var outcome = await model.SaveAsync();

        Assert.Equal(ChangePasswordOutcome.Saved, outcome);
        Assert.False(_session.User!.MustChangePassword);
        Assert.NotNull(_session.Actor);   // still signed in
        Assert.Null(model.Message);
        Assert.Equal("", model.NewPassword);
        Assert.Equal("", model.Confirmation);
        Assert.True((await _auth.SignInAsync("ada.admin", NewPassword)).Succeeded);
    }

    [Fact]
    public async Task Choosing_the_temporary_password_again_is_refused_with_a_message_and_the_requirement_stays()
    {
        var model = Model(TemporaryPassword);

        var outcome = await model.SaveAsync();

        Assert.Equal(ChangePasswordOutcome.Refused, outcome);
        Assert.Equal(ChangePasswordViewModel.SameAsTemporaryMessage, model.Message);
        Assert.True(_session.User!.MustChangePassword);
        Assert.Equal("", model.NewPassword);
        Assert.Equal("", model.Confirmation);
    }

    [Fact]
    public async Task A_weak_password_is_refused_by_the_service_too_even_if_the_screen_let_it_through()
    {
        var model = Model("weak");

        var outcome = await model.SaveAsync();

        Assert.Equal(ChangePasswordOutcome.Refused, outcome);
        Assert.NotNull(model.Message);
        Assert.True(_session.User!.MustChangePassword);
    }

    [Fact]
    public async Task Nobody_signed_in_means_the_save_is_refused_and_nothing_changes()
    {
        var model = Model(NewPassword);
        _session.SignOut();

        var outcome = await model.SaveAsync();

        Assert.Equal(ChangePasswordOutcome.Refused, outcome);
        Assert.Null(_session.User);
        Assert.True((await _auth.SignInAsync("ada.admin", TemporaryPassword)).Succeeded);
    }
}
