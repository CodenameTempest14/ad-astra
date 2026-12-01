namespace AdAstra.Application.Theming;

/// <summary>One selectable theme. The list is generated from design/themes/themes.json (tools/build-themes.mjs).</summary>
/// <param name="Id">Value of <c>data-theme</c> on the page and of <c>AppSettings.ThemeId</c>.</param>
/// <param name="Label">Name shown in the theme switcher.</param>
/// <param name="Base">"dark" or "light": decides Tabler's <c>data-bs-theme</c> and the browser colour scheme.</param>
/// <param name="MonacoTheme">The built-in Monaco theme that goes with this theme (P02-13).</param>
public sealed record ThemeInfo(string Id, string Label, string Base, string MonacoTheme);
