using System.Text.Json;
using AdAstra.Application.Accounts;
using AdAstra.Application.Import;
using AdAstra.Application.Settings;
using AdAstra.Application.SystemSettings;
using AdAstra.Application.Theming;
using AdAstra.Domain;
using Xunit;

namespace AdAstra.IntegrationTests.Acceptance;

/// <summary>
/// P04-20 acceptance: <b>accounts and records survive a restart.</b> Everything Phase 4 can store is written through the
/// services, the way the screens do it: the first administrator, accounts made by an administrator and by a class-list
/// import, a deactivation, a password change, a lockout, the academic structure with a teacher and students, system settings,
/// the account's theme and a backup. Then <see cref="PhaseFourBed.Restart"/> closes every connection and builds every service
/// again on the same file, through the normal start-up path. Afterwards every table and every audit row must be exactly as
/// before, and the data must still WORK: each password signs in (or not), the lock still holds until it runs out, and the
/// screens' reads give the same answers. A restore followed by a restart keeps the restored state. Placeholder names only.
/// </summary>
[Trait("Category", "Integration")]
public sealed class RestartSurvivalAcceptanceTests : IDisposable
{
    private const string FirstAdminPassword = "First-Admin-2026a";
    private const string SecondAdminPassword = "Second-Admin-2026b";

    private readonly PhaseFourBed _bed = new();

    public void Dispose() => _bed.Dispose();

    private sealed class MemoryStore : ISettingsStore
    {
        public AppSettings Current { get; private set; } = new() { ThemeId = "astra-light" };
        public SettingsLoadResult Load() => new(Current, null);
        public void Save(AppSettings settings) => Current = settings;
    }

    private static string Json(object value) => JsonSerializer.Serialize(value);

    private List<string> AuditText() =>
        _bed.Audit().Select(a => $"{a.Id}|{a.OccurredUtc:O}|{a.ActorUserId}|{a.Action}|{a.TargetType}|{a.TargetId}|{a.Outcome}|{a.Details}").ToList();

    private async Task<SignedInUser> SignInAsync(string username, string password)
    {
        var result = await _bed.Auth.SignInAsync(username, password);
        Assert.True(result.Succeeded, $"{username} should sign in");
        return result.User!;
    }

