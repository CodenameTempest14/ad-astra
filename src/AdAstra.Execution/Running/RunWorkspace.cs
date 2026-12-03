namespace AdAstra.Execution.Running;

/// <summary>
/// The folder one run works in (P03-02). Every run gets a new, randomly named folder under the runs root, so two runs never
/// write into the same folder by accident. This is NOT isolation: every program runs as the same Windows user with no
/// file-access limit, so a program can list the runs root and read another run's files (SECURITY.md, Job Object: no
/// file or network limit). Dispose deletes it.
/// Cleanup policy: (1) delete in Dispose, retrying a few times because Windows can hold a file for a moment after a
/// process exits; (2) never throw from Dispose: a folder that cannot be deleted is left for (3) the start-up sweep,
/// which removes folders older than a minimum age (left behind by a crash or a power cut).
/// </summary>
public sealed class RunWorkspace : IDisposable
{
    private const int DeleteAttempts = 3;
    private readonly TimeSpan _retryDelay;
    private bool _disposed;

    private RunWorkspace(string folder, TimeSpan retryDelay)
    {
        Folder = folder;
        _retryDelay = retryDelay;
    }

    /// <summary>The full path of this run's folder.</summary>
    public string Folder { get; }

    /// <summary>True once Dispose has deleted the folder; false if it is still there (locked) or Dispose has not run.</summary>
    public bool CleanedUp { get; private set; }

    /// <summary>Creates a new empty folder under <paramref name="runsRoot"/> (the root is created if needed).</summary>
    /// <param name="retryDelay">Pause between delete attempts in Dispose; 100 ms by default, zero in tests.</param>
    public static RunWorkspace Create(string runsRoot, TimeSpan? retryDelay = null)
    {
        var folder = Path.Combine(Path.GetFullPath(runsRoot), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return new RunWorkspace(folder, retryDelay ?? TimeSpan.FromMilliseconds(100));
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        CleanedUp = TryDelete(Folder, DeleteAttempts, _retryDelay);
    }

    /// <summary>
    /// Deletes run folders older than <paramref name="minimumAge"/> (by last write time). Called once at start-up.
    /// The age limit keeps a folder that another Ad Astra window on this PC is using right now.
    /// Returns how many folders were removed; folders that cannot be removed are skipped (next start tries again).
    /// </summary>
    public static int SweepLeftovers(string runsRoot, TimeSpan minimumAge, TimeProvider clock)
    {
        if (!Directory.Exists(runsRoot)) return 0;
        var cutoff = clock.GetUtcNow().UtcDateTime - minimumAge;
        var removed = 0;
        foreach (var dir in Directory.EnumerateDirectories(runsRoot))
        {
            if (Directory.GetLastWriteTimeUtc(dir) > cutoff) continue;
            if (TryDelete(dir, attempts: 1, TimeSpan.Zero)) removed++;
        }
        return removed;
    }

    private static bool TryDelete(string folder, int attempts, TimeSpan delay)
    {
        for (var i = 1; ; i++)
        {
            try
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (i >= attempts) return false;
                if (delay > TimeSpan.Zero) Thread.Sleep(delay);
            }
        }
    }
}
