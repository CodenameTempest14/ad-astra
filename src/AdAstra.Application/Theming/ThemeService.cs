using AdAstra.Application.Settings;

namespace AdAstra.Application.Theming;

/// <summary>
/// The selected theme (F-PLT-05, D-020). Reads the remembered choice at start and saves every change to the
/// settings file, so it is the same next time (per Windows user until accounts exist, Phase 4).
/// Registered as a singleton: the page, the theme switcher and the code editor all listen to <see cref="Changed"/>.
/// </summary>
public sealed class ThemeService
{
    private readonly ISettingsStore _store;

    public ThemeService(ISettingsStore store)
    {
        _store = store;
        // A saved id that no longer exists (a theme was removed, or the file was edited) must not break start-up.
        Current = ThemeCatalog.Find(store.Load().Settings.ThemeId) ?? ThemeCatalog.Default;
    }

    public ThemeInfo Current { get; private set; }

    /// <summary>Raised after the theme changed and was saved.</summary>
    public event Action<ThemeInfo>? Changed;

    public void Select(string themeId)
    {
        var theme = ThemeCatalog.Find(themeId) ?? throw new ArgumentException($"There is no theme called \"{themeId}\".", nameof(themeId));
        if (theme == Current) return;

        // Re-read so a toolchain path saved a moment ago is kept; only the theme id changes.
        _store.Save(_store.Load().Settings with { ThemeId = theme.Id });
        Current = theme;
        Changed?.Invoke(theme);
    }
}
