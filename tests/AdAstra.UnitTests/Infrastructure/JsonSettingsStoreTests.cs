using AdAstra.Application.Settings;
using AdAstra.Infrastructure.Settings;
using Xunit;

namespace AdAstra.UnitTests.Infrastructure;

[Trait("Category", "Fast")]
public sealed class JsonSettingsStoreTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "adastra-tests-" + Guid.NewGuid().ToString("N"));
    private string SettingsFile => Path.Combine(_folder, "settings.json");

    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true); }

    // Records compare a dictionary by reference, so two fresh AppSettings are never "equal"; compare the content.
    private static void AssertDefaults(AppSettings settings)
    {
        Assert.Equal("astra-dark", settings.ThemeId);
        Assert.Empty(settings.ToolchainOverrides);
    }

    [Fact]
    public void Missing_file_gives_the_defaults()
    {
        var result = new JsonSettingsStore(SettingsFile).Load();

        AssertDefaults(result.Settings);
        Assert.Null(result.Problem);
    }

    [Fact]
    public void Saved_settings_come_back_unchanged()
    {
        var store = new JsonSettingsStore(SettingsFile);
        var settings = new AppSettings
        {
            ThemeId = "high-contrast-light",
            ToolchainOverrides = new Dictionary<string, string> { ["python"] = @"C:\Tools\python.exe" },
        };

        store.Save(settings);
        var loaded = new JsonSettingsStore(SettingsFile).Load().Settings;

        Assert.Equal("high-contrast-light", loaded.ThemeId);
        Assert.Equal(@"C:\Tools\python.exe", loaded.ToolchainOverrides["python"]);
    }

    [Fact]
    public void Save_creates_the_folder_and_leaves_no_temp_file_behind()
    {
        new JsonSettingsStore(SettingsFile).Save(new AppSettings());

        Assert.True(File.Exists(SettingsFile));
        Assert.Equal([SettingsFile], Directory.GetFiles(_folder));
    }

    [Fact]
    public void Corrupt_file_gives_defaults_a_plain_problem_message_and_keeps_the_bad_file()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(SettingsFile, "{ this is not json");

        var result = new JsonSettingsStore(SettingsFile).Load();

        AssertDefaults(result.Settings);
        Assert.NotNull(result.Problem);
        Assert.Contains("settings.json", result.Problem);
        Assert.Single(Directory.GetFiles(_folder, "settings.json.corrupt-*"));
    }

    [Fact]
    public void A_file_that_is_locked_is_not_treated_as_corrupt_and_stays_where_it_is()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(SettingsFile, "{ \"ThemeId\": \"astra-light\" }");

        SettingsLoadResult result;
        using (new FileStream(SettingsFile, FileMode.Open, FileAccess.Write, FileShare.Delete))   // another program is writing it: reads fail, but a move would succeed
            result = new JsonSettingsStore(SettingsFile).Load();

        AssertDefaults(result.Settings);
        Assert.NotNull(result.Problem);
        Assert.Empty(Directory.GetFiles(_folder, "settings.json.corrupt-*"));
        Assert.Contains("astra-light", File.ReadAllText(SettingsFile));      // the good file was not moved away
    }
}
