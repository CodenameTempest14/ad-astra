using AdAstra.Application.Settings;
using AdAstra.Application.Theming;
using Xunit;

namespace AdAstra.UnitTests.Theming;

[Trait("Category", "Fast")]
public sealed class ThemeServiceTests
{
    /// <summary>In-memory store that records every save, so the tests need no files.</summary>
    private sealed class FakeStore(AppSettings start) : ISettingsStore
    {
        public AppSettings Current { get; private set; } = start;
        public int Saves { get; private set; }
        public SettingsLoadResult Load() => new(Current, null);
        public void Save(AppSettings settings) { Current = settings; Saves++; }
    }

    [Fact]
    public void Starts_on_the_saved_theme()
    {
        var service = new ThemeService(new FakeStore(new AppSettings { ThemeId = "high-contrast-light" }));

        Assert.Equal("high-contrast-light", service.Current.Id);
    }

    [Theory]
    [InlineData("no-such-theme")]
    [InlineData("")]
    public void Unknown_saved_theme_falls_back_to_the_default(string saved)
    {
        var service = new ThemeService(new FakeStore(new AppSettings { ThemeId = saved }));

        Assert.Equal(ThemeCatalog.DefaultThemeId, service.Current.Id);
    }

    [Fact]
    public void Choosing_a_theme_saves_it_and_keeps_the_other_settings()
    {
        var overrides = new Dictionary<string, string> { ["python"] = @"C:\Py\python.exe" };
        var store = new FakeStore(new AppSettings { ToolchainOverrides = overrides });
        var service = new ThemeService(store);

        service.Select("astra-light");

        Assert.Equal("astra-light", service.Current.Id);
        Assert.Equal("astra-light", store.Current.ThemeId);
        Assert.Same(overrides, store.Current.ToolchainOverrides);
    }

    [Fact]
    public void Choosing_a_theme_raises_Changed_once()
    {
        var service = new ThemeService(new FakeStore(new AppSettings()));
        var raised = new List<string>();
        service.Changed += theme => raised.Add(theme.Id);

        service.Select("high-contrast-dark");

        Assert.Equal(["high-contrast-dark"], raised);
    }

    [Fact]
    public void Choosing_the_current_theme_does_nothing()
    {
        var store = new FakeStore(new AppSettings());
        var service = new ThemeService(store);
        var raised = 0;
        service.Changed += _ => raised++;

        service.Select(service.Current.Id);

        Assert.Equal(0, raised);
        Assert.Equal(0, store.Saves);
    }

    [Fact]
    public void Choosing_an_unknown_theme_is_refused_and_changes_nothing()
    {
        var store = new FakeStore(new AppSettings());
        var service = new ThemeService(store);

        Assert.Throws<ArgumentException>(() => service.Select("neon-pink"));

        Assert.Equal(ThemeCatalog.DefaultThemeId, service.Current.Id);
        Assert.Equal(0, store.Saves);
    }

    [Fact]
    public void Catalog_lists_the_four_themes_with_the_default_first_and_a_Monaco_theme_each()
    {
        Assert.Equal(["astra-dark", "astra-light", "high-contrast-dark", "high-contrast-light"], ThemeCatalog.All.Select(t => t.Id));
        Assert.Equal(["vs-dark", "vs", "hc-black", "hc-light"], ThemeCatalog.All.Select(t => t.MonacoTheme));
        Assert.Equal("astra-dark", ThemeCatalog.DefaultThemeId);
    }
}
