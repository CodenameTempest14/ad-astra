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
        => spec.Id == "java" ? await FinishJavaAsync(spec, path, version, ct) : new(spec.Id, spec.Display, true, path, version, null);

    /// <summary>
    /// The Java adapter runs <c>java.exe</c> from the same folder as <c>javac.exe</c>, so that is the runtime checked here:
    /// never another <c>java</c> found on the PATH (P02 review carry-over #7: another version or a JRE could make a broken
    /// JDK look complete). javac is first asked for its own JDK folder (<c>java.home</c>): Oracle's installer puts one
    /// launcher stub on the PATH as javapath\javac.exe and java.exe, and every start through it costs ~50 ms (s24). When
    /// both programs answer in that JDK's bin folder, that folder is used; otherwise the folder javac was found in.
    /// </summary>
    private async Task<ToolchainStatus> FinishJavaAsync(Spec spec, string javac, string version, CancellationToken ct)
    {
        var home = await JavaHomeAsync(javac, ct);
        if (home is not null)
        {
            var realJavac = Path.Combine(home, "bin", "javac.exe");
            var sameFile = string.Equals(Path.GetFullPath(realJavac), Path.GetFullPath(javac), StringComparison.OrdinalIgnoreCase);
            if (sameFile || (await ProbeAsync(spec, realJavac, ct)).Version is not null)
                if ((await ProbeAsync(spec, Path.Combine(home, "bin", "java.exe"), ct)).Version is not null)
                    return new(spec.Id, spec.Display, true, realJavac, version, null);
        }

        var sibling = Path.Combine(Path.GetDirectoryName(javac) ?? "", "java.exe");
        if ((await ProbeAsync(spec, sibling, ct)).Version is not null)
            return new(spec.Id, spec.Display, true, javac, version, null);

        return new(spec.Id, spec.Display, false, null, null, new UserFacingProblem(
            "Java cannot be used.",
            $"The Java compiler (javac) was found at {javac}, but the Java runtime (java.exe) in the same folder was not found or did not answer.",
            $"{spec.InstallHint}, and make sure its bin folder is on the PATH (or set its path under ToolchainOverrides in settings.json). Then restart Ad Astra."));
    }

    /// <summary>The JDK folder javac runs from, read from <c>javac -J-XshowSettings:properties -version</c>; null when it does not say.</summary>
    private async Task<string?> JavaHomeAsync(string javac, CancellationToken ct)
    {
        var result = await runner.RunAsync(javac, ["-J-XshowSettings:properties", "-version"], ProbeTimeout, ct);
        if (!result.Started || result.TimedOut || result.ExitCode != 0) return null;
        var match = JavaHomePattern().Match(result.StdErr + "\n" + result.StdOut);
        return match.Success ? match.Groups[1].Value.Trim() : null;
    }

    [GeneratedRegex(@"^\s*java\.home = (.+)$", RegexOptions.Multiline)]
    private static partial Regex JavaHomePattern();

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
