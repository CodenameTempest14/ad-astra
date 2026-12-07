using System.Globalization;
using AdAstra.Application.Backup;
using Xunit;

namespace AdAstra.UnitTests.Application;

/// <summary>
/// P04-F04 retention (owner s59: "the most optimized alternative"): grandfather-father-son, as restic's
/// <c>--keep-daily 7 --keep-weekly 4 --keep-monthly 12</c>. Walking the SCHEDULED backups newest first, a backup is kept
/// when it is the newest one of a day / ISO week / month that the rule has not filled yet; each rule counts only periods
/// that HAVE a backup, so weeks with the app closed never empty the history. At most 7 + 4 + 12 = 23 files cover a year.
/// Manual backups, before-restore safety copies and any other file are never deleted. Times are the UTC stamps in the names.
/// Written first (s59): compile-red, then red against a stub.
/// </summary>
[Trait("Category", "Fast")]
public sealed class BackupRetentionTests
{
    private static readonly DateTime End = new(2026, 12, 7, 8, 0, 0, DateTimeKind.Utc);

    private static BackupFile F(DateTime utc, string suffix = "-scheduled") =>
        new(Path.Combine("b", $"adastra-{utc.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture)}{suffix}.db"), utc, 1);

    private static List<BackupFile> Daily(int days) => Enumerable.Range(0, days).Select(i => F(End.AddDays(-i))).ToList();

    private static HashSet<string> Kept(IReadOnlyCollection<BackupFile> all) =>
        all.Select(f => f.Name).Except(BackupRetention.ToDelete(all).Select(f => f.Name)).ToHashSet();

    [Fact]
    public void Few_backups_are_all_kept()
    {
        Assert.Empty(BackupRetention.ToDelete(Daily(7)));
        Assert.Empty(BackupRetention.ToDelete([]));
    }

    [Fact]
    public void A_year_and_more_of_daily_backups_shrinks_to_at_most_23_files_covering_twelve_months()
    {
        var all = Daily(400);
        var kept = Kept(all);

        Assert.InRange(kept.Count, 12, 23);
        // the last 7 days, every one
        foreach (var f in all.Take(7)) Assert.Contains(f.Name, kept);
        // the newest backup of each of the last 4 ISO weeks
        foreach (var g in all.GroupBy(f => (ISOWeek.GetYear(f.CreatedUtc), ISOWeek.GetWeekOfYear(f.CreatedUtc))).Take(4))
            Assert.Contains(g.First().Name, kept);
        // the newest backup of each of the last 12 months
        foreach (var g in all.GroupBy(f => (f.CreatedUtc.Year, f.CreatedUtc.Month)).Take(12))
            Assert.Contains(g.First().Name, kept);
        // the oldest kept file is the newest of the 12th month back (Jan 31, 2026): about eleven months, nothing older survives
        var oldest = all.Where(f => kept.Contains(f.Name)).Min(f => f.CreatedUtc);
        Assert.Equal(new DateTime(2026, 1, 31, 8, 0, 0, DateTimeKind.Utc), oldest);
        Assert.Equal(all.Count - kept.Count, BackupRetention.ToDelete(all).Count);
    }

    [Fact]
    public void Exactly_the_restic_example_of_one_month_of_dailies()
    {
        // 30 daily backups from 2026-11-08 to 2026-12-07 (a Monday, so its ISO week holds only Dec 7). Daily: Dec 1-7.
        // Weekly (4 weeks with a backup): Dec 7, Dec 6, Nov 29, Nov 22. Monthly: Dec 7, Nov 30. Union: 10 files.
        var all = Daily(30);
        var expected = new[] { 7, 6, 5, 4, 3, 2, 1 }.Select(d => new DateTime(2026, 12, d, 8, 0, 0, DateTimeKind.Utc))
            .Concat([new(2026, 11, 30, 8, 0, 0, DateTimeKind.Utc), new(2026, 11, 29, 8, 0, 0, DateTimeKind.Utc),
                     new(2026, 11, 22, 8, 0, 0, DateTimeKind.Utc)])
            .Select(d => F(d).Name).ToHashSet();
        Assert.Equal(expected, Kept(all));
    }

    [Fact]
    public void Months_with_the_app_closed_never_empty_the_history_the_newest_seven_backups_stay()
    {
        var old = Enumerable.Range(0, 20).Select(i => F(End.AddMonths(-3).AddDays(-i))).ToList();   // nothing in the last 3 months
        var kept = Kept(old);
        foreach (var f in old.Take(7)) Assert.Contains(f.Name, kept);
    }

    [Fact]
    public void Manual_backups_safety_copies_and_other_files_are_never_deleted_however_old()
    {
        var all = Daily(400);
        var manual = F(End.AddYears(-3), "");
        var safety = F(End.AddYears(-3), "-before-restore");
        var odd = new BackupFile(Path.Combine("b", "adastra-not-a-stamp.db"), End, 1);
        all.AddRange([manual, safety, odd]);

        var deleted = BackupRetention.ToDelete(all).Select(f => f.Name).ToList();
        Assert.DoesNotContain(manual.Name, deleted);
        Assert.DoesNotContain(safety.Name, deleted);
        Assert.DoesNotContain(odd.Name, deleted);
        Assert.NotEmpty(deleted);
    }

    [Fact]
    public void Two_scheduled_backups_on_one_day_keep_only_the_newer()
    {
        var all = Daily(10);
        var earlier = new BackupFile(Path.Combine("b", $"adastra-{End.AddHours(-2):yyyyMMdd'T'HHmmss'Z'}-scheduled.db"), End.AddHours(-2), 1);
        all.Add(earlier);
        var kept = Kept(all);
        Assert.Contains(all[0].Name, kept);
        Assert.DoesNotContain(earlier.Name, kept);
    }
}
