namespace AdAstra.Application.Settings;

/// <summary>Result of reading the settings: always usable settings, plus a plain-language problem if something was wrong.</summary>
/// <param name="Settings">The settings to use (the defaults when the file is missing or unreadable).</param>
/// <param name="Problem">Null when all is well; otherwise what went wrong, ready to show or log.</param>
public sealed record SettingsLoadResult(AppSettings Settings, string? Problem);

/// <summary>Where settings are kept. The app depends on this interface; the file format lives in Infrastructure.</summary>
public interface ISettingsStore
{
    SettingsLoadResult Load();
    void Save(AppSettings settings);
}
