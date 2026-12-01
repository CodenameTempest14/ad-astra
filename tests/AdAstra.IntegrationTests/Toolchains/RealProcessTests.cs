using AdAstra.Application.Settings;
using AdAstra.Execution.Toolchains;
using Xunit;

namespace AdAstra.IntegrationTests.Toolchains;

/// <summary>The real PATH search and the real process runner on this PC (P02-06). The dev machine has the .NET SDK, so C# must be found.</summary>
[Trait("Category", "Integration")]
public class RealProcessTests
{
    [Fact]
    public async Task The_runner_captures_output_and_exit_code_of_a_real_program()
    {
        var dotnet = new PathExecutableLocator().Find("dotnet");
        Assert.NotNull(dotnet);

        var result = await new SystemProcessRunner().RunAsync(dotnet, ["--version"], TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.True(result.Started);
        Assert.Equal(0, result.ExitCode);
        Assert.Matches(@"^\d+\.\d+\.\d+", result.StdOut.Trim());
    }

    [Fact]
    public async Task The_runner_stops_a_program_that_runs_too_long()
    {
        var powershell = new PathExecutableLocator().Find("powershell");
        Assert.NotNull(powershell);

        var result = await new SystemProcessRunner().RunAsync(powershell, ["-NoProfile", "-Command", "Start-Sleep -Seconds 20"], TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken);

        Assert.True(result.TimedOut);
    }

    [Fact]
    public async Task The_runner_reports_a_program_that_cannot_start()
    {
        var result = await new SystemProcessRunner().RunAsync(@"C:\definitely\not\here.exe", ["--version"], TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        Assert.False(result.Started);
    }

    [Fact]
    public async Task The_real_service_finds_csharp_on_this_machine()
    {
        var all = await new ToolchainService(new PathExecutableLocator(), new SystemProcessRunner(), new AppSettings()).DetectAllAsync(TestContext.Current.CancellationToken);

        var csharp = Assert.Single(all, s => s.Language == "csharp");
        Assert.True(csharp.Found, csharp.Problem?.Why);
        Assert.False(string.IsNullOrEmpty(csharp.Version));
    }
}
