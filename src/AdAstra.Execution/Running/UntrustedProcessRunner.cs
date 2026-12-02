using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace AdAstra.Execution.Running;

// The runner for untrusted code: compilers and student programs (MASTER-PLAN §9, §10; P03-03).
// Named "Untrusted" (owner, s17; was "Sandboxed"): it is the one place untrusted code is started, with limits. It makes NO
// claim that the program is isolated; what is and is not isolated is decided by evidence in SECURITY.md (P03-15).
// Built in slices: P03-03 start/stdin/capture/exit code/duration; P03-04 adds the timeout and the Job Object tree kill;
// P03-05 the output cap; P03-06 cancellation.

/// <summary>How a process run ended, from the runner's point of view (the adapter turns this into an <c>ExecutionOutcome</c>).</summary>
public enum ProcessEnd
{
    /// <summary>The program ran and exited by itself; <see cref="ProcessRunResult.ExitCode"/> says how.</summary>
    Exited,
    /// <summary>Windows could not start the program (missing file, bad folder). An application problem, not the student's.</summary>
    CouldNotStart,
}

/// <summary>What to start. <paramref name="Arguments"/> is a list handed to Windows one by one: never a command line, never a shell.</summary>
public sealed record ProcessSpec(string FileName, IReadOnlyList<string> Arguments, string WorkingDirectory, string StandardInput);

/// <summary>What happened. <paramref name="ExitCode"/> is null when the program never ran to an exit of its own.</summary>
public sealed record ProcessRunResult(ProcessEnd End, int? ExitCode, string StdOut, string StdErr, TimeSpan Duration, string? StartError = null)
{
    public static ProcessRunResult NotStarted(string why) => new(ProcessEnd.CouldNotStart, null, "", "", TimeSpan.Zero, why);
}

public interface IUntrustedProcessRunner
{
    Task<ProcessRunResult> RunAsync(ProcessSpec spec);
}

public sealed class UntrustedProcessRunner : IUntrustedProcessRunner
{
    // UTF-8 both ways, without a byte-order mark. (.NET's Process also strips the BOM from stdin itself: in s17 swapping in
    // Encoding.UTF8 changed nothing in the tests. The explicit encoding documents the intent.)
    private static readonly Encoding Utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    public async Task<ProcessRunResult> RunAsync(ProcessSpec spec)
    {
        var info = new ProcessStartInfo(spec.FileName)
        {
            UseShellExecute = false,   // start the file directly; with true, Windows would go through the shell
            CreateNoWindow = true,
            WorkingDirectory = spec.WorkingDirectory,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = Utf8,
            StandardOutputEncoding = Utf8,
            StandardErrorEncoding = Utf8,
        };
        foreach (var a in spec.Arguments) info.ArgumentList.Add(a);   // .NET quotes each one so it arrives unchanged

        var process = new Process { StartInfo = info };
        try
        {
            process.Start();
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            process.Dispose();
            return ProcessRunResult.NotStarted(ex.Message);
        }

        using (process)
        {
            var clock = Stopwatch.StartNew();   // real elapsed time, not the app clock (visual-test mode freezes that one)
            // All three pipes at once. One after another can deadlock: the program blocks writing a full stdout pipe
            // while we block writing its stdin (pipe buffers are only a few KiB).
            var stdout = ReadAllAsync(process.StandardOutput);
            var stderr = ReadAllAsync(process.StandardError);
            var stdin = WriteInputAsync(process.StandardInput, spec.StandardInput);

            await process.WaitForExitAsync();
            clock.Stop();
            await stdin;
            return new ProcessRunResult(ProcessEnd.Exited, process.ExitCode, await stdout, await stderr, clock.Elapsed);
        }
    }

    /// <summary>Writes the input, then closes the pipe so a program reading "until end of input" finishes.</summary>
    private static async Task WriteInputAsync(StreamWriter stdin, string input)
    {
        try
        {
            await stdin.WriteAsync(input);
            await stdin.FlushAsync();
        }
        catch (IOException) { /* the program exited without reading all of it: normal, not an error */ }
        finally
        {
            try { stdin.Close(); } catch (IOException) { /* same: pipe already closed by the other end */ }
        }
    }

    /// <summary>Reads a stream to its end. One place, so the output cap (P03-05) is added here.</summary>
    private static async Task<string> ReadAllAsync(StreamReader reader)
    {
        var text = new StringBuilder();
        var buffer = new char[8192];
        int read;
        while ((read = await reader.ReadAsync(buffer)) > 0) text.Append(buffer, 0, read);
        return text.ToString();
    }
}