    [Fact]
    public async Task Everything_written_through_the_services_is_there_after_a_restart_and_still_works()
    {
        // ---- before: the app as a school would use it in its first week ----
        Assert.True((await _bed.Auth.CreateFirstAdministratorAsync("admin1", "Sample Admin", FirstAdminPassword)).Succeeded);
        var admin = Actor.From(await SignInAsync("admin1", FirstAdminPassword));

        var teacher = await _bed.Accounts.CreateAsync(admin, "teacher1", "Sample Teacher", [Role.Teacher]);
        var student = await _bed.Accounts.CreateAsync(admin, "student1", "Sample Student", [Role.Student]);
        var leaver = await _bed.Accounts.CreateAsync(admin, "student9", "Sample Leaver", [Role.Student]);
        Assert.True(teacher.Result.Succeeded && student.Result.Succeeded && leaver.Result.Succeeded);
        Assert.True((await _bed.Accounts.DeactivateAsync(admin, leaver.UserId!.Value)).Succeeded);

        var year = await _bed.Academic.CreateSchoolYearAsync(admin, "2026-2027", new(2026, 8, 1), new(2027, 5, 31));
        var term = await _bed.Academic.CreateTermAsync(admin, year.Id!.Value, "1st Semester", new(2026, 8, 1), new(2026, 12, 20));
        var subject = await _bed.Academic.CreateSubjectAsync(admin, "CS101", "Introduction to Programming");
        var section = (await _bed.Academic.CreateSectionAsync(admin, term.Id!.Value, subject.Id!.Value, "BSCS 1-A")).Id!.Value;
        Assert.True((await _bed.Academic.AssignTeacherAsync(admin, section, teacher.UserId!.Value)).Succeeded);
        Assert.True((await _bed.Academic.EnrolAsync(admin, section, student.UserId!.Value)).Succeeded);

        var import = await _bed.Import.ConfirmAsync(admin, section, [new ClassListRow(2, "imported01", "Sample Imported")]);
        var imported = Assert.Single(import.Issued);

        Assert.True((await _bed.Settings.UpdateAsync(admin, new SystemSettingsValues("Sample School", 10))).Succeeded);
        Assert.True((await _bed.Auth.ChangePasswordAsync(admin, FirstAdminPassword, SecondAdminPassword)).Succeeded);

        _bed.Session.SignIn(await SignInAsync("admin1", SecondAdminPassword));
        new ThemeService(new MemoryStore(), _bed.Session, _bed.Factory).Select("high-contrast-dark");

        for (var i = 0; i < AuthenticationService.MaxFailedSignIns; i++)
            Assert.False((await _bed.Auth.SignInAsync("teacher1", "Wrong-Guess-2026x")).Succeeded);   // teacher1 is now locked

        var backup = await _bed.Backup.CreateBackupAsync(admin);
        Assert.True(backup.Succeeded, backup.Problem?.What);

        var tables = _bed.Snapshot();
        var audit = AuditText();
        var structure = Json(await _bed.Academic.GetAsync(admin));
        var accounts = Json(await _bed.Accounts.ListAsync(admin, new AccountFilter()));
        var myClasses = Json(await _bed.MyClasses.GetMyClassesAsync(new Actor(teacher.UserId!.Value, new HashSet<Role> { Role.Teacher })));
        var roster = Json(await _bed.Academic.GetRosterAsync(admin, section));
        Assert.Contains("BSCS 1-A", structure);   // the reads see real data, so equal JSON below means something

        // ---- the app is closed and started again ----
        _bed.Restart();

        // ---- nothing lost: every row, every audit entry, the backup file ----
        Assert.Equal(tables, _bed.Snapshot());
        Assert.Equal(audit, AuditText().Take(audit.Count));   // reading may append rows; the old ones are untouched
        Assert.False(await _bed.Auth.NeedsFirstAdministratorAsync());   // no first-run screen again
        Assert.Contains(_bed.Backup.ListBackups(), b => b.Path == backup.FilePath);

        // ---- the same answers on the screens' reads ----
        Assert.Equal(structure, Json(await _bed.Academic.GetAsync(admin)));
        Assert.Equal(accounts, Json(await _bed.Accounts.ListAsync(admin, new AccountFilter())));
        Assert.Equal(myClasses, Json(await _bed.MyClasses.GetMyClassesAsync(new Actor(teacher.UserId!.Value, new HashSet<Role> { Role.Teacher }))));
        Assert.Equal(roster, Json(await _bed.Academic.GetRosterAsync(admin, section)));
        Assert.Equal(new SystemSettingsValues("Sample School", 10), await _bed.Settings.PublicAsync());

        // ---- the stored secrets and states still work ----
        Assert.False((await _bed.Auth.SignInAsync("admin1", FirstAdminPassword)).Succeeded);   // the changed password stayed changed
        var adminAgain = await SignInAsync("admin1", SecondAdminPassword);
        Assert.Equal(new HashSet<Role> { Role.Teacher, Role.Administrator }, adminAgain.Roles.ToHashSet());

        var studentAgain = await SignInAsync("student1", student.TemporaryPassword!);
        Assert.True(studentAgain.MustChangePassword);   // still has to choose a password
        Assert.True((await SignInAsync("imported01", imported.TemporaryPassword)).MustChangePassword);
        Assert.False((await _bed.Auth.SignInAsync("student9", leaver.TemporaryPassword!)).Succeeded);   // still deactivated

        Assert.False((await _bed.Auth.SignInAsync("teacher1", teacher.TemporaryPassword!)).Succeeded);   // still locked
        _bed.Clock.Advance(AuthenticationService.LockoutDuration);
        Assert.True((await _bed.Auth.SignInAsync("teacher1", teacher.TemporaryPassword!)).Succeeded);   // and the lock runs out

        _bed.Session.SignIn(adminAgain);
        Assert.Equal("high-contrast-dark", new ThemeService(new MemoryStore(), _bed.Session, _bed.Factory).Current.Id);   // the account's theme
    }

    [Fact]
    public async Task A_restore_is_still_in_place_after_a_restart()
    {
        Assert.True((await _bed.Auth.CreateFirstAdministratorAsync("admin1", "Sample Admin", FirstAdminPassword)).Succeeded);
        var admin = Actor.From(await SignInAsync("admin1", FirstAdminPassword));
        var kept = await _bed.Accounts.CreateAsync(admin, "student1", "Sample Kept", [Role.Student]);
        var backup = await _bed.Backup.CreateBackupAsync(admin);
        var later = await _bed.Accounts.CreateAsync(admin, "student2", "Sample Later", [Role.Student]);
        Assert.True(kept.Result.Succeeded && backup.Succeeded && later.Result.Succeeded);

        Assert.True((await _bed.Backup.RestoreAsync(admin, backup.FilePath!)).Succeeded);
        var restored = _bed.Snapshot();
        _bed.Restart();

        Assert.Equal(restored, _bed.Snapshot());
        Assert.True((await _bed.Auth.SignInAsync("student1", kept.TemporaryPassword!)).Succeeded);
        Assert.False((await _bed.Auth.SignInAsync("student2", later.TemporaryPassword!)).Succeeded);   // made after the backup: gone for good
        Assert.Contains(_bed.Audit(), a => a.Action == "BackupRestored" && a.Outcome == AuditOutcome.Succeeded);
    }
}
