using AdAstra.Application.Accounts;
using AdAstra.Application.Data;
using AdAstra.Application.Settings;

namespace AdAstra.Application.Theming;

/// <summary>
/// The selected theme (F-PLT-05, D-020). Two places remember it:
/// <list type="bullet">
/// <item><b>The account</b> (<c>Users.ThemeId</c>, P04-09): once someone is signed in, their choice is saved on their row and
/// applied at every sign-in, so it follows the person to any computer. Signing out goes back to the device default.</item>
/// <item><b>The settings file</b> (per Windows user): the <i>device default</i>, shown before anyone signs in (the login page)
/// and to accounts that never chose. Only a choice made with nobody signed in changes it, so one person's pick never
/// becomes the next person's starting theme.</item>
/// </list>
/// Registered as a singleton: the page, the theme switcher and the code editor all listen to <see cref="Changed"/>.
/// <paramref name="session"/> and <paramref name="factory"/> are optional so the service still works without accounts
/// (the unit tests, and a start-up before the database is ready).
/// </summary>
public sealed class ThemeService
{
    private readonly ISettingsStore _store;
    private readonly ICurrentSession? _session;
    private readonly IAppDbContextFactory? _factory;

    public ThemeService(ISettingsStore store, ICurrentSession? session = null, IAppDbContextFactory? factory = null)
    {
        _store = store;
        _session = session;
        _factory = factory;
        Current = Resolve();
        if (_session is not null) _session.Changed += OnSessionChanged;
    }

    public ThemeInfo Current { get; private set; }

    /// <summary>Raised after the theme changed and was saved.</summary>
    public event Action<ThemeInfo>? Changed;

    public void Select(string themeId)
    {
        var theme = ThemeCatalog.Find(themeId) ?? throw new ArgumentException($"There is no theme called \"{themeId}\".", nameof(themeId));

        if (_session?.Actor is { } actor && _factory is not null)
        {
            // Always written, even when it equals what is shown: an account that never chose has no stored value yet.
            using var db = _factory.Create();
            var user = db.Users.SingleOrDefault(u => u.Id == actor.UserId);
            if (user is not null && user.ThemeId != theme.Id)
            {
                user.ThemeId = theme.Id;
                db.SaveChanges();
            }
        }
        else
        {
            if (theme == Current) return;
            // Re-read so a toolchain path saved a moment ago is kept; only the theme id changes.
            _store.Save(_store.Load().Settings with { ThemeId = theme.Id });
        }

        Apply(theme);
    }

    private void OnSessionChanged() => Apply(Resolve());

    private void Apply(ThemeInfo theme)
    {
        if (theme == Current) return;
        Current = theme;
        Changed?.Invoke(theme);
    }

    /// <summary>The account's theme if someone is signed in and chose one, else the device default, else the built-in default.</summary>
    private ThemeInfo Resolve()
    {
        // A saved id that no longer exists (a theme was removed, or the file was edited) must not break start-up or sign-in.
        var deviceDefault = ThemeCatalog.Find(_store.Load().Settings.ThemeId) ?? ThemeCatalog.Default;
        if (_session?.Actor is not { } actor || _factory is null) return deviceDefault;

        try
        {
            using var db = _factory.Create();
            var saved = db.Users.Where(u => u.Id == actor.UserId).Select(u => u.ThemeId).SingleOrDefault();
            return ThemeCatalog.Find(saved) ?? deviceDefault;
        }
        catch (Exception)
        {
            // A theme is never worth failing a sign-in for.
            return deviceDefault;
        }
    }
}
