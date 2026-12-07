using System.Globalization;

namespace AdAstra.Application.Backup;

/// <summary>
/// Which scheduled backups may be deleted (P04-F04 retention, owner s59: "the most optimized alternative"). The rule is
/// grandfather-father-son as restic applies it (<c>forget --keep-daily 7 --keep-weekly 4 --keep-monthly 12</c>):
/// walking the scheduled backups newest first, a backup is kept when it is the newest one of a day, an ISO week or a month
/// that its rule has not yet filled. Each rule counts only periods that HAVE a backup, so weeks with the app closed never
/// empty the history, and the newest backup is always kept. At most 7 + 4 + 12 = 23 files cover about a year.
/// Only <c>-scheduled</c> files are ever candidates: manual backups (a person chose to make them), before-restore safety
/// copies and any other file are never deleted. Periods are UTC, like the stamps in the names.
/// </summary>
public static class BackupRetention
{
    public const int KeepDaily = 7;
    public const int KeepWeekly = 4;
    public const int KeepMonthly = 12;

    public static IReadOnlyList<BackupFile> ToDelete(IEnumerable<BackupFile> files)
    {
        var scheduled = new List<(BackupFile File, DateTime Stamp)>();
        foreach (var f in files)
            if (BackupSchedule.TryReadName(f.Name, out var stamp, out var isScheduled) && isScheduled)
                scheduled.Add((f, stamp));
        scheduled.Sort((a, b) => b.Stamp != a.Stamp ? b.Stamp.CompareTo(a.Stamp) : string.CompareOrdinal(b.File.Name, a.File.Name));

        var rules = new Rule[]
        {
            new(KeepDaily, d => d.Year * 10000 + d.Month * 100 + d.Day),
            new(KeepWeekly, d => ISOWeek.GetYear(d) * 100 + ISOWeek.GetWeekOfYear(d)),
            new(KeepMonthly, d => d.Year * 100 + d.Month),
        };

        var delete = new List<BackupFile>();
        foreach (var (file, stamp) in scheduled)
        {
            var keep = false;
            foreach (var rule in rules)
                keep |= rule.Take(stamp);   // every rule looks at every backup, as restic does
            if (!keep) delete.Add(file);
        }
        return delete;
    }

    private sealed class Rule(int count, Func<DateTime, int> bucketOf)
    {
        private int _left = count;
        private int? _last;

        /// <summary>True when this backup opens a new period for this rule and the rule still has room.</summary>
        public bool Take(DateTime stamp)
        {
            if (_left == 0) return false;
            var bucket = bucketOf(stamp);
            if (bucket == _last) return false;
            _last = bucket;
            _left--;
            return true;
        }
    }
}
