using AdAstra.Application.Accounts;
using AdAstra.Application.Data;
using AdAstra.Domain;
using AdAstra.Infrastructure.Database;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace AdAstra.IntegrationTests.Accounts;

/// <summary>
/// P04-UI-02b: what the first-run screen does (D-038), without the browser. Real SQLite on an EMPTY database. It must
/// (1) ask for every field and for the same password twice, (2) say which rule failed, (3) create exactly one
/// administrator and never a second one, (4) sign the new administrator in, (5) never keep a password. Placeholder names only.
/// </summary>
[Trait("Category", "Integration")]
public sealed class FirstRunViewModelTests : IDisposable
{
    private const string GoodPassword = "Start-2026a";
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "adastra-it-" + Guid.NewGuid().ToString("N"));
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 4, 8, 0, 0, TimeSpan.Zero));
    private readonly IAppDbContextFactory _factory;
    private readonly AuthenticationService _auth;
    private readonly CurrentSession _session = new();
    private readonly PlainHasher _hasher = new();

    public FirstRunViewModelTests()
    {
        var db = Path.Combine(_folder, "adastra.db");
        Assert.True(new DatabaseInitializer(db, NullLogger<DatabaseInitializer>.Instance).Initialize().Success);
        _factory = new AppDbContextFactory(db);
        _auth = new AuthenticationService(_factory, _hasher, _clock, new Guard(_factory, _clock));
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    /// <summary>Fast stand-in for PBKDF2. When <see cref="Gate"/> is set, Hash announces itself and waits (holds one creation open).</summary>
    private sealed class PlainHasher : IPasswordHasher
    {
        public ManualResetEventSlim? Gate;
        public readonly ManualResetEventSlim Entered = new(false);

        public string Hash(string password)
        {
            if (Gate is not null) { Entered.Set(); Gate.Wait(TimeSpan.FromSeconds(30)); }
            return "plain$" + password;
        }

        public PasswordVerification Verify(string password, string storedHash) =>
            storedHash == "plain$" + password ? PasswordVerification.Succeeded : PasswordVerification.Failed;
    }

    private FirstRunViewModel Model(string user = "ada.admin", string name = "Ada Admin", string password = GoodPassword, string? confirm = null) =>
        new(_auth, _session) { Username = user, DisplayName = name, Password = password, ConfirmPassword = confirm ?? password };

    private async Task<int> UserCountAsync()
    {
        using var db = _factory.Create();
        return await db.Users.CountAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task The_screen_is_needed_on_an_empty_database_and_not_after_an_administrator_exists()
    {
        var model = Model();
        Assert.True(await model.IsNeededAsync());

        Assert.Equal(FirstRunOutcome.Created, await model.SubmitAsync());

        Assert.False(await Model().IsNeededAsync());
    }

    [Fact]
    public async Task Good_input_creates_one_teacher_and_administrator_and_signs_them_in()
    {
        var model = Model();

        var outcome = await model.SubmitAsync();

        Assert.Equal(FirstRunOutcome.Created, outcome);
        Assert.Equal(1, await UserCountAsync());
        Assert.NotNull(_session.Actor);
        using var db = _factory.Create();
        var user = await db.Users.Include(u => u.Roles).SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal("ada.admin", user.Username);
        Assert.Equal("Ada Admin", user.DisplayName);
        Assert.Equivalent(new[] { Role.Teacher, Role.Administrator }, user.Roles.Select(r => r.Role));
        Assert.Null(model.Message);
    }

    [Fact]
    public async Task No_password_is_kept_after_creating_the_account()
    {
        var model = Model();
        await model.SubmitAsync();
        Assert.Equal("", model.Password);
        Assert.Equal("", model.ConfirmPassword);
    }

    [Theory]
    [InlineData("", "Ada Admin", GoodPassword)]
    [InlineData("ada.admin", "  ", GoodPassword)]
    [InlineData("ada.admin", "Ada Admin", "")]
    public async Task An_empty_field_asks_for_all_fields_and_creates_nothing(string user, string name, string password)
    {
        var model = Model(user, name, password);

        var outcome = await model.SubmitAsync();

        Assert.Equal(FirstRunOutcome.Invalid, outcome);
        Assert.Equal(FirstRunViewModel.MissingMessage, model.Message);
        Assert.Equal(0, await UserCountAsync());
        Assert.Null(_session.Actor);
    }

    [Fact]
    public async Task Two_different_passwords_create_nothing_clear_both_and_keep_the_names()
    {
        var model = Model(confirm: "Other-2026b");

        var outcome = await model.SubmitAsync();

        Assert.Equal(FirstRunOutcome.Invalid, outcome);
        Assert.Equal(FirstRunViewModel.MismatchMessage, model.Message);
        Assert.Equal(0, await UserCountAsync());
        Assert.Equal("", model.Password);
        Assert.Equal("", model.ConfirmPassword);
        Assert.Equal("ada.admin", model.Username);
        Assert.Equal("Ada Admin", model.DisplayName);
    }

    [Fact]
    public async Task A_username_with_spaces_is_refused_with_the_rule_in_the_message()
    {
        var model = Model(user: "ada admin");

        Assert.Equal(FirstRunOutcome.Invalid, await model.SubmitAsync());

        Assert.Equal(FirstRunViewModel.InvalidUsernameMessage, model.Message);
        Assert.Equal(0, await UserCountAsync());
    }

    [Fact]
    public async Task A_weak_password_names_every_unmet_rule_and_creates_nothing()
    {
        var model = Model(password: "abc");

        Assert.Equal(FirstRunOutcome.Invalid, await model.SubmitAsync());

        Assert.Equal(0, await UserCountAsync());
        Assert.Contains("8 characters", model.Message);
        Assert.Contains("uppercase", model.Message);
        Assert.Contains("digit", model.Message);
        Assert.Contains("special", model.Message);
        Assert.DoesNotContain("lowercase", model.Message);   // 'abc' already has one
        Assert.DoesNotContain("abc", model.Message);          // the password is never echoed
    }

    [Fact]
    public async Task When_an_account_already_exists_a_second_administrator_is_refused()
    {
        Assert.Equal(FirstRunOutcome.Created, await Model().SubmitAsync());
        _session.SignOut();
        var second = Model("eve.extra", "Eve Extra");

        var outcome = await second.SubmitAsync();

        Assert.Equal(FirstRunOutcome.NotAllowed, outcome);
        Assert.Equal(FirstRunViewModel.NotAllowedMessage, second.Message);
        Assert.Equal(1, await UserCountAsync());
        Assert.Null(_session.Actor);
    }

    [Fact]
    public async Task When_an_account_exists_the_answer_is_not_allowed_even_if_the_fields_are_also_wrong()
    {
        Assert.Equal(FirstRunOutcome.Created, await Model().SubmitAsync());
        _session.SignOut();
        var second = Model(user: "", name: "", password: "");

        Assert.Equal(FirstRunOutcome.NotAllowed, await second.SubmitAsync());

        Assert.Equal(FirstRunViewModel.NotAllowedMessage, second.Message);
    }

    [Fact]
    public async Task A_second_press_while_the_first_is_running_is_ignored()
    {
        _hasher.Gate = new ManualResetEventSlim(false);
        var model = Model();
        var first = Task.Run(model.SubmitAsync, TestContext.Current.CancellationToken);
        Assert.True(_hasher.Entered.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));

        var second = await model.SubmitAsync();
        _hasher.Gate.Set();
        var firstOutcome = await first;

        Assert.Equal(FirstRunOutcome.Busy, second);
        Assert.Equal(FirstRunOutcome.Created, firstOutcome);
        Assert.Equal(1, await UserCountAsync());
    }
}
