using System.ComponentModel;
using System.Diagnostics;

namespace AdAstra.Execution.Toolchains;

/// <summary>
/// Runs a real program for toolchain probing (`gcc --version`). Standard input is closed at once so nothing waits for typing,
/// and a program that runs past the timeout, or whose caller cancels, is killed together with its child processes (a cancel
/// is then thrown on as OperationCanceledException).
/// NOT the way student code is run: that gets its own, stricter runner in Phase 3 (MASTER-PLAN §9, §10).
/// </summary>
public sealed class SystemProcessRunner : IProcessRunner
{
    public async Task<ProcessResult> RunAsync(string file, IReadOnlyList<string> args, TimeSpan timeout, CancellationToken ct = default)
    {
        var info = new ProcessStartInfo(file)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var a in args) info.ArgumentList.Add(a);

        Process process;
        try
        {
            process = Process.Start(info) ?? throw new InvalidOperationException("Process.Start returned null");
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            return ProcessResult.CouldNotStart;
        }

        using (process)
        {
            process.StandardInput.Close();
            var stdout = process.StandardOutput.ReadToEndAsync(ct);
            var stderr = process.StandardError.ReadToEndAsync(ct);
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(timeout);
            try
            {
                await process.WaitForExitAsync(limit.Token);
            }
            catch (OperationCanceledException)
            {
                // Timeout or the caller's cancel: either way the program must not be left running (Phase 2 review carry-over).
                try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { /* already gone */ }
                process.WaitForExit(TimeSpan.FromSeconds(5));   // Kill only asks Windows to end it; give it a moment to be gone
                if (ct.IsCancellationRequested) throw;          // the caller's cancel: callers expect the usual exception
                return new ProcessResult(-1, "", "", TimedOut: true, Started: true);
            }
            return new ProcessResult(process.ExitCode, await stdout, await stderr, TimedOut: false, Started: true);
        }
    }
}
