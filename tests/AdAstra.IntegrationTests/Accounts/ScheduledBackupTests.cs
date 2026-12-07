using AdAstra.Application.Accounts;
using AdAstra.Application.Backup;
using AdAstra.Application.Data;
using AdAstra.Domain;
using AdAstra.Infrastructure.Database;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace AdAstra.IntegrationTests.Accounts;

/// <summary>
/// P04-F04 (F-ADM-10, PHASE_PLAN choice 7): scheduled backups run daily while the app is open, and a missed one runs at
/// the next start. Real SQLite files and the real <see cref="SqliteBackupService"/>; time is a <see cref="FakeTimeProvider"/>
/// so a "day" passes in a test. "Last backup" is read from the backup file names (the folder is the history: no
/// BackupRecords table). A manual backup counts; a before-restore safety copy does not (it is the state a restore replaced).
/// Written first (s59): compile-red, then red against a stub, then green.
/// </summary>
[Trait("Category", "Integration")]
public sealed class ScheduledBackupTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 7, 8, 0, 0, TimeSpan.Zero);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "adastra-it-" + Guid.NewGuid().ToString("N"));
    private string DbFile => Path.Combine(_folder, "adastra.db");
    private string BackupFolder => Path.Combine(_folder, "backups");
    private readonly FakeTimeProvider _clock = new(T0);
    private readonly IAppDbContextFactory _factory;
    private readonly SqliteBackupService _backup;
    private readonly ScheduledBackupRunner _runner;

    public ScheduledBackupTests()
    {
        var init = new DatabaseInitializer(DbFile, NullLogger<DatabaseInitializer>.Instance);
        Assert.True(init.Initialize().Success);
        _factory = new AppDbContextFactory(DbFile);
        var guard = new Guard(_factory, _clock);
        _backup = new SqliteBackupService(DbFile, BackupFolder, guard, _factory, new CurrentSession(), init, _clock, NullLogger<SqliteBackupService>.Instance);
        _runner = new ScheduledBackupRunner(_backup, _clock, NullLogger<ScheduledBackupRunner>.Instance);
    }

    public void Dispose()
    {
        _runner.Dispose();
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
        if (File.Exists(BackupFolder)) File.Delete(BackupFolder);
    }

    private List<string> Files() =>
        Directory.Exists(BackupFolder) ? Directory.GetFiles(BackupFolder, "*.db").Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal).ToList() : [];

    /// <summary>A file that looks like a backup made at <paramref name="atUtc"/>. The schedule reads only the name.</summary>
    private void Plant(DateTimeOffset atUtc, string suffix = "")
    {
        Directory.CreateDirectory(BackupFolder);
        File.WriteAllText(Path.Combine(BackupFolder, $"adastra-{atUtc.UtcDateTime:yyyyMMdd'T'HHmmss'Z'}{suffix}.db"), "planted");
    }

    private static string Scheduled(DateTimeOffset at) => $"adastra-{at.UtcDateTime:yyyyMMdd'T'HHmmss'Z'}-scheduled.db";

    private async Task AdvanceAsync(TimeSpan by)
    {
        _clock.Advance(by);
        await _runner.LastRun;
    }

    // ---- acceptance: the two sentences of the plan ----

    [Fact]
    public async Task With_no_backup_at_all_the_first_start_makes_one_at_once_and_then_one_every_day_while_the_app_stays_open()
    {
        _runner.Start();
        await _runner.LastRun;
        Assert.Equal([Scheduled(T0)], Files());

        await AdvanceAsync(TimeSpan.FromDays(1));
        await AdvanceAsync(TimeSpan.FromDays(1));
        Assert.Equal([Scheduled(T0), Scheduled(T0.AddDays(1)), Scheduled(T0.AddDays(2))], Files());
    }

    [Fact]
    public async Task A_backup_missed_while_the_app_was_closed_runs_at_the_next_start()
    {
        Plant(T0.AddHours(-30));   // last backup 30 h ago: yesterday's was missed

        _runner.Start();
        await _runner.LastRun;

        Assert.Contains(Scheduled(T0), Files());
        Assert.Equal(2, Files().Count);
    }

    // ---- the rule in detail ----

    [Fact]
    public async Task A_recent_backup_puts_the_next_one_24_hours_after_it_not_24_hours_after_the_start()
    {
        Plant(T0.AddHours(-3));

        _runner.Start();
        await _runner.LastRun;
        Assert.Single(Files());                                  // nothing at start

        await AdvanceAsync(TimeSpan.FromHours(21) - TimeSpan.FromSeconds(1));
        Assert.Single(Files());                                  // one second early: still nothing
        await AdvanceAsync(TimeSpan.FromSeconds(1));
        Assert.Contains(Scheduled(T0.AddHours(21)), Files());    // exactly 24 h after the last one
    }

    [Fact]
    public async Task A_manual_backup_counts_as_the_days_backup()
    {
        var admin = AddAdministrator();
        Assert.True((await _backup.CreateBackupAsync(admin)).Succeeded);   // manual, at T0
        _clock.Advance(TimeSpan.FromHours(1));

        _runner.Start();
        await _runner.LastRun;
        Assert.Single(Files());

        await AdvanceAsync(TimeSpan.FromHours(23));
        Assert.Contains(Scheduled(T0.AddHours(24)), Files());
    }

    [Fact]
    public async Task A_before_restore_safety_copy_does_not_count_as_a_backup()
    {
        Plant(T0.AddHours(-1), "-before-restore");   // the state a restore replaced, not a backup of today's data

        _runner.Start();
        await _runner.LastRun;

        Assert.Contains(Scheduled(T0), Files());
    }

    [Fact]
    public async Task A_failed_scheduled_backup_is_tried_again_after_an_hour_not_a_day()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(BackupFolder, "a file where the backup folder should be");   // the folder cannot be made

        _runner.Start();
        await _runner.LastRun;
        Assert.Contains(Audit(), e => e.Action == "BackupCreated" && e.Outcome == AuditOutcome.Failed);

        File.Delete(BackupFolder);
        await AdvanceAsync(TimeSpan.FromMinutes(59));
        Assert.Empty(Files());
        await AdvanceAsync(TimeSpan.FromMinutes(1));
        Assert.Equal([Scheduled(T0.AddHours(1))], Files());
    }

    [Fact]
    public async Task A_clock_moved_back_never_puts_the_next_backup_more_than_a_day_away()
    {
        Plant(T0.AddDays(5));   // a backup "from the future": the PC's clock was wrong when it was made

        _runner.Start();
        await _runner.LastRun;
        Assert.Single(Files());

        await AdvanceAsync(TimeSpan.FromDays(1));
        Assert.Contains(Scheduled(T0.AddDays(1)), Files());
    }

    [Fact]
    public async Task After_the_runner_is_disposed_no_more_backups_are_made()
    {
        _runner.Start();
        await _runner.LastRun;
        _runner.Dispose();

        _clock.Advance(TimeSpan.FromDays(3));
        Assert.Single(Files());
    }

    [Fact]
    public async Task A_scheduled_backup_is_a_real_checked_copy_listed_with_the_others_and_audited_as_scheduled_without_a_user()
    {
        _runner.Start();
        await _runner.LastRun;

        var listed = Assert.Single(_backup.ListBackups());
        Assert.Equal(Scheduled(T0), listed.Name);
        using (var c = new SqliteConnection($"Data Source={listed.Path};Pooling=False"))
        {
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "PRAGMA integrity_check;";
            Assert.Equal("ok", cmd.ExecuteScalar());
        }
        var row = Assert.Single(Audit(), e => e.Action == "BackupCreated");
        Assert.Equal(AuditOutcome.Succeeded, row.Outcome);
        Assert.Null(row.ActorUserId);
        Assert.Equal($"scheduled: {Scheduled(T0)}", row.Details);
    }

    // ---- retention (owner s59: grandfather-father-son, BackupRetention) ----

    [Fact]
    public async Task After_a_scheduled_backup_old_scheduled_backups_are_thinned_out_and_manual_ones_stay()
    {
        for (var d = 1; d <= 60; d++) Plant(T0.AddDays(-d), "-scheduled");   // Oct 8 .. Dec 6
        Plant(T0.AddYears(-2));                                               // a manual backup, two years old

        _runner.Start();   // last backup a day ago: due now
        await _runner.LastRun;

        // Kept: Dec 1-7 (daily), Nov 29 and Nov 22 (weekly; Dec 7 and Dec 6 already kept), Nov 30 and Oct 31 (monthly).
        var expected = new[] { 0, 1, 2, 3, 4, 5, 6 }.Select(d => Scheduled(T0.AddDays(-d)))
            .Concat([Scheduled(new(2026, 11, 30, 8, 0, 0, TimeSpan.Zero)), Scheduled(new(2026, 11, 29, 8, 0, 0, TimeSpan.Zero)),
                     Scheduled(new(2026, 11, 22, 8, 0, 0, TimeSpan.Zero)), Scheduled(new(2026, 10, 31, 8, 0, 0, TimeSpan.Zero))])
            .Append($"adastra-{T0.AddYears(-2).UtcDateTime:yyyyMMdd'T'HHmmss'Z'}.db")
            .Order(StringComparer.Ordinal).ToList();
        Assert.Equal(expected, Files());
        var row = Assert.Single(Audit(), e => e.Action == "BackupsPruned");
        Assert.Null(row.ActorUserId);
        Assert.Equal("deleted 50 old scheduled backups", row.Details);
    }

    [Fact]
    public async Task A_failed_scheduled_backup_deletes_nothing()
    {
        for (var d = 1; d <= 60; d++) Plant(T0.AddDays(-d), "-scheduled");
        Directory.CreateDirectory(Path.Combine(BackupFolder, Scheduled(T0) + ".partial"));   // the copy cannot be written

        _runner.Start();
        await _runner.LastRun;

        Assert.Contains(Audit(), e => e.Action == "BackupCreated" && e.Outcome == AuditOutcome.Failed);
        Assert.Equal(60, Files().Count);
        Assert.DoesNotContain(Audit(), e => e.Action == "BackupsPruned");
    }

    [Fact]
    public void The_schedule_rule_reads_the_last_backup_from_the_file_names()
    {
        static BackupFile F(string name) => new(Path.Combine("x", name), DateTime.MinValue, 1);
        var last = BackupSchedule.LastBackupUtc([
            F("adastra-20261201T080000Z.db"),
            F("adastra-20261203T090000Z-scheduled.db"),
            F("adastra-20261203T090000Z-2.db"),
            F("adastra-20261205T000000Z-before-restore.db"),
            F("adastra-notastamp.db"),
        ]);
        Assert.Equal(new DateTime(2026, 12, 3, 9, 0, 0, DateTimeKind.Utc), last);
        Assert.Equal(DateTimeKind.Utc, last!.Value.Kind);
        Assert.Null(BackupSchedule.LastBackupUtc([]));

        var now = new DateTime(2026, 12, 7, 8, 0, 0, DateTimeKind.Utc);
        Assert.Equal(TimeSpan.Zero, BackupSchedule.DelayUntilDue(null, now));
        Assert.Equal(TimeSpan.Zero, BackupSchedule.DelayUntilDue(now.AddDays(-2), now));
        Assert.Equal(TimeSpan.Zero, BackupSchedule.DelayUntilDue(now.AddDays(-1), now));
        Assert.Equal(TimeSpan.FromHours(20), BackupSchedule.DelayUntilDue(now.AddHours(-4), now));
        Assert.Equal(TimeSpan.FromDays(1), BackupSchedule.DelayUntilDue(now.AddDays(3), now));
    }

    private Actor AddAdministrator()
    {
        using var db = _factory.Create();
        var user = new User { Username = "admin1", DisplayName = "Sample Admin", PasswordHash = "x", CreatedUtc = T0.UtcDateTime };
        user.Roles.Add(new UserRole { Role = Role.Teacher });
        user.Roles.Add(new UserRole { Role = Role.Administrator });
        db.Users.Add(user);
        db.SaveChanges();
        return new Actor(user.Id, new HashSet<Role> { Role.Teacher, Role.Administrator });
    }

    private List<AuditEvent> Audit()
    {
        using var db = _factory.Create();
        return db.AuditEvents.OrderBy(e => e.Id).ToList();
    }
}
