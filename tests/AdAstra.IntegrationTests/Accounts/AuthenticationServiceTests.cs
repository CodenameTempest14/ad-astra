using System.Security.Cryptography;
using System.Text;
using AdAstra.Application.Accounts;
using AdAstra.Application.Data;
using AdAstra.Domain;
using AdAstra.Infrastructure.Database;
using AdAstra.Infrastructure.Security;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace AdAstra.IntegrationTests.Accounts;

/// <summary>
/// P04-03 authentication service on a real SQLite file. Rules under test: D-038 first administrator (only while no
/// account exists), D-041 password policy on new passwords, D-042 one indistinguishable failure for every reason,
/// lockout after 5 wrong passwords for 15 minutes (times from TimeProvider, D-030), rehash on SucceededButRehash
/// (D-037), audit rows that never hold a secret, and a dummy Verify for unknown usernames (s39 decision 11).
/// Placeholder names only: no real student data.
/// </summary>
[Trait("Category", "Integration")]
public sealed class AuthenticationServiceTests : IDisposable
{
    private const string GoodPassword = "Start-2026a";
    private const string OtherGoodPassword = "Second-2026b";
    private static readonly DateTimeOffset T0 = new(2026, 12, 3, 8, 0, 0, TimeSpan.Zero);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "adastra-it-" + Guid.NewGuid().ToString("N"));
    private string DbFile => Path.Combine(_folder, "adastra.db");
    private readonly IAppDbContextFactory _factory;
    private readonly FakeTimeProvider _clock = new(T0);
    private readonly CountingHasher _hasher = new();
    private readonly AuthenticationService _service;

    public AuthenticationServiceTests()
    {
        var init = new DatabaseInitializer(DbFile, NullLogger<DatabaseInitializer>.Instance).Initialize();
        Assert.True(init.Success, init.Problem?.What);
        _factory = new AppDbContextFactory(DbFile);
        _service = new AuthenticationService(_factory, _hasher, _clock, new Guard(_factory, _clock));
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    // ---- helpers -----------------------------------------------------------------------------------

    /// <summary>A fast stand-in for PBKDF2 that counts Verify calls. Its "hash" is SHA-256 hex, never the password.</summary>
    private sealed class CountingHasher : IPasswordHasher
    {
        public int VerifyCalls;
        public int HashCalls;
        public bool AskForRehash;
        /// <summary>When set, every Verify waits here until the other request arrives (both have read the account).</summary>
        public Barrier? Gate;

        public string Hash(string password) => $"FAKE{++HashCalls}${Hex(password)}";

        public PasswordVerification Verify(string password, string storedHash)
        {
            Interlocked.Increment(ref VerifyCalls);
            Gate?.SignalAndWait(TimeSpan.FromSeconds(10));
            var dollar = storedHash.IndexOf('$');
            if (dollar < 0 || storedHash[(dollar + 1)..] != Hex(password)) return PasswordVerification.Failed;
            return AskForRehash ? PasswordVerification.SucceededButRehash : PasswordVerification.Succeeded;
        }

        private static string Hex(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
    }

    private long AddUser(string username, string password, UserStatus status = UserStatus.Active, params Role[] roles)
    {
        using var db = _factory.Create();
        var user = new User
        {
            Username = username,
            DisplayName = "Sample " + username,
            PasswordHash = _hasher.Hash(password),
            Status = status,
            CreatedUtc = T0.UtcDateTime,
        };
        foreach (var role in roles.Length == 0 ? [Role.Teacher] : roles) user.Roles.Add(new UserRole { Role = role });
        db.Users.Add(user);
        db.SaveChanges();
        return user.Id;
    }

    /// <summary>The actor for a stored account: its id and roles, as sign-in would give them.</summary>
    private Actor Self(long id)
    {
        using var db = _factory.Create();
        return new Actor(id, db.UserRoles.Where(r => r.UserId == id).Select(r => r.Role).ToHashSet());
    }

    private User Load(long id)
    {
        using var db = _factory.Create();
        return db.Users.Include(u => u.Roles).Single(u => u.Id == id);
    }

    private List<AuditEvent> Audit()
    {
        using var db = _factory.Create();
        return db.AuditEvents.OrderBy(e => e.Id).ToList();
    }

    private void Wrong(string username, int times)
    {
        for (var i = 0; i < times; i++) Assert.Same(SignInResult.Failed, _service.SignInAsync(username, "Wrong-pass1").Result);
    }

    // ---- D-038 first administrator -----------------------------------------------------------------

    [Fact]
    public async Task The_first_administrator_can_be_created_only_while_no_account_exists()
    {
        Assert.True(await _service.NeedsFirstAdministratorAsync());

        var result = await _service.CreateFirstAdministratorAsync("admin", "Sample Administrator", GoodPassword);

        Assert.True(result.Succeeded);
        Assert.False(await _service.NeedsFirstAdministratorAsync());
        using var db = _factory.Create();
        var admin = db.Users.Include(u => u.Roles).Single();
        Assert.Equal("admin", admin.Username);
        Assert.Equal([Role.Teacher, Role.Administrator], admin.Roles.Select(r => r.Role).Order());   // D-007
        Assert.False(admin.MustChangePassword);   // they just chose it
        Assert.Equal(T0.UtcDateTime, admin.CreatedUtc);
        var audit = Assert.Single(db.AuditEvents);
        Assert.Equal(("AccountCreated", AuditOutcome.Succeeded, admin.Id.ToString()), (audit.Action, audit.Outcome, audit.TargetId));
    }

    [Fact]
    public async Task A_second_first_administrator_is_refused()
    {
        AddUser("teacher1", GoodPassword);

        var result = await _service.CreateFirstAdministratorAsync("admin", "Sample Administrator", GoodPassword);

        Assert.Equal(AccountError.NotAllowed, result.Error);
        using var db = _factory.Create();
        Assert.Equal(1, db.Users.Count());
    }

    [Theory]
    [InlineData("peña", "Sample", GoodPassword, AccountError.InvalidUsername)]
    [InlineData("admin", "   ", GoodPassword, AccountError.DisplayNameRequired)]
    [InlineData("admin", "Sample", "weakpass", AccountError.WeakPassword)]
    public async Task A_bad_first_administrator_is_refused_and_nothing_is_stored(string username, string displayName, string password, AccountError expected)
    {
        var result = await _service.CreateFirstAdministratorAsync(username, displayName, password);

        Assert.Equal(expected, result.Error);
        Assert.True(await _service.NeedsFirstAdministratorAsync());
        Assert.Empty(Audit());
    }

    [Fact]
    public async Task A_weak_password_reports_every_unmet_rule()
    {
        var result = await _service.CreateFirstAdministratorAsync("admin", "Sample", "weakpass");
        Assert.Equal([PasswordProblem.NoUppercase, PasswordProblem.NoDigit, PasswordProblem.NoSpecialCharacter], result.PasswordProblems);
    }

    [Fact]
    public async Task A_higher_minimum_length_in_the_system_settings_is_applied()
    {
        using (var db = _factory.Create())
        {
            db.SystemSettings.Add(new SystemSetting { Key = AuthenticationService.MinimumLengthSettingKey, Value = "12" });
            db.SaveChanges();
        }

        var result = await _service.CreateFirstAdministratorAsync("admin", "Sample", GoodPassword);   // 11 characters

        Assert.Equal([PasswordProblem.TooShort], result.PasswordProblems);
    }

    [Fact]
    public async Task Surrounding_spaces_are_trimmed_from_the_username_and_display_name()
    {
        await _service.CreateFirstAdministratorAsync("  admin ", " Sample Administrator ", GoodPassword);
        using var db = _factory.Create();
        Assert.Equal(("admin", "Sample Administrator"), db.Users.Select(u => new { u.Username, u.DisplayName }).AsEnumerable().Select(u => (u.Username, u.DisplayName)).Single());
    }

    // ---- sign-in success ---------------------------------------------------------------------------

    [Fact]
    public async Task A_right_password_signs_in_and_resets_the_failure_count()
    {
        var id = AddUser("teacher1", GoodPassword, UserStatus.Active, Role.Teacher, Role.Administrator);
        Wrong("teacher1", 3);
        _clock.Advance(TimeSpan.FromMinutes(1));

        var result = await _service.SignInAsync("teacher1", GoodPassword);

        Assert.True(result.Succeeded);
        Assert.Equal(id, result.User!.UserId);
        Assert.Equal("Sample teacher1", result.User.DisplayName);
        Assert.True(result.User.Roles.SetEquals([Role.Teacher, Role.Administrator]));
        var user = Load(id);
        Assert.Equal(0, user.FailedSignIns);
        Assert.Null(user.LockedUntilUtc);
        Assert.Equal(T0.UtcDateTime.AddMinutes(1), user.LastSignInUtc);
        var last = Audit().Last();
        Assert.Equal(("SignIn", AuditOutcome.Succeeded, (long?)id), (last.Action, last.Outcome, last.ActorUserId));
    }

    [Fact]
    public async Task The_username_is_matched_regardless_of_case_and_surrounding_spaces()
    {
        AddUser("teacher1", GoodPassword);
        Assert.True((await _service.SignInAsync("  TEACHER1 ", GoodPassword)).Succeeded);
    }

    [Fact]
    public async Task A_user_who_must_change_the_password_is_told_so()
    {
        var id = AddUser("student1", GoodPassword, UserStatus.Active, Role.Student);
        using (var db = _factory.Create())
        {
            db.Users.Single(u => u.Id == id).MustChangePassword = true;
            db.SaveChanges();
        }

        Assert.True((await _service.SignInAsync("student1", GoodPassword)).User!.MustChangePassword);
    }

    // ---- D-042 one failure for every reason, with the same work done -------------------------------

    [Fact]
    public async Task Unknown_user_wrong_password_deactivated_and_locked_all_give_the_same_failure()
    {
        AddUser("teacher1", GoodPassword);
        AddUser("gone", GoodPassword, UserStatus.Deactivated);
        AddUser("locked", GoodPassword);
        Wrong("locked", 5);

        Assert.Same(SignInResult.Failed, await _service.SignInAsync("nobody", GoodPassword));
        Assert.Same(SignInResult.Failed, await _service.SignInAsync("teacher1", "Wrong-pass1"));
        Assert.Same(SignInResult.Failed, await _service.SignInAsync("gone", GoodPassword));
        Assert.Same(SignInResult.Failed, await _service.SignInAsync("locked", GoodPassword));
    }

    [Theory]
    [InlineData("nobody")]      // unknown: verified against a dummy hash (s39 decision 11)
    [InlineData("gone")]        // deactivated
    [InlineData("locked")]      // locked
    [InlineData("teacher1")]    // wrong password
    public async Task Every_failure_runs_exactly_one_password_check(string username)
    {
        AddUser("teacher1", GoodPassword);
        AddUser("gone", GoodPassword, UserStatus.Deactivated);
        AddUser("locked", GoodPassword);
        Wrong("locked", 5);
        await _service.SignInAsync("teacher1", GoodPassword);   // warms the dummy hash, so it isn't counted below

        _hasher.VerifyCalls = 0;
        await _service.SignInAsync(username, "Wrong-pass1");

        Assert.Equal(1, _hasher.VerifyCalls);
    }

    [Fact]
    public async Task The_audit_row_names_the_reason_but_never_what_was_typed_as_an_unknown_username()
    {
        var id = AddUser("teacher1", GoodPassword);
        AddUser("gone", GoodPassword, UserStatus.Deactivated);

        await _service.SignInAsync("Typed-My-Pass1!", GoodPassword);   // a password typed into the username box
        await _service.SignInAsync("teacher1", "Wrong-pass1");
        await _service.SignInAsync("gone", GoodPassword);

        var rows = Audit();
        Assert.All(rows, r => Assert.Equal(("SignInFailed", AuditOutcome.Failed), (r.Action, r.Outcome)));
        Assert.Equal(["unknown username", "wrong password", "deactivated"], rows.Select(r => r.Details));
        Assert.Null(rows[0].TargetId);
        Assert.Equal(id.ToString(), rows[1].TargetId);
        Assert.DoesNotContain(rows, r => (r.Details + r.TargetId).Contains("Typed-My-Pass1!"));
    }

    // ---- lockout: 5 wrong passwords lock the account for 15 minutes --------------------------------

    [Fact]
    public async Task Four_wrong_passwords_count_but_do_not_lock()
    {
        var id = AddUser("teacher1", GoodPassword);
        Wrong("teacher1", 4);

        var user = Load(id);
        Assert.Equal(4, user.FailedSignIns);
        Assert.Null(user.LockedUntilUtc);
        Assert.True((await _service.SignInAsync("teacher1", GoodPassword)).Succeeded);
    }

    /// <summary>
    /// P06 host (s92): many requests arrive at once. Two wrong passwords that both read the account before either writes
    /// must still count twice; a read-then-write count would lose one, and an attacker sending in pairs would get
    /// twice the guesses before the lock.
    /// </summary>
    [Fact]
    public async Task Two_wrong_passwords_at_the_same_moment_both_count_so_the_fifth_still_locks()
    {
        var id = AddUser("teacher1", GoodPassword);
        Wrong("teacher1", 3);
        _hasher.Gate = new Barrier(2);

        var results = await Task.WhenAll(
            Task.Run(() => _service.SignInAsync("teacher1", "Wrong-pass1")),
            Task.Run(() => _service.SignInAsync("teacher1", "Wrong-pass1")));

        Assert.All(results, r => Assert.Same(SignInResult.Failed, r));
        var user = Load(id);
        Assert.Equal(T0.UtcDateTime + AuthenticationService.LockoutDuration, user.LockedUntilUtc);
        Assert.Equal(0, user.FailedSignIns);   // the lock starts the next round from 0
        Assert.Single(Audit(), a => a.Action == "AccountLocked");
    }

    [Fact]
    public async Task The_fifth_wrong_password_locks_the_account_for_15_minutes()
    {
        var id = AddUser("teacher1", GoodPassword);
        Wrong("teacher1", 5);

        var user = Load(id);
        Assert.Equal(T0.UtcDateTime.AddMinutes(15), user.LockedUntilUtc);
        Assert.Equal(0, user.FailedSignIns);   // the next round after the lock starts from 0
        Assert.Contains(Audit(), r => r.Action == "AccountLocked" && r.TargetId == id.ToString());

        _clock.Advance(TimeSpan.FromMinutes(15) - TimeSpan.FromSeconds(1));
        Assert.Same(SignInResult.Failed, await _service.SignInAsync("teacher1", GoodPassword));   // right password, still locked

        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.True((await _service.SignInAsync("teacher1", GoodPassword)).Succeeded);
        Assert.Null(Load(id).LockedUntilUtc);
    }

    [Fact]
    public async Task Attempts_while_locked_neither_count_nor_extend_the_lock()
    {
        var id = AddUser("teacher1", GoodPassword);
        Wrong("teacher1", 5);
        _clock.Advance(TimeSpan.FromMinutes(10));

        Wrong("teacher1", 3);

        var user = Load(id);
        Assert.Equal(T0.UtcDateTime.AddMinutes(15), user.LockedUntilUtc);
        Assert.Equal(0, user.FailedSignIns);
        Assert.Equal(["locked", "locked", "locked"], Audit().Where(r => r.Action == "SignInFailed").TakeLast(3).Select(r => r.Details));
    }

    // ---- D-037 rehash ------------------------------------------------------------------------------

    [Fact]
    public async Task A_hash_with_weaker_settings_is_replaced_at_sign_in()
    {
        var id = AddUser("teacher1", GoodPassword);
        var before = Load(id).PasswordHash;
        _hasher.AskForRehash = true;

        Assert.True((await _service.SignInAsync("teacher1", GoodPassword)).Succeeded);

        var after = Load(id).PasswordHash;
        Assert.NotEqual(before, after);
        Assert.Equal(PasswordVerification.SucceededButRehash, _hasher.Verify(GoodPassword, after));   // same password, new value
    }

    [Fact]
    public async Task A_current_hash_is_left_alone()
    {
        var id = AddUser("teacher1", GoodPassword);
        var before = Load(id).PasswordHash;

        await _service.SignInAsync("teacher1", GoodPassword);

        Assert.Equal(before, Load(id).PasswordHash);
    }

    // ---- change password ---------------------------------------------------------------------------

    [Fact]
    public async Task Changing_the_password_needs_the_current_one()
    {
        var id = AddUser("teacher1", GoodPassword);
        var before = Load(id).PasswordHash;

        var result = await _service.ChangePasswordAsync(Self(id), "Wrong-pass1", OtherGoodPassword);

        Assert.Equal(AccountError.WrongCurrentPassword, result.Error);
        Assert.Equal(before, Load(id).PasswordHash);
        Assert.Equal(("PasswordChanged", AuditOutcome.Failed), (Audit().Last().Action, Audit().Last().Outcome));
    }

    [Fact]
    public async Task A_new_password_must_meet_the_policy_and_differ_from_the_current_one()
    {
        var id = AddUser("teacher1", GoodPassword);

        Assert.Equal(AccountError.WeakPassword, (await _service.ChangePasswordAsync(Self(id), GoodPassword, "weak")).Error);
        Assert.Equal(AccountError.SameAsCurrent, (await _service.ChangePasswordAsync(Self(id), GoodPassword, GoodPassword)).Error);
    }

    [Fact]
    public async Task A_changed_password_replaces_the_old_one_and_clears_the_must_change_flag()
    {
        var id = AddUser("student1", GoodPassword, UserStatus.Active, Role.Student);
        using (var db = _factory.Create())
        {
            db.Users.Single(u => u.Id == id).MustChangePassword = true;
            db.SaveChanges();
        }

        var result = await _service.ChangePasswordAsync(Self(id), GoodPassword, OtherGoodPassword);

        Assert.True(result.Succeeded);
        Assert.False(Load(id).MustChangePassword);
        Assert.Same(SignInResult.Failed, await _service.SignInAsync("student1", GoodPassword));
        Assert.True((await _service.SignInAsync("student1", OtherGoodPassword)).Succeeded);
        Assert.Contains(Audit(), r => r.Action == "PasswordChanged" && r.Outcome == AuditOutcome.Succeeded && r.ActorUserId == id);
    }

    [Fact]
    public async Task A_deactivated_account_cannot_change_its_password()
    {
        var id = AddUser("gone", GoodPassword, UserStatus.Deactivated);
        var before = Load(id).PasswordHash;

        // s60: the Guard reads the account as it is now, so a deactivated account is refused before the method runs.
        await Assert.ThrowsAsync<NotAuthorizedException>(() => _service.ChangePasswordAsync(Self(id), GoodPassword, OtherGoodPassword));

        Assert.Equal(before, Load(id).PasswordHash);
        Assert.Contains(Audit(), r => r.Outcome == AuditOutcome.Refused && r.ActorUserId == id && r.Details!.StartsWith("account not active", StringComparison.Ordinal));
    }

    // ---- forced change after a reset: no current password asked (the sign-in just proved it) --------

    private void SetMustChange(long id, bool value)
    {
        using var db = _factory.Create();
        db.Users.Single(u => u.Id == id).MustChangePassword = value;
        db.SaveChanges();
    }

    [Fact]
    public async Task Choosing_a_new_password_after_a_reset_replaces_it_and_clears_the_flag()
    {
        var id = AddUser("student1", GoodPassword, UserStatus.Active, Role.Student);
        SetMustChange(id, true);

        var result = await _service.ChooseNewPasswordAsync(Self(id), OtherGoodPassword);

        Assert.True(result.Succeeded);
        Assert.False(Load(id).MustChangePassword);
        Assert.Same(SignInResult.Failed, await _service.SignInAsync("student1", GoodPassword));
        Assert.True((await _service.SignInAsync("student1", OtherGoodPassword)).Succeeded);
        Assert.Contains(Audit(), r => r.Action == "PasswordChanged" && r.Outcome == AuditOutcome.Succeeded && r.ActorUserId == id);
    }

    [Fact]
    public async Task Choosing_a_new_password_without_a_current_one_is_refused_when_no_change_is_required()
    {
        var id = AddUser("teacher1", GoodPassword);   // MustChangePassword is false: the normal route needs the current password
        var before = Load(id).PasswordHash;

        var result = await _service.ChooseNewPasswordAsync(Self(id), OtherGoodPassword);

        Assert.Equal(AccountError.NotAllowed, result.Error);
        Assert.Equal(before, Load(id).PasswordHash);
    }

    [Fact]
    public async Task A_forced_new_password_must_meet_the_policy_and_differ_from_the_temporary_one()
    {
        var id = AddUser("student1", GoodPassword, UserStatus.Active, Role.Student);
        SetMustChange(id, true);

        Assert.Equal(AccountError.WeakPassword, (await _service.ChooseNewPasswordAsync(Self(id), "weak")).Error);
        Assert.Equal(AccountError.SameAsCurrent, (await _service.ChooseNewPasswordAsync(Self(id), GoodPassword)).Error);
        Assert.True(Load(id).MustChangePassword);   // still required after a refusal
    }

    [Fact]
    public async Task Nobody_signed_in_cannot_choose_a_new_password()
    {
        await Assert.ThrowsAsync<NotAuthorizedException>(() => _service.ChooseNewPasswordAsync(null, OtherGoodPassword));
    }

    [Fact]
    public async Task A_deactivated_account_cannot_choose_a_new_password()
    {
        var id = AddUser("gone", GoodPassword, UserStatus.Deactivated);
        SetMustChange(id, true);
        var before = Load(id).PasswordHash;

        await Assert.ThrowsAsync<NotAuthorizedException>(() => _service.ChooseNewPasswordAsync(Self(id), OtherGoodPassword));   // s60: refused by the Guard

        Assert.Equal(before, Load(id).PasswordHash);
    }

    // ---- end to end with the real PBKDF2 hasher: no secret anywhere in the database ----------------

    [Fact]
    public async Task With_the_real_hasher_no_password_appears_in_any_stored_row()
    {
        var service = new AuthenticationService(_factory, new Pbkdf2PasswordHasher(), _clock, new Guard(_factory, _clock));
        const string first = "Secret-First1!", second = "Secret-Second2!", wrong = "Secret-Wrong3!";

        Assert.True((await service.CreateFirstAdministratorAsync("admin", "Sample Administrator", first)).Succeeded);
        Assert.True((await service.SignInAsync("admin", first)).Succeeded);
        Assert.Same(SignInResult.Failed, await service.SignInAsync("admin", wrong));
        Assert.Same(SignInResult.Failed, await service.SignInAsync(wrong, first));   // password in the username box
        var id = Load(1).Id;
        Assert.True((await service.ChangePasswordAsync(Self(id), first, second)).Succeeded);
        Assert.True((await service.SignInAsync("admin", second)).Succeeded);

        // Every text column of every account table, read straight from the file.
        using var connection = new SqliteConnection($"Data Source={DbFile}");
        connection.Open();
        var stored = new StringBuilder();
        foreach (var table in new[] { "Users", "UserRoles", "AuditEvents", "SystemSettings", "AppEvents" })
        {
            using var command = connection.CreateCommand();
            command.CommandText = $"SELECT * FROM \"{table}\"";   // constant table names, test code only
            using var reader = command.ExecuteReader();
            while (reader.Read())
                for (var i = 0; i < reader.FieldCount; i++) stored.Append(reader.GetValue(i)).Append('|');
        }

        Assert.NotEqual(0, stored.Length);
        foreach (var secret in new[] { first, second, wrong })
            Assert.DoesNotContain(secret, stored.ToString());
    }
}
