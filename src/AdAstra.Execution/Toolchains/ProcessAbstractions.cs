namespace AdAstra.Execution.Toolchains;

/// <summary>What happened when a program was run. <see cref="Started"/> is false when Windows could not start it at all.</summary>
public sealed record ProcessResult(int ExitCode, string StdOut, string StdErr, bool TimedOut, bool Started)
{
    public static ProcessResult CouldNotStart { get; } = new(-1, "", "", TimedOut: false, Started: false);
}

/// <summary>Runs a program and captures its output. An interface so the detection logic can be tested without real compilers.</summary>
public interface IProcessRunner
{
    Task<ProcessResult> RunAsync(string file, IReadOnlyList<string> args, TimeSpan timeout, CancellationToken ct = default);
}

/// <summary>Finds a program by name on the PATH. An interface for the same reason.</summary>
public interface IExecutableLocator
{
    /// <summary>The full path of the first match, or null.</summary>
    string? Find(string name);
}
