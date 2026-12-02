using System.Text.Json;
using AdAstra.Application.Settings;

namespace AdAstra.Infrastructure.Settings;

/// <summary>
/// Keeps <see cref="AppSettings"/> in a JSON file (D-026). Saves are atomic: the new content is written to a temp
/// file and then moved over the old one, so a crash mid-save cannot leave a half-written settings file.
/// A file with broken content is renamed to settings.json.corrupt-&lt;time&gt; (never deleted) and the defaults are used. A file that is only locked is left alone.
/// </summary>
public sealed class JsonSettingsStore(string settingsFile) : ISettingsStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public SettingsLoadResult Load()
    {
        if (!File.Exists(settingsFile))
            return new SettingsLoadResult(new AppSettings(), null);
        string? text = null;
        Exception? unreadable = null;
        // A file held for a moment by antivirus, a backup tool or another copy of the app is not a broken file: ask a few times.
        for (var attempt = 1; attempt <= 3 && text is null; attempt++)
        {
            try { text = File.ReadAllText(settingsFile); unreadable = null; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                unreadable = ex;
                if (attempt < 3) Thread.Sleep(50);
            }
        }
        if (text is null)
            // Still locked: use the defaults for this run but leave the file exactly where it is (never rename a good file).
            return new SettingsLoadResult(new AppSettings(),
                $"The settings file {Path.GetFileName(settingsFile)} could not be opened ({unreadable!.GetType().Name}), so the default settings are used for now. " +
                "The file was not changed.");
        try
        {
            var settings = JsonSerializer.Deserialize<AppSettings>(text, Options);
            return new SettingsLoadResult(settings ?? new AppSettings(), null);
        }
        catch (JsonException ex)
        {
            var kept = $"{settingsFile}.corrupt-{DateTime.UtcNow:yyyyMMddHHmmssfff}";
            try { File.Move(settingsFile, kept); } catch (Exception moveEx) when (moveEx is IOException or UnauthorizedAccessException) { kept = settingsFile; }
            return new SettingsLoadResult(new AppSettings(),
                $"The settings file {Path.GetFileName(settingsFile)} could not be read ({ex.GetType().Name}), so the default settings are used. " +
                $"The original was kept as {Path.GetFileName(kept)}.");
        }
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(settingsFile))!);
        var temp = settingsFile + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(settings, Options));
        File.Move(temp, settingsFile, overwrite: true);
    }
}
