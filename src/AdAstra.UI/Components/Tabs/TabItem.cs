namespace AdAstra.UI.Components.Tabs;

/// <summary>One tab of <c>AppTabs</c>. <paramref name="Count"/> draws a small badge after the title; <paramref name="Icon"/> is an
/// <c>Icon</c> name drawn before it. A disabled tab stays visible but cannot be chosen.</summary>
public sealed record TabItem(string Key, string Title, int? Count = null, string? Icon = null, bool Disabled = false);
