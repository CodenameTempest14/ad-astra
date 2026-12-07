using AdAstra.Application.Accounts;
using AdAstra.Application.Data;
using AdAstra.Domain;
using AdAstra.Infrastructure.Database;
using AdAstra.Infrastructure.Logging;
using AdAstra.Infrastructure.Security;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace AdAstra.IntegrationTests.Accounts;

/// <summary>
/// P04-08: no password, stored hash or reset value may appear in audit rows or in the log file. The scenario runs every
/// account operation that exists today (first administrator, sign-in ok / wrong / unknown name / locked / deactivated,
/// password change ok / wrong current / weak, a refusal) with distinctive secrets, using the REAL PBKDF2 hasher (so the
/// stored hash has the real shape) and the REAL Serilog file logging, then searches every audit column and every log
/// line for each secret. The canary tests prove the search itself can fail (TST-5). Placeholder values only.
/// Create and reset-password are covered (s47); extend <see cref="RunEveryAccountOperation"/> when import exists (P04-F02).
/// </summary>
[Trait("Category", "Integration")]
public sealed class SecretLeakTests : IDisposable
{
    private const string AdminPassword = "Zq7-Alpha-Secret1";
    private const string NewAdminPassword = "Kw3-Delta-Secret2";
    private const string WrongPassword = "Wrong-Bravo-Guess9";
    private const string WeakNewPassword = "short";
    private const string TypedUnknownName = "Typed-Charlie-Name7";   // an unknown "username" may really be a mistyped password
    private static readonly DateTimeOffset T0 = new(2026, 12, 4, 8, 0, 0, TimeSpan.Zero);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "adastra-it-" + Guid.NewGuid().ToString("N"));
    private string DbFile => Path.Combine(_folder, "adastra.db");
    private string LogFolder => Path.Combine(_folder, "logs");
    private readonly FakeTimeProvider _clock = new(T0);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    /// <summary>Every place a secret could end up: each text column of each audit row, each line of each log file.</summary>
    private static List<(string Where, string Text)> Haystack(IAppDbContextFactory factory, string logFolder)
    {
        var spots = new List<(string, string)>();
        using (var db = factory.Create())
        {
            foreach (var e in db.AuditEvents.OrderBy(e => e.Id).ToList())
            {
                spots.Add(($"audit #{e.Id} Action", e.Action));
                spots.Add(($"audit #{e.Id} TargetType", e.TargetType ?? ""));
                spots.Add(($"audit #{e.Id} TargetId", e.TargetId ?? ""));
                spots.Add(($"audit #{e.Id} Details", e.Details ?? ""));
            }
        }
        if (Directory.Exists(logFolder))
            foreach (var file in Directory.GetFiles(logFolder))
            {
                // Share-read: Serilog may still hold the file open.
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var reader = new StreamReader(stream);
                var n = 0;
                while (reader.ReadLine() is { } line) spots.Add(($"{Path.GetFileName(file)} line {++n}", line));
            }
        return spots;
    }

    /// <summary>Where does any secret appear? Empty = clean. A stored hash counts as a secret as a whole and by its parts.</summary>
    private static List<string> FindLeaks(IEnumerable<(string Where, string Text)> haystack, IEnumerable<string> secrets)
    {
        var needles = secrets.Where(s => s.Length >= 4).Distinct().ToList();
        return haystack
            .SelectMany(h => needles.Where(n => h.Text.Contains(n, StringComparison.OrdinalIgnoreCase)).Select(n => $"{h.Where} contains a secret ({n.Length} chars)"))
            .ToList();
    }

    private static IEnumerable<string> HashSecrets(IAppDbContextFactory factory)
    {
        using var db = factory.Create();
        foreach (var hash in db.Users.Select(u => u.PasswordHash).ToList())
        {
            yield return hash;
            foreach (var part in hash.Split('$').Skip(2)) yield return part;   // salt and derived key (base64)
        }
    }

    private IAppDbContextFactory _factory = null!;

    /// <summary>Builds the services on a real database and real file logging, then runs every operation once.</summary>
    private async Task RunEveryAccountOperation()
    {
        using var provider = new ServiceCollection().AddAdAstraLogging(LogFolder).BuildServiceProvider();
        var init = new DatabaseInitializer(DbFile, provider.GetRequiredService<ILogger<DatabaseInitializer>>()).Initialize();
        Assert.True(init.Success, init.Problem?.What);

        _factory = new AppDbContextFactory(DbFile);
        var guard = new Guard(_factory, _clock);
        var auth = new AuthenticationService(_factory, new Pbkdf2PasswordHasher(iterations: 1000), _clock, guard);
        var admin = new AccountAdministrationService(_factory, guard, new Pbkdf2PasswordHasher(iterations: 1000), _clock);

        Assert.True((await auth.CreateFirstAdministratorAsync("admin1", "Sample Admin", AdminPassword)).Succeeded);
        Assert.False((await auth.CreateFirstAdministratorAsync("admin2", "Second", NewAdminPassword)).Succeeded);   // refused: an account exists

        var signedIn = await auth.SignInAsync("admin1", AdminPassword);
        Assert.True(signedIn.Succeeded);
        var actor = Actor.From(signedIn.User!);

        await auth.SignInAsync(TypedUnknownName, WrongPassword);          // unknown name
        for (var i = 0; i < AuthenticationService.MaxFailedSignIns; i++)
            await auth.SignInAsync("admin1", WrongPassword);              // wrong password until locked
        await auth.SignInAsync("admin1", AdminPassword);                  // locked: right password still refused

        _clock.Advance(AuthenticationService.LockoutDuration + TimeSpan.FromMinutes(1));
        await auth.ChangePasswordAsync(actor, WrongPassword, NewAdminPassword);       // wrong current password
        await auth.ChangePasswordAsync(actor, AdminPassword, WeakNewPassword);        // too weak
        Assert.True((await auth.ChangePasswordAsync(actor, AdminPassword, NewAdminPassword)).Succeeded);

        // A refusal: a student actor tries an administrator operation.
        using (var db = _factory.Create())
        {
            var student = new User { Username = "student1", DisplayName = "Sample Student", PasswordHash = new Pbkdf2PasswordHasher(1000).Hash("Student-Echo-Secret3"), CreatedUtc = T0.UtcDateTime };
            student.Roles.Add(new UserRole { Role = Role.Student });
            db.Users.Add(student);
            db.SaveChanges();
        }
        await Assert.ThrowsAsync<NotAuthorizedException>(() => admin.DeactivateAsync(new Actor(2, new HashSet<Role> { Role.Student }), 1));
        Assert.True((await admin.DeactivateAsync(actor, 2)).Succeeded);   // deactivated, then a sign-in as a deactivated account
        await auth.SignInAsync("student1", "Student-Echo-Secret3");

        // P04-UI-03: create and reset hand the administrator a temporary password once; it must go nowhere else.
        var created = await admin.CreateAsync(actor, "new.person", "Sample New Person", [Role.Student]);
        Assert.True(created.Result.Succeeded);
        _issued.Add(created.TemporaryPassword!);
        await admin.CreateAsync(actor, "new.person", "Duplicate", [Role.Student]);                     // refused: name taken
        var reset = await admin.ResetPasswordAsync(actor, created.UserId!.Value);
        Assert.True(reset.Result.Succeeded);
        _issued.Add(reset.TemporaryPassword!);
        await auth.SignInAsync("new.person", reset.TemporaryPassword!);                                // signs in with the temporary password
        await admin.UpdateDisplayNameAsync(actor, created.UserId!.Value, "Sample Renamed Person");
        await Assert.ThrowsAsync<NotAuthorizedException>(() => admin.ResetPasswordAsync(new Actor(2, new HashSet<Role> { Role.Student }), 1));
    }

    private readonly List<string> _issued = [];

    private static readonly string[] AllPasswords =
        [AdminPassword, NewAdminPassword, WrongPassword, WeakNewPassword, TypedUnknownName, "Student-Echo-Secret3"];

    [Fact]
    public async Task No_password_hash_or_typed_name_appears_in_audit_rows_or_log_lines()
    {
        await RunEveryAccountOperation();
        // Serilog buffers in the file sink; give the provider's dispose (end of RunEveryAccountOperation) its flush.
        var haystack = Haystack(_factory, LogFolder);

        Assert.Contains(haystack, h => h.Where.StartsWith("audit")); // the scan is looking at something
        Assert.Contains(haystack, h => h.Where.EndsWith(".log line 1") || h.Where.Contains(".log line")); // ... including the log
        Assert.Equal(2, _issued.Count);   // the scan really had temporary passwords to look for
        Assert.Empty(FindLeaks(haystack, AllPasswords.Concat(_issued).Concat(HashSecrets(_factory))));
    }

    [Fact]
    public async Task Scan_flags_a_password_planted_in_an_audit_row()
    {
        await RunEveryAccountOperation();
        using (var db = _factory.Create())
        {
            db.AuditEvents.Add(new AuditEvent { OccurredUtc = T0.UtcDateTime, Action = "PasswordChanged", Outcome = AuditOutcome.Failed, Details = $"wrong current password {WrongPassword}" });
            db.SaveChanges();
        }
        var leaks = FindLeaks(Haystack(_factory, LogFolder), AllPasswords);
        Assert.Contains(leaks, l => l.StartsWith("audit #") && l.Contains("Details"));
    }

    [Fact]
    public async Task Scan_flags_a_stored_hash_planted_in_a_log_line()
    {
        await RunEveryAccountOperation();
        var hash = HashSecrets(_factory).First();
        File.AppendAllText(Directory.GetFiles(LogFolder).First(), $"{{\"@m\":\"debug user row {hash}\"}}{Environment.NewLine}");
        var leaks = FindLeaks(Haystack(_factory, LogFolder), HashSecrets(_factory));
        Assert.Contains(leaks, l => l.Contains(".log line"));
    }
}
