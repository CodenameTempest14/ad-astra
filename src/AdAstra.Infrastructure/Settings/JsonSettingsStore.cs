using System.Text.Json;
using AdAstra.Application.Settings;

namespace AdAstra.Infrastructure.Settings;

/// <summary>
/// Keeps <see cref="AppSettings"/> in a JSON file (D-026). Saves are atomic: the new content is written to a temp
/// file and then moved over the old one, so a crash mid-save cannot leave a half-written settings file.
/// A file that cannot be read is renamed to settings.json.corrupt-&lt;time&gt; (never deleted) and the defaults are used.
/// </summary>
public sealed class JsonSettingsStore(string settingsFile) : ISettingsStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public SettingsLoadResult Load()
    {
        if (!File.Exists(settingsFile))
            return new SettingsLoadResult(new AppSettings(), null);
        try
        {
            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(settingsFile), Options);
            return new SettingsLoadResult(settings ?? new AppSettings(), null);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            var kept = $"{settingsFile}.corrupt-{DateTime.UtcNow:yyyyMMddHHmmssfff}";
            try { File.Move(settingsFile, kept); } catch (IOException) { kept = settingsFile; }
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
