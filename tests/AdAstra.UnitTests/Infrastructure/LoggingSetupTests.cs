using AdAstra.Infrastructure.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace AdAstra.UnitTests.Infrastructure;

[Trait("Category", "Fast")]
public sealed class LoggingSetupTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "adastra-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true); }

    [Fact]
    public void Log_calls_end_up_as_one_json_line_per_event_in_the_log_folder()
    {
        var services = new ServiceCollection();
        services.AddAdAstraLogging(_folder);
        using (var provider = services.BuildServiceProvider())
        {
            var logger = provider.GetRequiredService<ILogger<LoggingSetupTests>>();
            logger.LogInformation("Started with {Count} projects", 7);
            logger.LogWarning("Toolchain {Language} not found", "java");
        }   // disposing the provider flushes and closes the file

        var file = Assert.Single(Directory.GetFiles(_folder, "adastra-*.log"));
        var lines = File.ReadAllLines(file);
        Assert.Equal(2, lines.Length);
        Assert.Contains("Started with 7 projects", lines[0]);
        Assert.Contains("\"@l\":\"Warning\"", lines[1]);
        Assert.Contains("java", lines[1]);
    }

    [Fact]
    public void Debug_messages_are_not_written_at_the_default_level()
    {
        var services = new ServiceCollection();
        services.AddAdAstraLogging(_folder);
        using (var provider = services.BuildServiceProvider())
            provider.GetRequiredService<ILogger<LoggingSetupTests>>().LogDebug("too chatty");

        var files = Directory.Exists(_folder) ? Directory.GetFiles(_folder, "adastra-*.log") : [];
        Assert.All(files, f => Assert.DoesNotContain("too chatty", File.ReadAllText(f)));
    }
}
