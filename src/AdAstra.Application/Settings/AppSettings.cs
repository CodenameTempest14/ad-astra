namespace AdAstra.Application.Settings;

/// <summary>
/// What the user can change and the app remembers (F-PLT-05 theme, toolchain paths). Plain data with safe defaults:
/// a missing or broken settings file must never stop the app from starting.
/// </summary>
public sealed record AppSettings
{
    /// <summary>Id of the selected theme in design/themes/themes.json. Per Windows user until accounts exist (Phase 4).</summary>
    public string ThemeId { get; init; } = "astra-dark";

    /// <summary>
    /// Language id ("c", "cpp", "java", "python", "csharp") to a full path of its compiler or interpreter.
    /// Used instead of auto-detection when set, so a teacher can point Ad Astra at a non-standard install.
    /// </summary>
    public IReadOnlyDictionary<string, string> ToolchainOverrides { get; init; } = new Dictionary<string, string>();

    /// <summary>
    /// What this PC is in the classroom (D-048): the teacher's PC hosts (database, hidden tests, grading); a lab PC is a
    /// student client that keeps no database. A file without it reads as <see cref="AppRole.Host"/>: every install before
    /// Phase 6 is a teacher's PC.
    /// </summary>
    public AppRole Role { get; init; } = AppRole.Host;

    /// <summary>The port the classroom host listens on (P06-07). Lab PCs type it with the host's address.</summary>
    public const int DefaultHostPort = 47443;

    /// <summary>
    /// The TCP port of the host's HTTPS server. 1024 to 65535; a value outside it makes the settings file "broken"
    /// (kept aside, defaults used), because a silently changed port would leave every lab PC knocking on the wrong door.
    /// </summary>
    public int HostPort { get; init; } = DefaultHostPort;
}

/// <summary>The part one Ad Astra install plays in the classroom (D-048). Saved as text in settings.json.</summary>
public enum AppRole
{
    /// <summary>The teacher's PC: runs the host, owns the only database.</summary>
    Host,

    /// <summary>A lab PC: connects to the host, stores nothing permanent except encrypted drafts.</summary>
    Student,
}
