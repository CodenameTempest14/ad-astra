namespace AdAstra.Application.Accounts;

/// <summary>
/// P04-UI-02c: where the app sends a person, decided from three facts: the page they asked for, whether the database holds
/// no account at all, and whether somebody is signed in. A pure rule (no database, no navigation) so every branch is a test;
/// the UI's <c>SessionGate</c> asks the facts and carries out the answer.
/// </summary>
public static class StartupGate
{
    public const string FirstRunPath = "/first-run";
    public const string LoginPath = "/login";
    public const string HomePath = "/";

    /// <summary>
    /// The path to go to instead, or null when the page may be shown. <paramref name="path"/> is relative to the app's base
    /// address (<c>NavigationManager.ToBaseRelativePath</c>); query, hash, case and slashes at the ends are ignored.
    /// </summary>
    public static string? RedirectFor(string path, bool needsFirstAdministrator, bool signedIn)
    {
        var page = Normalise(path);

        // Specimens (the UI-GATE) and the developer pages are not part of the signed-in product; the gate leaves them alone.
        if (IsOpen(page)) return null;

        if (needsFirstAdministrator) return page == "first-run" ? null : FirstRunPath;
        if (!signedIn) return page == "login" ? null : LoginPath;
        return page is "login" or "first-run" ? HomePath : null;
    }

    private static bool IsOpen(string page) =>
        page.StartsWith("visual/", StringComparison.Ordinal) || page.StartsWith("dev/", StringComparison.Ordinal);

    private static string Normalise(string? path)
    {
        var page = path ?? "";
        var end = page.IndexOfAny(['?', '#']);
        if (end >= 0) page = page[..end];
        return page.Trim('/').ToLowerInvariant();
    }
}
