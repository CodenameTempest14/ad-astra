namespace AdAstra.Application.Network;

/// <summary>How the lab PC's link to the host stands (P06-14; P06-UI-02 shows it).</summary>
public enum HostLinkStatus
{
    /// <summary>The host answered the last call.</summary>
    Online,

    /// <summary>The host did not answer; the link pings it again with growing pauses (<see cref="HostLink.RetryDelay"/>).</summary>
    Reconnecting,

    /// <summary>Something answered with another certificate (D-046). Never retried silently: the student checks address and code.</summary>
    WrongHost,
}

/// <summary>
/// The lab PC's watch on its link to the host (P06-14, D-048). Every call's outcome is reported to <see cref="Observe"/>:
/// <list type="bullet">
/// <item>No answer (<see cref="HostCallError.Unreachable"/>) while online: the status goes to Reconnecting and the link pings
/// the host after 2 s, then 4, 8, 16 and every 30 s (<see cref="RetryDelay"/>); one retry loop at a time.</item>
/// <item>An answer of any kind (a value, a refusal, signed out): the host is there. From Reconnecting or WrongHost the status
/// goes back to Online, the pings stop, and the "back online" work runs once (the lab PC sends its queued submissions). After
/// WrongHost an answer can only come from the right host, because the client is pinned (D-046).</item>
/// <item>The wrong host: status WrongHost and no more pings (never retried silently).</item>
/// </list>
/// The link sends nothing but pings itself; it never touches the token or the queue.
/// </summary>
public sealed class HostLink(IHostClient client, TimeProvider clock, Func<CancellationToken, Task>? whenBackOnline = null) : IDisposable
{
    public static readonly TimeSpan FirstRetry = TimeSpan.FromSeconds(2);
    public static readonly TimeSpan LongestRetry = TimeSpan.FromSeconds(30);

    private readonly Lock _lock = new();
    private readonly CancellationTokenSource _life = new();
    private CancellationTokenSource? _retry;   // the running retry loop's own stop; null when none runs
    private bool _disposed;

    public HostLinkStatus Status { get; private set; } = HostLinkStatus.Online;

    /// <summary>Raised after every status change, with the new status (on the thread that saw the change).</summary>
    public event Action<HostLinkStatus>? StatusChanged;

    /// <summary>The last exception the "back online" work threw, or null; the link stays online either way.</summary>
    public Exception? LastBackOnlineError { get; private set; }

    /// <summary>The background work now running (retry loop or "back online" work), or a completed task.</summary>
    public Task Background { get; private set; } = Task.CompletedTask;

    /// <summary>The pause before ping number <paramref name="attempt"/> (from 1): 2 s, doubling, at most 30 s.</summary>
    public static TimeSpan RetryDelay(int attempt)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(attempt, 1);
        var doublings = Math.Min(attempt - 1, 5);   // 2 s × 2^5 = 64 s is past the cap already
        var delay = FirstRetry * (1 << doublings);
        return delay < LongestRetry ? delay : LongestRetry;
    }

    /// <summary>Reports how a call to the host ended: null for an answer, else its <see cref="HostCallError"/>.</summary>
    public void Observe(HostCallError? outcome)
    {
        switch (outcome)
        {
            case HostCallError.Unreachable:
                StartReconnecting();
                break;
            case HostCallError.WrongHost:
                Change(HostLinkStatus.WrongHost, stopLoop: true);
                break;
            default:   // a value, a refusal or signed out: the host answered
                if (Change(HostLinkStatus.Online, stopLoop: true))
                    lock (_lock) Background = RunBackOnlineAsync();
                break;
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            _retry = null;
        }
        _life.Cancel();   // not disposed: back-online work still running may read its token (a CTS without a timer holds nothing)
    }

    private void StartReconnecting()
    {
        lock (_lock)
        {
            if (_disposed || Status == HostLinkStatus.Reconnecting) return;   // one loop at a time
            Status = HostLinkStatus.Reconnecting;
            var stop = CancellationTokenSource.CreateLinkedTokenSource(_life.Token);
            _retry = stop;
            Background = RetryLoopAsync(stop);
        }
        StatusChanged?.Invoke(HostLinkStatus.Reconnecting);
    }

    /// <summary>Sets <paramref name="status"/>; false (and nothing changed) when disposed, already there, or <paramref name="loop"/> is no longer the running loop.</summary>
    private bool Change(HostLinkStatus status, bool stopLoop, CancellationTokenSource? loop = null)
    {
        CancellationTokenSource? stopping;
        lock (_lock)
        {
            if (_disposed || Status == status) return false;
            if (loop is not null && !ReferenceEquals(loop, _retry)) return false;   // a loop that was already replaced or stopped
            Status = status;
            stopping = stopLoop ? _retry : null;
            if (stopLoop) _retry = null;
        }
        try
        {
            stopping?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // the loop ended and disposed its stop at the same moment: nothing left to stop
        }
        StatusChanged?.Invoke(status);
        return true;
    }

    private async Task RetryLoopAsync(CancellationTokenSource stop)
    {
        var token = stop.Token;
        try
        {
            for (var attempt = 1; ; attempt++)
            {
                await Task.Delay(RetryDelay(attempt), clock, token);
                var ping = await client.PingAsync(token);
                if (ping.Error == HostCallError.Unreachable) continue;
                if (ping.Error == HostCallError.WrongHost)
                {
                    Change(HostLinkStatus.WrongHost, stopLoop: true, loop: stop);
                    return;
                }
                if (Change(HostLinkStatus.Online, stopLoop: true, loop: stop))
                    await RunBackOnlineAsync();
                return;
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // stopped: an answer arrived, the wrong host, or Dispose
        }
        finally
        {
            stop.Dispose();
        }
    }

    private async Task RunBackOnlineAsync()
    {
        if (whenBackOnline is null) return;
        try
        {
            await whenBackOnline(_life.Token);
        }
        catch (OperationCanceledException) when (_life.IsCancellationRequested)
        {
            // disposed while sending
        }
        catch (Exception e)
        {
            LastBackOnlineError = e;
        }
    }
}
