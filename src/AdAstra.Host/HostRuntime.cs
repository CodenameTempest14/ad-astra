using System.Net;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Logging;

namespace AdAstra.Host;

/// <summary>What <see cref="HostRuntime.StartAsync"/> did. Exactly one of Runtime and Problem is set.</summary>
/// <param name="Runtime">The running host (the caller disposes it at exit), or null when it could not start.</param>
/// <param name="Problem">A sentence for the log and the teacher: what failed and what to do. Never an exception text.</param>
public sealed record HostStartResult(HostRuntime? Runtime, string? Problem);

/// <summary>
/// The classroom host as one thing (P06-07, D-045): the HTTPS server for the lab PCs and the background work that grades
/// what they send (the grading worker), started together and stopped together. The server comes up first: with no door for
/// students, nothing is graded. A port someone else holds is a <see cref="HostStartResult.Problem"/>, never a crash: the
/// teacher's app still opens. Stopping closes the door, cancels the background work and waits for it only as long as the grace
/// period (a run in flight is cut short and its row goes back to Queued, P06-10), so a stuck run cannot keep the app open.
/// </summary>
public sealed class HostRuntime : IAsyncDisposable
{
    private readonly HostServer _server;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _background;
    private readonly TimeSpan _stopGrace;
    private readonly ILogger _log;
    private bool _disposed;

    private HostRuntime(HostServer server, Func<CancellationToken, Task> background, TimeSpan stopGrace, ILogger log)
    {
        _server = server;
        _stopGrace = stopGrace;
        _log = log;
        _background = Task.Run(async () =>
        {
            try { await background(_stop.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested) { /* asked to stop */ }
            catch (Exception ex) { log.LogError(ex, "The host's background work stopped with an error; students can still reach the host, but nothing is graded until Ad Astra restarts."); }
        });
    }

    /// <summary>The port actually listened on.</summary>
    public int Port => _server.Port;

    public static async Task<HostStartResult> StartAsync(X509Certificate2 certificate, IPAddress address, int port, HostServices services,
        Func<CancellationToken, Task> background, ILogger log, TimeSpan stopGrace, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(background);
        ArgumentNullException.ThrowIfNull(log);
        HostServer server;
        try
        {
            server = await HostServer.StartAsync(certificate, address, port, services, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or System.Net.Sockets.SocketException or InvalidOperationException)
        {
            log.LogError(ex, "The classroom host could not listen on port {Port}", port);
            return new HostStartResult(null,
                $"The classroom host could not start: port {port} is probably in use by another program. " +
                "Close that program, or choose another port in the settings file (HostPort), then restart Ad Astra.");
        }
        return new HostStartResult(new HostRuntime(server, background, stopGrace, log), null);
    }

    /// <summary>Closes the door, stops the background work and waits for it up to the grace period. Safe to call twice.</summary>
    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        await _server.DisposeAsync().ConfigureAwait(false);
        await _stop.CancelAsync().ConfigureAwait(false);
        try { await _background.WaitAsync(_stopGrace).ConfigureAwait(false); }
        catch (TimeoutException) { _log.LogWarning("The host's background work did not stop within {Grace}; exiting without it.", _stopGrace); }
        _stop.Dispose();
    }
}
