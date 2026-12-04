namespace AdAstra.UI.Components.Shell;

/// <summary>Who is using the shell: the sidebar rows follow the highest role the account holds (<see cref="NavCatalog.RoleFor"/>).
/// Students never use this shell (they get their own app, D-008), so a student-only account falls back to <see cref="Teacher"/> rows.
/// More Administrator rows arrive with the other P4 admin screens.</summary>
public enum ShellRole
{
    Teacher,
    Administrator,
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

    /// <summary>Administrators see every teacher row plus the account screen (owner decision s47: just Accounts for now; Backup and restore added s50).</summary>
    private static readonly NavEntry[] AdministratorRows =
    [
        .. TeacherRows,
        new("Administration", "Accounts", "users", "accounts"),
        new("Administration", "Academic structure", "school", "academic"),
        new("Administration", "Backup and restore", "database", "backup"),
        new("Administration", "Settings", "settings", "settings"),
    ];

    /// <summary>Pages that have no sidebar row but still need a breadcrumb (section + title). Never highlighted in the sidebar.</summary>
    private static readonly NavEntry[] HiddenPages =
    [
        new("System", "Toolchains", "", "toolchains"),
        new("Administration", "Import a class list", "", "import"),   // P04-UI-06: reached from Academic structure → Sections (s56)
    ];

    /// <summary>The rows a role sees, in display order.</summary>
    public static IReadOnlyList<NavEntry> For(ShellRole role) => role switch
    {
        ShellRole.Teacher => TeacherRows,
        ShellRole.Administrator => AdministratorRows,
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, "No rows are defined for this role."),
    };

    /// <summary>The shell a set of account roles gets: Administrator when the account holds that role, otherwise Teacher.</summary>
    public static ShellRole RoleFor(IReadOnlySet<AdAstra.Domain.Role> roles) =>
        roles.Contains(AdAstra.Domain.Role.Administrator) ? ShellRole.Administrator : ShellRole.Teacher;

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
