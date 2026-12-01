namespace AdAstra.Application.Theming;

/// <summary>Hand-written half of the catalog; the generated half (ThemeCatalog.g.cs) holds <c>All</c> and the default id.</summary>
public static partial class ThemeCatalog
{
    public static ThemeInfo? Find(string? id) => All.FirstOrDefault(t => t.Id == id);

    public static ThemeInfo Default => All.First(t => t.Id == DefaultThemeId);
}
