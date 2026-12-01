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
}
