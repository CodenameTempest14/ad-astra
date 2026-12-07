using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;

namespace AdAstra.Application.Backup;

/// <summary>
/// The rule behind the daily backup (P04-F04, F-ADM-10, PHASE_PLAN choice 7), without any timer, so it can be tested alone.
/// The history is the backup folder itself (no BackupRecords table, s59): the last backup is the newest UTC stamp in a
/// backup file name. Manual and scheduled backups both count; a <c>-before-restore</c> safety copy does not, because it
/// holds the data a restore replaced, not today's data.
/// </summary>
public static partial class BackupSchedule
{
    /// <summary>A backup is due this long after the last one.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromDays(1);

    /// <summary>After a failed scheduled backup the next try comes this much later (not a whole day).</summary>
    public static readonly TimeSpan RetryAfterFailure = TimeSpan.FromHours(1);

    // adastra-20261207T080000Z.db, adastra-20261207T080000Z-scheduled.db, and the "-2" of a second file in the same second.
    [GeneratedRegex(@"^adastra-(\d{8}T\d{6}Z)(-scheduled)?(-\d+)?\.db$", RegexOptions.CultureInvariant)]
    private static partial Regex BackupName();

    /// <summary>The newest backup's UTC time from the file names, or null when there is none.</summary>
    public static DateTime? LastBackupUtc(IEnumerable<BackupFile> files)
    {
        DateTime? last = null;
        foreach (var file in files)
        {
            if (!TryReadName(file.Name, out var stamp, out _)) continue;
            if (last is null || stamp > last) last = stamp;
        }
        return last;
    }

    /// <summary>
    /// Reads a backup file name: its UTC stamp and whether it is a scheduled one. False for a safety copy
    /// (<c>-before-restore</c>) and for any other name. Shared with <see cref="BackupRetention"/>.
    /// </summary>
    internal static bool TryReadName(string name, out DateTime stampUtc, out bool scheduled)
    {
        stampUtc = default;
        scheduled = false;
        var m = BackupName().Match(name);
        if (!m.Success) return false;
        if (!DateTime.TryParseExact(m.Groups[1].Value, "yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out stampUtc)) return false;
        scheduled = m.Groups[2].Success;
        return true;
    }

    /// <summary>
    /// How long to wait before the next backup: none if there was never one or the last is a day old or more (a missed
    /// backup runs at once); otherwise until a day after the last one. Never more than a day, even when the last stamp lies
    /// in the future (the PC's clock was wrong when it was made).
    /// </summary>
    public static TimeSpan DelayUntilDue(DateTime? lastBackupUtc, DateTime nowUtc)
    {
        if (lastBackupUtc is null) return TimeSpan.Zero;
        var wait = lastBackupUtc.Value + Interval - nowUtc;
        if (wait < TimeSpan.Zero) return TimeSpan.Zero;
        return wait > Interval ? Interval : wait;
    }
}

/// <summary>
/// Makes the daily backup while the app is open (P04-F04). <see cref="Start"/> reads the last backup from the folder: if one
/// is due (never made, or missed while the app was closed) it runs at once, off the calling thread; otherwise a one-shot
/// timer from the app's <see cref="TimeProvider"/> (D-030) fires when it is due. After each run the timer is armed again:
/// a day later on success, an hour later on failure. Only one run at a time (the timer is armed only after a run ends).
/// Not started in visual-test mode (the clock is frozen there and the passes need a fixed backup list).
/// </summary>
public sealed class ScheduledBackupRunner(IBackupService backups, TimeProvider clock, ILogger<ScheduledBackupRunner> log) : IDisposable
{
    private readonly object _gate = new();
    private ITimer? _timer;
    private bool _disposed;

    /// <summary>The latest run (a completed task when none ran yet). Tests await it; the app never does.</summary>
    public Task LastRun { get; private set; } = Task.CompletedTask;

    /// <summary>When the next scheduled backup is due (UTC), or null before <see cref="Start"/> and after Dispose.</summary>
    public DateTime? NextRunUtc { get; private set; }

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public void Start()
    {
        lock (_gate)
        {
            if (_disposed || _timer is not null) return;
            _timer = clock.CreateTimer(_ => Fire(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

            DateTime? last = null;
            try { last = BackupSchedule.LastBackupUtc(backups.ListBackups()); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                log.LogWarning(ex, "Could not read the backup folder; a backup is made now");
            }

            var delay = BackupSchedule.DelayUntilDue(last, Now);
            if (delay == TimeSpan.Zero)
            {
                NextRunUtc = Now;
                LastRun = Task.Run(RunAsync);   // off the start-up thread: the window opens while the copy is made
            }
            else
            {
                Arm(delay);
            }
            log.LogInformation("Scheduled backups on: last backup {Last}, next {Next}", last?.ToString("o") ?? "never", NextRunUtc?.ToString("o"));
        }
    }

    private void Fire() => LastRun = RunAsync();

    private async Task RunAsync()
    {
        var next = BackupSchedule.RetryAfterFailure;
        try
        {
            var result = await backups.CreateScheduledBackupAsync();
            if (result.Succeeded) next = BackupSchedule.Interval;
            else log.LogWarning("Scheduled backup failed: {Why}. Next try in {Delay}", result.Problem?.Why, next);
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Scheduled backup failed. Next try in {Delay}", next);
        }
        lock (_gate) Arm(next);
    }

    /// <summary>Caller holds <see cref="_gate"/>.</summary>
    private void Arm(TimeSpan delay)
    {
        if (_disposed || _timer is null) return;
        NextRunUtc = Now + delay;
        _timer.Change(delay, Timeout.InfiniteTimeSpan);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            NextRunUtc = null;
            _timer?.Dispose();
            _timer = null;
        }
    }
}
