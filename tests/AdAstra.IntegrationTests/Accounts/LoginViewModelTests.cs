using AdAstra.Application.Accounts;
using AdAstra.Application.Data;
using AdAstra.Infrastructure.Database;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace AdAstra.IntegrationTests.Accounts;

/// <summary>
/// P04-UI-02: what the sign-in screen does, without the browser. Real SQLite and the real AuthenticationService; the
/// view-model must (1) never call the service with an empty field, (2) show one message for every failure (D-042) and
/// add the "ask your teacher" hint only after repeated failures, (3) clear the password after a failure but keep the
/// username, (4) set the ICurrentSession only on success. Placeholder names only.
/// </summary>
[Trait("Category", "Integration")]
public sealed class LoginViewModelTests : IDisposable
{
    private const string GoodPassword = "Start-2026a";
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "adastra-it-" + Guid.NewGuid().ToString("N"));
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 4, 8, 0, 0, TimeSpan.Zero));
    private readonly AuthenticationService _auth;
    private readonly CurrentSession _session = new();
    private readonly PlainHasher _hasher = new();

    public LoginViewModelTests()
    {
        var db = Path.Combine(_folder, "adastra.db");
        Assert.True(new DatabaseInitializer(db, NullLogger<DatabaseInitializer>.Instance).Initialize().Success);
        IAppDbContextFactory factory = new AppDbContextFactory(db);
        _auth = new AuthenticationService(factory, _hasher, _clock, new Guard(factory, _clock));
        Assert.True(_auth.CreateFirstAdministratorAsync("ada.admin", "Ada Admin", GoodPassword).GetAwaiter().GetResult().Succeeded);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    /// <summary>Fast stand-in for PBKDF2 (the real hasher has its own tests). Never used outside these tests.</summary>
    private sealed class PlainHasher : IPasswordHasher
    {
        /// <summary>When set, Verify announces itself on <see cref="Entered"/> and waits here (to hold one sign-in open).</summary>
        public ManualResetEventSlim? Gate;
        public readonly ManualResetEventSlim Entered = new(false);

        public string Hash(string password) => "plain$" + password;

        public PasswordVerification Verify(string password, string storedHash)
        {
            if (Gate is not null) { Entered.Set(); Gate.Wait(TimeSpan.FromSeconds(30)); }
            return storedHash == "plain$" + password ? PasswordVerification.Succeeded : PasswordVerification.Failed;
        }
    }

    private LoginViewModel Model(string user, string password) => new(_auth, _session) { Username = user, Password = password };

    [Fact]
    public async Task A_right_username_and_password_sign_in_and_set_the_session()
    {
        var model = Model("ada.admin", GoodPassword);

        var outcome = await model.SubmitAsync();

        Assert.Equal(LoginOutcome.SignedIn, outcome);
        Assert.NotNull(_session.Actor);
        Assert.False(model.ShowError);
        Assert.Equal("", model.Password);   // never kept after use
    }

    [Fact]
    public async Task A_wrong_password_shows_the_one_message_keeps_the_username_clears_the_password_and_leaves_nobody_signed_in()
    {
        var model = Model("ada.admin", "wrong");

        var outcome = await model.SubmitAsync();

        Assert.Equal(LoginOutcome.Failed, outcome);
        Assert.Null(_session.Actor);
        Assert.True(model.ShowError);
        Assert.Equal(LoginViewModel.FailureMessage, model.Message);
        Assert.Equal("ada.admin", model.Username);
        Assert.Equal("", model.Password);
    }

    [Fact]
    public async Task An_unknown_username_gets_exactly_the_same_message_as_a_wrong_password()
    {
        var wrong = Model("ada.admin", "wrong");
        var unknown = Model("nobody.here", "wrong");

        await wrong.SubmitAsync();
        await unknown.SubmitAsync();

        Assert.Equal(wrong.Message, unknown.Message);
        Assert.Equal(wrong.ShowAskTeacherHint, unknown.ShowAskTeacherHint);
    }

    [Theory]
    [InlineData("", "x")]
    [InlineData("ada.admin", "")]
    [InlineData("   ", "x")]
    public async Task A_missing_field_asks_for_it_without_asking_the_service_or_counting_a_failure(string user, string password)
    {
        var model = Model(user, password);

        var outcome = await model.SubmitAsync();

        Assert.Equal(LoginOutcome.MissingInput, outcome);
        Assert.Equal(LoginViewModel.MissingMessage, model.Message);
        Assert.Equal(0, model.ConsecutiveFailures);
        Assert.Null(_session.Actor);
    }

    [Fact]
    public async Task The_ask_your_teacher_hint_appears_from_the_third_failure_in_a_row_and_a_success_resets_it()
    {
        var model = Model("ada.admin", "wrong");
        await model.SubmitAsync();
        Assert.False(model.ShowAskTeacherHint);
        model.Password = "wrong"; await model.SubmitAsync();
        Assert.False(model.ShowAskTeacherHint);
        model.Password = "wrong"; await model.SubmitAsync();
        Assert.True(model.ShowAskTeacherHint);

        model.Password = GoodPassword;
        Assert.Equal(LoginOutcome.SignedIn, await model.SubmitAsync());

        Assert.Equal(0, model.ConsecutiveFailures);
        Assert.False(model.ShowAskTeacherHint);
    }

    [Fact]
    public async Task A_locked_account_looks_exactly_like_a_wrong_password_even_with_the_right_password()
    {
        var model = Model("ada.admin", "wrong");
        for (var i = 0; i < AuthenticationService.MaxFailedSignIns; i++) { model.Password = "wrong"; await model.SubmitAsync(); }

        model.Password = GoodPassword;
        var outcome = await model.SubmitAsync();

        Assert.Equal(LoginOutcome.Failed, outcome);
        Assert.Equal(LoginViewModel.FailureMessage, model.Message);
        Assert.True(model.ShowAskTeacherHint);
        Assert.Null(_session.Actor);
    }

    [Fact]
    public async Task A_second_submit_while_one_is_running_is_ignored()
    {
        var model = Model("ada.admin", GoodPassword);
        _hasher.Gate = new ManualResetEventSlim(false);

        var first = Task.Run(model.SubmitAsync, TestContext.Current.CancellationToken);
        Assert.True(_hasher.Entered.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken), "the first sign-in never reached the hasher");
        var second = await model.SubmitAsync();   // the first one is still open here
        _hasher.Gate.Set();

        Assert.Equal(LoginOutcome.Busy, second);
        Assert.Equal(LoginOutcome.SignedIn, await first);
    }

    [Fact]
    public async Task A_forced_password_change_is_reported_so_the_screen_can_open_the_change_dialog()
    {
        // Stand-in: the account list does not exist yet, so flip the flag straight in the database.
        var db = Path.Combine(_folder, "adastra.db");
        using (var conn = new SqliteConnection($"Data Source={db}"))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE Users SET MustChangePassword = 1";
            cmd.ExecuteNonQuery();
        }
        var model = Model("ada.admin", GoodPassword);

        Assert.Equal(LoginOutcome.SignedInMustChangePassword, await model.SubmitAsync());
        Assert.NotNull(_session.Actor);
    }
}
