using System.ComponentModel;
using System.Diagnostics;

namespace AdAstra.Execution.Toolchains;

/// <summary>
/// Runs a real program for toolchain probing (`gcc --version`). Standard input is closed at once so nothing waits for typing,
/// and a program that runs past the timeout is killed together with its child processes.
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
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { /* already gone */ }
                return new ProcessResult(-1, "", "", TimedOut: true, Started: true);
            }
            return new ProcessResult(process.ExitCode, await stdout, await stderr, TimedOut: false, Started: true);
        }
    }
}
