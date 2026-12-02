using System.Text.RegularExpressions;
using AdAstra.Application;
using AdAstra.Application.Settings;
using AdAstra.Application.Toolchains;

namespace AdAstra.Execution.Toolchains;

/// <summary>
/// Finds the compiler or interpreter for each of the five languages (MASTER-PLAN §7.5): look on the PATH (or use the path the
/// user set in Settings), run it with its version flag, read the version number. Every failure comes back as a
/// <see cref="UserFacingProblem"/> with a fix; nothing here throws for a missing program.
/// </summary>
public sealed partial class ToolchainService(IExecutableLocator locator, IProcessRunner runner, AppSettings settings) : IToolchainService
{
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(10);

    /// <summary>One language: the programs to try in order, the flag that prints the version, and what to tell people.</summary>
    private sealed record Spec(string Id, string Display, string[] Candidates, string VersionFlag, string InstallHint, string Needs, int MinMajor = 0);

    private static readonly Spec[] Specs =
    [
        new("c", "C", ["gcc", "clang"], "--version", "Install GCC (for example MSYS2 / MinGW-w64) or LLVM Clang", "a C compiler (gcc or clang)"),
        new("cpp", "C++", ["g++", "clang++"], "--version", "Install GCC (for example MSYS2 / MinGW-w64) or LLVM Clang", "a C++ compiler (g++ or clang++)"),
        new("java", "Java", ["javac"], "-version", "Install a JDK (the Java Development Kit, not only the JRE), for example Eclipse Temurin", "the Java compiler (javac) and the Java runtime (java)"),
        new("python", "Python", ["python", "python3", "py"], "--version", "Install Python 3 from python.org (not the Microsoft Store shortcut)", "Python 3 (python, python3 or py)", MinMajor: 3),
        new("csharp", "C#", ["dotnet"], "--version", "Install the .NET SDK (the SDK, not only the runtime) from dotnet.microsoft.com/download", "the .NET SDK (dotnet)"),
    ];

    public async Task<IReadOnlyList<ToolchainStatus>> DetectAllAsync(CancellationToken ct = default)
        => await Task.WhenAll(Specs.Select(s => DetectAsync(s, ct)));          // in parallel; the order of Specs is kept

    private async Task<ToolchainStatus> DetectAsync(Spec spec, CancellationToken ct)
    {
        if (settings.ToolchainOverrides.TryGetValue(spec.Id, out var overridePath) && !string.IsNullOrWhiteSpace(overridePath))
            return await DetectOverrideAsync(spec, overridePath, ct);

        var timedOut = false;
        string? unusable = null;                                               // a program was found but did not behave like the tool
        foreach (var name in spec.Candidates)
        {
            var path = locator.Find(name);
            if (path is null) continue;
            var probe = await ProbeAsync(spec, path, ct);
            if (probe.TimedOut) { timedOut = true; continue; }
            if (probe.Version is null) { unusable ??= path; continue; }
            return await FinishAsync(spec, path, probe.Version, ct);
        }
        return NotFound(spec, timedOut, unusable);
    }

    private async Task<ToolchainStatus> DetectOverrideAsync(Spec spec, string path, CancellationToken ct)
    {
        var probe = await ProbeAsync(spec, path, ct);
        if (probe.Version is null)
            return new(spec.Id, spec.Display, false, null, null, new UserFacingProblem(
                $"{spec.Display} cannot be used.",
                probe.TimedOut
                    ? $"The program set in Settings for {spec.Display} ({path}) did not answer in time."
                    : $"The program set in Settings for {spec.Display} ({path}) cannot be started or is not {spec.Needs}.",
                "Correct or remove this tool's entry under ToolchainOverrides in settings.json, then restart Ad Astra. The Toolchains page shows the result. If you remove it, Ad Astra searches the PATH again."));
        return await FinishAsync(spec, path, probe.Version, ct);
    }

    /// <summary>Java needs its runtime as well as the compiler; everything else is complete once the main program answered.</summary>
    private async Task<ToolchainStatus> FinishAsync(Spec spec, string path, string version, CancellationToken ct)
    {
        if (spec.Id == "java")
        {
            var sibling = Path.Combine(Path.GetDirectoryName(path) ?? "", "java.exe");
            var java = locator.Find("java") ?? (File.Exists(sibling) ? sibling : null);
            var ok = java is not null && (await ProbeAsync(spec, java, ct)).Version is not null;
            if (!ok)
                return new(spec.Id, spec.Display, false, null, null, new UserFacingProblem(
                    "Java cannot be used.",
                    $"The Java compiler (javac) was found at {path}, but the Java runtime (java) was not found or did not answer.",
                    $"{spec.InstallHint}, and make sure its bin folder is on the PATH (or set its path under ToolchainOverrides in settings.json). Then restart Ad Astra."));
        }
        return new(spec.Id, spec.Display, true, path, version, null);
    }

    private async Task<(string? Version, bool TimedOut)> ProbeAsync(Spec spec, string path, CancellationToken ct)
    {
        var result = await runner.RunAsync(path, [spec.VersionFlag], ProbeTimeout, ct);
        if (result.TimedOut) return (null, true);
        if (!result.Started || result.ExitCode != 0) return (null, false);     // a Store stub or a broken install ends here
        var match = VersionPattern().Match(result.StdOut + "\n" + result.StdErr);
        if (!match.Success) return (null, false);
        var version = match.Value;
        if (spec.MinMajor > 0 && int.Parse(version.Split('.')[0]) < spec.MinMajor) return (null, false);   // Python 2
        return (version, false);
    }

    private static ToolchainStatus NotFound(Spec spec, bool timedOut, string? unusable)
    {
        var why = timedOut
            ? $"A program for {spec.Display} was found but did not answer within {ProbeTimeout.TotalSeconds:0} seconds."
            : unusable is not null
                ? $"A program was found at {unusable}, but it did not work as {spec.Needs} (it may be a shortcut, an old version, or a broken install)."
                : $"No {spec.Display} toolchain was found on this PC. Ad Astra needs {spec.Needs}.";
        return new(spec.Id, spec.Display, false, null, null, new UserFacingProblem(
            $"{spec.Display} programs cannot be run.",
            why,
            $"{spec.InstallHint}, and make sure its bin folder is on the PATH (or set its path under ToolchainOverrides in settings.json). Then restart Ad Astra."));
    }

    // First dotted number in the output: "gcc ... 13.2.0", "javac 21.0.2", "Python 3.12.1", "10.0.403".
    [GeneratedRegex(@"\d+(\.\d+)+")]
    private static partial Regex VersionPattern();
}
