using AdAstra.Application.Accounts;
using AdAstra.Application.Data;
using AdAstra.Application.Settings;
using AdAstra.Application.Theming;
using AdAstra.Domain;
using AdAstra.Infrastructure.Database;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AdAstra.IntegrationTests.Accounts;

/// <summary>
/// P04-09 (F-PLT-05): the theme choice lives on the account (<c>Users.ThemeId</c>) once someone is signed in, so it follows
/// the person to any computer. <c>settings.json</c> stays the device default shown before sign-in (the login page) and
/// for accounts that never chose. Placeholder names only.
/// </summary>
[Trait("Category", "Integration")]
public sealed class AccountThemeTests : IDisposable
{
    private static readonly DateTime T0 = new(2026, 12, 4, 8, 0, 0, DateTimeKind.Utc);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "adastra-it-" + Guid.NewGuid().ToString("N"));
    private readonly IAppDbContextFactory _factory;
    private readonly FakeStore _store = new(new AppSettings { ThemeId = "astra-light" });
    private readonly CurrentSession _session = new();
    private readonly ThemeService _themes;

    private sealed class FakeStore(AppSettings start) : ISettingsStore
    {
        public AppSettings Current { get; private set; } = start;
        public int Saves { get; private set; }
        public SettingsLoadResult Load() => new(Current, null);
        public void Save(AppSettings settings) { Current = settings; Saves++; }
    }

    public AccountThemeTests()
    {
        var dbFile = Path.Combine(_folder, "adastra.db");
        var init = new DatabaseInitializer(dbFile, NullLogger<DatabaseInitializer>.Instance).Initialize();
        Assert.True(init.Success, init.Problem?.What);
        _factory = new AppDbContextFactory(dbFile);
        _themes = new ThemeService(_store, _session, _factory);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private SignedInUser AddUser(string username, string? themeId)
    {
        using var db = _factory.Create();
        var user = new User { Username = username, DisplayName = "Sample " + username, PasswordHash = "FAKE$x", CreatedUtc = T0, ThemeId = themeId };
        user.Roles.Add(new UserRole { Role = Role.Teacher });
        db.Users.Add(user);
        db.SaveChanges();
        return new SignedInUser(user.Id, user.Username, user.DisplayName, new HashSet<Role> { Role.Teacher }, MustChangePassword: false);
    }

    private string? SavedThemeOf(long userId)
    {
        using var db = _factory.Create();
        return db.Users.Single(u => u.Id == userId).ThemeId;
    }

    [Fact]
    public void Before_anyone_signs_in_the_device_default_is_used()
    {
        Assert.Equal("astra-light", _themes.Current.Id);
    }

    [Fact]
    public void Signing_in_applies_the_theme_saved_on_the_account_and_tells_listeners()
    {
        var raised = new List<string>();
        _themes.Changed += t => raised.Add(t.Id);

        _session.SignIn(AddUser("t.one", "high-contrast-dark"));

        Assert.Equal("high-contrast-dark", _themes.Current.Id);
        Assert.Equal(["high-contrast-dark"], raised);
    }

    [Fact]
    public void An_account_that_never_chose_gets_the_device_default()
    {
        _session.SignIn(AddUser("t.one", null));

        Assert.Equal("astra-light", _themes.Current.Id);
    }

    [Fact]
    public void A_theme_that_no_longer_exists_on_the_account_falls_back_to_the_default_without_failing()
    {
        _session.SignIn(AddUser("t.one", "removed-theme"));

        Assert.Equal("astra-light", _themes.Current.Id);
    }

    [Fact]
    public void Choosing_a_theme_while_signed_in_saves_it_on_the_account_and_leaves_the_device_default_alone()
    {
        var user = AddUser("t.one", null);
        _session.SignIn(user);

        _themes.Select("high-contrast-light");

        Assert.Equal("high-contrast-light", _themes.Current.Id);
        Assert.Equal("high-contrast-light", SavedThemeOf(user.UserId));
        Assert.Equal("astra-light", _store.Current.ThemeId);
        Assert.Equal(0, _store.Saves);
    }

    [Fact]
    public void Choosing_the_default_while_signed_in_still_saves_it_on_the_account()
    {
        var user = AddUser("t.one", null);
        _session.SignIn(user);

        _themes.Select("astra-light");   // same as what is shown now, but the account had no choice yet

        Assert.Equal("astra-light", SavedThemeOf(user.UserId));
    }

    [Fact]
    public void Each_person_gets_their_own_theme_and_never_the_previous_persons()
    {
        var first = AddUser("t.one", null);
        var second = AddUser("t.two", "astra-dark");
        _session.SignIn(first);
        _themes.Select("high-contrast-dark");
        _session.SignOut();

        _session.SignIn(second);

        Assert.Equal("astra-dark", _themes.Current.Id);
        Assert.Equal("astra-dark", SavedThemeOf(second.UserId));
        Assert.Equal("high-contrast-dark", SavedThemeOf(first.UserId));
    }

    [Fact]
    public void Signing_out_goes_back_to_the_device_default()
    {
        _session.SignIn(AddUser("t.one", "high-contrast-dark"));

        _session.SignOut();

        Assert.Equal("astra-light", _themes.Current.Id);
    }

    [Fact]
    public void Choosing_a_theme_with_nobody_signed_in_changes_the_device_default_only()
    {
        var user = AddUser("t.one", null);

        _themes.Select("astra-dark");

        Assert.Equal("astra-dark", _store.Current.ThemeId);
        Assert.Null(SavedThemeOf(user.UserId));
    }

    [Fact]
    public void Choosing_an_unknown_theme_while_signed_in_is_refused_and_the_account_is_unchanged()
    {
        var user = AddUser("t.one", "astra-dark");
        _session.SignIn(user);

        Assert.Throws<ArgumentException>(() => _themes.Select("neon-pink"));

        Assert.Equal("astra-dark", SavedThemeOf(user.UserId));
        Assert.Equal("astra-dark", _themes.Current.Id);
    }
}
