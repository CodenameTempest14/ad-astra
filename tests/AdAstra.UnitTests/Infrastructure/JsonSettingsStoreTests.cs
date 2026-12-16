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
        Assert.Equal(AppRole.Host, settings.Role);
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

    // ---- Role (D-048): one executable, the teacher's PC hosts, a lab PC is a student client ---------------------

    [Fact]
    public void A_settings_file_from_before_the_role_existed_reads_as_Host_without_a_problem()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(SettingsFile, "{ \"ThemeId\": \"astra-light\", \"ToolchainOverrides\": {} }");   // every install so far is a teacher's PC

        var result = new JsonSettingsStore(SettingsFile).Load();

        Assert.Null(result.Problem);
        Assert.Equal(AppRole.Host, result.Settings.Role);
        Assert.Equal("astra-light", result.Settings.ThemeId);
    }

    [Fact]
    public void Student_role_is_saved_as_readable_text_and_comes_back()
    {
        new JsonSettingsStore(SettingsFile).Save(new AppSettings { Role = AppRole.Student });

        Assert.Contains("\"Role\": \"Student\"", File.ReadAllText(SettingsFile));   // a technician can read and set it by hand
        Assert.Equal(AppRole.Student, new JsonSettingsStore(SettingsFile).Load().Settings.Role);
    }

    [Fact]
    public void A_role_written_in_lower_case_is_still_read()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(SettingsFile, "{ \"Role\": \"student\" }");

        var result = new JsonSettingsStore(SettingsFile).Load();

        Assert.Null(result.Problem);
        Assert.Equal(AppRole.Student, result.Settings.Role);
    }

    [Theory]
    [InlineData("\"Teacher\"")]   // not a role
    [InlineData("1")]             // a number is not a role, even one that happens to match
    [InlineData("7")]             // an undefined number must never become a role
    public void An_unknown_role_is_a_broken_file_the_defaults_are_used_and_the_file_is_kept(string role)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(SettingsFile, "{ \"Role\": " + role + " }");

        var result = new JsonSettingsStore(SettingsFile).Load();

        Assert.NotNull(result.Problem);
        Assert.Equal(AppRole.Host, result.Settings.Role);
        Assert.Single(Directory.GetFiles(_folder, "settings.json.corrupt-*"));
    }

    // ---- HostPort (P06-07): the port the classroom host listens on --------------------------------------------

    [Fact]
    public void The_host_port_defaults_to_the_documented_one_and_an_old_file_without_it_is_fine()
    {
        Assert.Equal(AppSettings.DefaultHostPort, new AppSettings().HostPort);
        Directory.CreateDirectory(_folder);
        File.WriteAllText(SettingsFile, "{ \"ThemeId\": \"astra-light\" }");

        var result = new JsonSettingsStore(SettingsFile).Load();

        Assert.Null(result.Problem);
        Assert.Equal(AppSettings.DefaultHostPort, result.Settings.HostPort);
    }

    [Fact]
    public void A_chosen_host_port_is_saved_and_comes_back()
    {
        new JsonSettingsStore(SettingsFile).Save(new AppSettings { HostPort = 50123 });

        Assert.Equal(50123, new JsonSettingsStore(SettingsFile).Load().Settings.HostPort);
    }

    [Theory]
    [InlineData("1023")]      // below the registered range: needs no special rights today, but is another program's by habit
    [InlineData("0")]         // "any port" would give a different code-and-port pair at every start
    [InlineData("65536")]
    [InlineData("-5")]
    [InlineData("\"8443\"")]  // text is not a number
    public void A_host_port_outside_1024_to_65535_is_a_broken_file_the_defaults_are_used_and_the_file_is_kept(string port)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(SettingsFile, "{ \"HostPort\": " + port + " }");

        var result = new JsonSettingsStore(SettingsFile).Load();

        Assert.NotNull(result.Problem);
        Assert.Equal(AppSettings.DefaultHostPort, result.Settings.HostPort);
        Assert.Single(Directory.GetFiles(_folder, "settings.json.corrupt-*"));
    }

    [Theory]
    [InlineData("1024")]
    [InlineData("65535")]
    public void The_ends_of_the_allowed_host_port_range_are_accepted(string port)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(SettingsFile, "{ \"HostPort\": " + port + " }");

        var result = new JsonSettingsStore(SettingsFile).Load();

        Assert.Null(result.Problem);
        Assert.Equal(int.Parse(port), result.Settings.HostPort);
    }
}
