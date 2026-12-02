namespace AdAstra.UI.Components.Shell;

/// <summary>Who is using the shell. Until accounts exist (Phase 4) the shell runs as <see cref="Teacher"/>; the
/// Administrator rows arrive with the Admin Console, so this enum grows then.</summary>
public enum ShellRole
{
    Teacher,
}

/// <summary>One sidebar row: the section it sits under, its label, icon and route (relative to the app's base address).</summary>
public sealed record NavEntry(string Section, string Title, string IconName, string Href);

/// <summary>Which rows each role sees and which row belongs to a route. The shell layout uses it for the sidebar,
/// the active row and the top bar's breadcrumb, so all three always agree. The service layer, not this list, decides
/// what a role may actually do (hiding a row is not security).</summary>
public static class NavCatalog
{
    private static readonly NavEntry[] TeacherRows =
    [
        new("Teaching", "Dashboard", "home", ""),
        new("Teaching", "Assessments", "file-code", "assessments"),
        new("Teaching", "Question bank", "database", "question-bank"),
        new("Results", "Gradebook", "table", "gradebook"),
        new("Results", "Clarifications", "message-circle", "clarifications"),
    ];

    /// <summary>Pages that have no sidebar row but still need a breadcrumb (section + title). Never highlighted in the sidebar.</summary>
    private static readonly NavEntry[] HiddenPages =
    [
        new("System", "Toolchains", "", "toolchains"),
    ];

    /// <summary>The rows a role sees, in display order.</summary>
    public static IReadOnlyList<NavEntry> For(ShellRole role) => role switch
    {
        ShellRole.Teacher => TeacherRows,
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, "No rows are defined for this role."),
    };

    /// <summary>The row whose route equals <paramref name="relativePath"/> (leading/trailing slashes, query and fragment
    /// ignored, letter case ignored), or null when no row matches, so an unknown page highlights nothing.</summary>
    public static NavEntry? Find(IEnumerable<NavEntry> rows, string relativePath)
    {
        var path = Normalize(relativePath);
        return rows.FirstOrDefault(r => string.Equals(Normalize(r.Href), path, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Like <see cref="Find"/>, but also knows pages without a sidebar row (<c>HiddenPages</c>). Used for the breadcrumb;
    /// the sidebar highlights a row only when the returned entry is one of <paramref name="rows"/>.</summary>
    public static NavEntry? FindPage(IEnumerable<NavEntry> rows, string relativePath) =>
        Find(rows, relativePath) ?? Find(HiddenPages, relativePath);

    private static string Normalize(string path)
    {
        var end = path.IndexOfAny(['?', '#']);
        if (end >= 0) path = path[..end];
        return path.Trim('/');
    }
}
