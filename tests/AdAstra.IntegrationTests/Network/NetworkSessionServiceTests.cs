using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using AdAstra.Application.Accounts;
using AdAstra.Application.Data;
using AdAstra.Application.Network;
using AdAstra.Domain;
using AdAstra.Infrastructure.Database;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace AdAstra.IntegrationTests.Network;

/// <summary>
/// P6 plan step 4 (s92): the security core of the classroom network (D-047) on a real SQLite file.
/// Rules under test:
/// <list type="bullet">
/// <item>A student signs in through the host with the P04 rules (lockout, one generic failure D-042, audit); the audit
/// row names the lab PC. Only Student accounts may sign in from a lab PC.</item>
/// <item>The token is 32 random bytes (base64url, 43 characters); only its SHA-256 is stored, the token itself nowhere.</item>
/// <item>The expiry slides with use (<see cref="NetworkSessionService.IdleTimeout"/>) and never passes
/// <see cref="NetworkSessionService.MaxLifetime"/> from the sign-in. Times from TimeProvider (D-030).</item>
/// <item>A session is bound to its lab PC: the token from another lab PC is refused and burned.</item>
/// <item>One open session per student: signing in again ends the earlier one.</item>
/// <item>A lab PC is registered at its first SUCCESSFUL sign-in; a blocked one refuses sign-ins and its open sessions.</item>
/// </list>
/// Placeholder names only: no real student data.
/// </summary>
[Trait("Category", "Integration")]
public sealed class NetworkSessionServiceTests : IDisposable
{
    private const string StudentPassword = "Student-2026a";
    private const string Pc = "LAB-07";
    private static readonly DateTimeOffset T0 = new(2026, 12, 15, 8, 0, 0, TimeSpan.Zero);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "adastra-it-" + Guid.NewGuid().ToString("N"));
    private string DbFile => Path.Combine(_folder, "adastra.db");
    private readonly IAppDbContextFactory _factory;
    private readonly FakeTimeProvider _clock = new(T0);
    private readonly FakeHasher _hasher = new();
    private readonly Guard _guard;
    private readonly NetworkSessionService _sessions;
    private readonly LabPcService _labPcs;
    private readonly long _student;

    public NetworkSessionServiceTests()
    {
        var init = new DatabaseInitializer(DbFile, NullLogger<DatabaseInitializer>.Instance).Initialize();
        Assert.True(init.Success, init.Problem?.What);
        _factory = new AppDbContextFactory(DbFile);
        _guard = new Guard(_factory, _clock);
        _sessions = new NetworkSessionService(_factory, new AuthenticationService(_factory, _hasher, _clock, _guard), _clock);
        _labPcs = new LabPcService(_factory, _guard, _clock);
        _student = AddUser("student1", StudentPassword, Role.Student);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    // ---- helpers -----------------------------------------------------------------------------------

    /// <summary>A fast stand-in for PBKDF2. <see cref="Gate"/>, when set, holds every Verify until the other request arrives.</summary>
    private sealed class FakeHasher : IPasswordHasher
    {
        public int VerifyCalls;
        public Barrier? Gate;

        public string Hash(string password) => "FAKE$" + Hex(password);

        public PasswordVerification Verify(string password, string storedHash)
        {
            Interlocked.Increment(ref VerifyCalls);
            Gate?.SignalAndWait(TimeSpan.FromSeconds(10));
            return storedHash == "FAKE$" + Hex(password) ? PasswordVerification.Succeeded : PasswordVerification.Failed;
        }

        private static string Hex(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
    }

    private long AddUser(string username, string password, params Role[] roles)
    {
        using var db = _factory.Create();
        var user = new User
        {
            Username = username,
            DisplayName = "Sample " + username,
            PasswordHash = _hasher.Hash(password),
            CreatedUtc = T0.UtcDateTime,
        };
        foreach (var role in roles) user.Roles.Add(new UserRole { Role = role });
        db.Users.Add(user);
        db.SaveChanges();
        return user.Id;
    }

    private Actor Self(long id)
    {
        using var db = _factory.Create();
        return new Actor(id, db.UserRoles.Where(r => r.UserId == id).Select(r => r.Role).ToHashSet());
    }

    /// <summary>The hash computed here, not by the service: a service that hashes wrongly cannot agree with itself.</summary>
    private static string Sha256Hex(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    private List<ClientSession> SessionRows()
    {
        using var db = _factory.Create();
        return db.ClientSessions.AsNoTracking().OrderBy(s => s.Id).ToList();
    }

    private List<LabPc> LabPcRows()
    {
        using var db = _factory.Create();
        return db.LabPcs.AsNoTracking().OrderBy(p => p.Id).ToList();
    }

    private List<AuditEvent> Audit()
    {
        using var db = _factory.Create();
        return db.AuditEvents.AsNoTracking().OrderBy(e => e.Id).ToList();
    }

    private User LoadUser(long id)
    {
        using var db = _factory.Create();
        return db.Users.AsNoTracking().Single(u => u.Id == id);
    }

    private Task<NetworkSignInResult> SignIn(string username = "student1", string password = StudentPassword, string labPc = Pc) =>
        _sessions.SignInAsync(new SignInRequest(username, password, labPc));

    private async Task<string> SignedInToken(string username = "student1", string labPc = Pc)
    {
        var result = await SignIn(username, StudentPassword, labPc);
        Assert.True(result.Succeeded, result.Error?.ToString());
        return result.Token!;
    }

    private void Advance(TimeSpan by) => _clock.Advance(by);

    private void Deactivate(long userId)
    {
        using var db = _factory.Create();
        db.Users.Single(u => u.Id == userId).Status = UserStatus.Deactivated;
        db.SaveChanges();
    }

    // ---- sign-in and the token ----------------------------------------------------------------------

    [Fact]
    public async Task A_student_signs_in_and_gets_a_random_token_of_32_bytes()
    {
        var result = await SignIn();

        Assert.True(result.Succeeded);
        Assert.Matches(new Regex("^[A-Za-z0-9_-]{43}$"), result.Token!);   // 32 bytes in base64url, no padding
        Assert.Equal(_student, result.User!.UserId);
        Assert.Equal("Sample student1", result.User.DisplayName);
        Assert.Equal(T0.UtcDateTime + NetworkSessionService.IdleTimeout, result.ExpiresUtc);
    }

    [Fact]
    public async Task Two_sign_ins_never_get_the_same_token()
    {
        AddUser("student2", StudentPassword, Role.Student);

        var first = await SignedInToken();
        var second = await SignedInToken("student2");

        Assert.NotEqual(first, second);
    }

    [Fact]
    public async Task Only_the_sha256_of_the_token_is_stored_and_the_token_itself_is_nowhere()
    {
        var token = await SignedInToken();

        var row = Assert.Single(SessionRows());
        Assert.Equal(Sha256Hex(token), row.TokenHash);
        Assert.Equal(_student, row.UserId);
        Assert.Equal(T0.UtcDateTime, row.CreatedUtc);
        Assert.Equal(T0.UtcDateTime, row.LastUsedUtc);
        Assert.Null(row.EndedUtc);

        // Every text column of every table, read as bytes: the token is in none of them.
        var raw = File.ReadAllBytes(DbFile);
        Assert.Equal(-1, raw.AsSpan().IndexOf(Encoding.UTF8.GetBytes(token)));
        Assert.DoesNotContain(Audit(), a => (a.Details ?? "").Contains(token, StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_token_authenticates_as_the_student_with_the_roles_of_the_account_now()
    {
        var token = await SignedInToken();

        var actor = await _sessions.AuthenticateAsync(token, Pc);

        Assert.NotNull(actor);
        Assert.Equal(_student, actor.UserId);
        Assert.Equal([Role.Student], actor.Roles);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-token")]
    public async Task A_missing_or_unknown_token_is_refused(string? token)
    {
        await SignedInToken();

        Assert.Null(await _sessions.AuthenticateAsync(token, Pc));
    }

    [Fact]
    public async Task A_token_whose_last_character_changed_is_refused()
    {
        var token = await SignedInToken();
        var forged = token[..^1] + (token[^1] == 'A' ? 'B' : 'A');

        Assert.Null(await _sessions.AuthenticateAsync(forged, Pc));
    }

    // ---- expiry --------------------------------------------------------------------------------------

    [Fact]
    public async Task An_unused_session_expires_after_the_idle_timeout()
    {
        var token = await SignedInToken();

        Advance(NetworkSessionService.IdleTimeout - TimeSpan.FromSeconds(1));
        Assert.NotNull(await _sessions.AuthenticateAsync(token, Pc));   // used: the expiry moves on

        Advance(NetworkSessionService.IdleTimeout);   // exactly the timeout since the last use
        Assert.Null(await _sessions.AuthenticateAsync(token, Pc));
    }

    [Fact]
    public async Task Each_use_moves_the_expiry_to_the_idle_timeout_from_now()
    {
        var token = await SignedInToken();
        Advance(TimeSpan.FromMinutes(50));

        Assert.NotNull(await _sessions.AuthenticateAsync(token, Pc));

        var row = Assert.Single(SessionRows());
        var now = T0.UtcDateTime + TimeSpan.FromMinutes(50);
        Assert.Equal(now, row.LastUsedUtc);
        Assert.Equal(now + NetworkSessionService.IdleTimeout, row.ExpiresUtc);

        Advance(TimeSpan.FromMinutes(50));   // 100 minutes after the sign-in, 50 after the last use
        Assert.NotNull(await _sessions.AuthenticateAsync(token, Pc));
    }

    [Fact]
    public async Task A_session_in_constant_use_still_ends_at_the_maximum_lifetime()
    {
        var token = await SignedInToken();
        var end = T0.UtcDateTime + NetworkSessionService.MaxLifetime;

        var step = TimeSpan.FromMinutes(30);
        while (_clock.GetUtcNow().UtcDateTime + step < end)
        {
            Advance(step);
            Assert.NotNull(await _sessions.AuthenticateAsync(token, Pc));
            Assert.True(Assert.Single(SessionRows()).ExpiresUtc <= end);
        }

        Advance(end - _clock.GetUtcNow().UtcDateTime);
        Assert.Null(await _sessions.AuthenticateAsync(token, Pc));
    }

    // ---- bound to the lab PC -------------------------------------------------------------------------

    [Fact]
    public async Task The_lab_pc_name_is_matched_without_regard_to_letter_case()
    {
        var token = await SignedInToken();

        Assert.NotNull(await _sessions.AuthenticateAsync(token, "lab-07"));
    }

    [Fact]
    public async Task A_token_sent_from_another_lab_pc_is_refused_burned_and_audited()
    {
        var token = await SignedInToken();

        Assert.Null(await _sessions.AuthenticateAsync(token, "LAB-08"));

        Assert.Null(await _sessions.AuthenticateAsync(token, Pc));   // burned: not even its own PC may use it now
        Assert.Equal(T0.UtcDateTime, Assert.Single(SessionRows()).EndedUtc);
        var row = Audit()[^1];
        Assert.Equal(("SessionRefused", AuditOutcome.Refused, (long?)_student), (row.Action, row.Outcome, row.ActorUserId));
        Assert.Contains("LAB-08", row.Details);
        Assert.Contains(Pc, row.Details);
    }

    [Fact]
    public async Task A_token_with_an_invalid_lab_pc_name_is_refused()
    {
        var token = await SignedInToken();

        Assert.Null(await _sessions.AuthenticateAsync(token, null));
        Assert.Null(await _sessions.AuthenticateAsync(token, "LAB 07"));
    }

    // ---- one session per student, sign-out, the account now -----------------------------------------

    [Fact]
    public async Task Signing_in_again_ends_the_earlier_session_of_the_same_student()
    {
        var first = await SignedInToken();
        Advance(TimeSpan.FromMinutes(1));

        var second = await SignedInToken(labPc: "LAB-08");

        Assert.Null(await _sessions.AuthenticateAsync(first, Pc));
        Assert.NotNull(await _sessions.AuthenticateAsync(second, "LAB-08"));
        Assert.Equal(T0.UtcDateTime + TimeSpan.FromMinutes(1), SessionRows()[0].EndedUtc);
    }

    [Fact]
    public async Task Another_students_session_is_left_alone()
    {
        AddUser("student2", StudentPassword, Role.Student);
        var mine = await SignedInToken();

        await SignedInToken("student2", "LAB-08");

        Assert.NotNull(await _sessions.AuthenticateAsync(mine, Pc));
    }

    [Fact]
    public async Task Sign_out_ends_the_session_and_is_audited()
    {
        var token = await SignedInToken();
        Advance(TimeSpan.FromMinutes(5));

        Assert.True(await _sessions.SignOutAsync(token, Pc));

        Assert.Null(await _sessions.AuthenticateAsync(token, Pc));
        Assert.Equal(T0.UtcDateTime + TimeSpan.FromMinutes(5), Assert.Single(SessionRows()).EndedUtc);
        var row = Audit()[^1];
        Assert.Equal(("SignOut", AuditOutcome.Succeeded, (long?)_student), (row.Action, row.Outcome, row.ActorUserId));
    }

    [Fact]
    public async Task Sign_out_with_an_unknown_token_or_from_another_lab_pc_does_nothing()
    {
        var token = await SignedInToken();

        Assert.False(await _sessions.SignOutAsync("not-a-token", Pc));
        Assert.False(await _sessions.SignOutAsync(token, "LAB-08"));

        Assert.Null(Assert.Single(SessionRows()).EndedUtc);
    }

    [Fact]
    public async Task A_student_deactivated_after_signing_in_is_refused_at_the_next_request()
    {
        var token = await SignedInToken();

        Deactivate(_student);

        Assert.Null(await _sessions.AuthenticateAsync(token, Pc));
    }

    [Fact]
    public async Task Use_of_a_session_marks_the_lab_pc_as_seen()
    {
        var token = await SignedInToken();
        Advance(TimeSpan.FromMinutes(7));

        await _sessions.AuthenticateAsync(token, Pc);

        Assert.Equal(T0.UtcDateTime + TimeSpan.FromMinutes(7), Assert.Single(LabPcRows()).LastSeenUtc);
    }

    // ---- refusals: one answer for every account reason (D-042) --------------------------------------

    public static TheoryData<string> AccountFailures() => ["unknown username", "wrong password", "deactivated", "locked", "teacher account"];

    [Theory]
    [MemberData(nameof(AccountFailures))]
    public async Task Every_account_failure_gets_the_same_answer_and_creates_no_session_and_no_lab_pc(string reason)
    {
        AddUser("teacher1", "Teacher-2026a", Role.Teacher);
        var (username, password) = reason switch
        {
            "unknown username" => ("nobody1", StudentPassword),
            "wrong password" => ("student1", "Wrong-2026z"),
            "teacher account" => ("teacher1", "Teacher-2026a"),
            _ => ("student1", StudentPassword),
        };
        if (reason == "deactivated") Deactivate(_student);
        if (reason == "locked")
        {
            using var db = _factory.Create();
            db.Users.Single(u => u.Id == _student).LockedUntilUtc = T0.UtcDateTime + TimeSpan.FromMinutes(10);
            db.SaveChanges();
        }

        var result = await SignIn(username, password);

        Assert.Same(NetworkSignInResult.Failed, result);
        Assert.Empty(SessionRows());
        Assert.Empty(LabPcRows());
    }

    [Fact]
    public async Task A_teacher_with_the_right_password_is_refused_without_counting_a_failure_and_the_reason_is_audited()
    {
        var teacher = AddUser("teacher1", "Teacher-2026a", Role.Teacher);

        Assert.Same(NetworkSignInResult.Failed, await SignIn("teacher1", "Teacher-2026a"));

        Assert.Equal(0, LoadUser(teacher).FailedSignIns);
        Assert.Null(LoadUser(teacher).LastSignInUtc);
        var row = Audit()[^1];
        Assert.Equal(("SignInFailed", AuditOutcome.Failed, (long?)null), (row.Action, row.Outcome, row.ActorUserId));
        Assert.Contains("not a student account", row.Details);
        Assert.Contains(Pc, row.Details);
    }

    [Fact]
    public async Task Five_wrong_passwords_from_a_lab_pc_lock_the_account_as_on_the_desktop()
    {
        for (var i = 0; i < AuthenticationService.MaxFailedSignIns; i++)
            Assert.Same(NetworkSignInResult.Failed, await SignIn(password: "Wrong-2026z"));

        Assert.Same(NetworkSignInResult.Failed, await SignIn());   // right password, but locked
        Assert.Equal(T0.UtcDateTime + AuthenticationService.LockoutDuration, LoadUser(_student).LockedUntilUtc);
        Assert.Contains(Audit(), a => a.Action == "AccountLocked");
    }

    [Fact]
    public async Task Every_sign_in_audit_row_names_the_lab_pc()
    {
        await SignIn(password: "Wrong-2026z");
        await SignIn();

        var rows = Audit().Where(a => a.Action is "SignIn" or "SignInFailed").ToList();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, r => Assert.Contains("lab PC " + Pc, r.Details));
        Assert.Equal(("SignIn", (long?)_student), (rows[1].Action, rows[1].ActorUserId));
    }

    // ---- a reset password (s92 decision 12, owner 2026-12-15): change it at the teacher's PC first ------------

    private void MustChangePassword(long userId, int failedSignIns = 0)
    {
        using var db = _factory.Create();
        var user = db.Users.Single(u => u.Id == userId);
        user.MustChangePassword = true;
        user.FailedSignIns = failedSignIns;
        db.SaveChanges();
    }

    [Fact]
    public async Task A_student_whose_password_was_reset_gets_its_own_answer_after_the_right_password_and_no_session()
    {
        MustChangePassword(_student);

        var result = await SignIn();

        Assert.Same(NetworkSignInResult.PasswordChangeRequired, result);
        Assert.False(result.Succeeded);
        Assert.Null(result.Token);
        Assert.Empty(SessionRows());
        Assert.Empty(LabPcRows());   // a lab PC is registered only at a sign-in that succeeds
    }

    [Fact]
    public async Task The_reset_refusal_is_audited_with_the_lab_pc_and_leaves_the_account_as_it_was()
    {
        MustChangePassword(_student, failedSignIns: 2);

        await SignIn();

        var user = LoadUser(_student);
        Assert.Equal(2, user.FailedSignIns);      // a right password is not a guess: nothing counted ...
        Assert.Null(user.LastSignInUtc);          // ... and it is not a sign-in either: nothing reset or stamped
        Assert.True(user.MustChangePassword);
        var row = Assert.Single(Audit(), a => a.Action is "SignIn" or "SignInFailed");
        Assert.Equal(("SignInFailed", AuditOutcome.Refused, (long?)null, _student.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            (row.Action, row.Outcome, row.ActorUserId, row.TargetId));
        Assert.Contains("password change required", row.Details);
        Assert.Contains("lab PC " + Pc, row.Details);
    }

    /// <summary>The reset answer must not tell a guesser anything: every other reason still gets the one generic answer.</summary>
    [Theory]
    [MemberData(nameof(AccountFailures))]
    public async Task A_reset_account_still_gets_the_generic_answer_for_every_other_reason(string reason)
    {
        var teacher = AddUser("teacher1", "Teacher-2026a", Role.Teacher);
        MustChangePassword(_student);
        MustChangePassword(teacher);
        var (username, password) = reason switch
        {
            "unknown username" => ("nobody1", StudentPassword),
            "wrong password" => ("student1", "Wrong-2026z"),
            "teacher account" => ("teacher1", "Teacher-2026a"),
            _ => ("student1", StudentPassword),
        };
        if (reason == "deactivated") Deactivate(_student);
        if (reason == "locked")
        {
            using var db = _factory.Create();
            db.Users.Single(u => u.Id == _student).LockedUntilUtc = T0.UtcDateTime + TimeSpan.FromMinutes(10);
            db.SaveChanges();
        }

        Assert.Same(NetworkSignInResult.Failed, await SignIn(username, password));
    }

    [Fact]
    public async Task A_wrong_password_on_a_reset_account_is_still_counted()
    {
        MustChangePassword(_student);

        await SignIn(password: "Wrong-2026z");

        Assert.Equal(1, LoadUser(_student).FailedSignIns);
    }

    [Fact]
    public async Task Once_the_password_is_changed_the_lab_sign_in_works()
    {
        MustChangePassword(_student);
        Assert.Same(NetworkSignInResult.PasswordChangeRequired, await SignIn());

        var auth = new AuthenticationService(_factory, _hasher, _clock, _guard);
        Assert.True((await auth.ChooseNewPasswordAsync(Self(_student), "Changed-2026b")).Succeeded);   // at the teacher's PC

        Assert.True((await SignIn(password: "Changed-2026b")).Succeeded);
    }

    [Fact]
    public async Task The_desktop_sign_in_of_a_reset_account_is_unchanged()
    {
        MustChangePassword(_student);
        var auth = new AuthenticationService(_factory, _hasher, _clock, _guard);

        var result = await auth.SignInAsync("student1", StudentPassword);

        Assert.True(result.Succeeded);   // the desktop then shows the forced change dialog (P04)
        Assert.True(result.User!.MustChangePassword);
    }

    // ---- lab PCs: name rule, registration, blocking -----------------------------------------------------

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("LAB 07")]
    [InlineData("<script>")]
    [InlineData("LAB-07\nInjected")]
    [InlineData("-LAB")]
    [InlineData("ÄLAB")]
    public async Task An_invalid_lab_pc_name_is_refused_before_any_account_is_looked_up(string name)
    {
        var result = await SignIn(labPc: name);

        Assert.Same(NetworkSignInResult.InvalidLabPc, result);
        Assert.Equal(0, _hasher.VerifyCalls);
        Assert.Empty(LabPcRows());
        Assert.Empty(SessionRows());
    }

    [Fact]
    public void The_lab_pc_name_rule_accepts_windows_style_names_up_to_63_characters()
    {
        Assert.True(LabPcName.IsValid("LAB-07"));
        Assert.True(LabPcName.IsValid("a"));
        Assert.True(LabPcName.IsValid("Lab_PC.room2"));
        Assert.True(LabPcName.IsValid(new string('A', LabPcName.MaxLength)));
        Assert.False(LabPcName.IsValid(new string('A', LabPcName.MaxLength + 1)));
        Assert.False(LabPcName.IsValid(null));
    }

    [Fact]
    public async Task A_lab_pc_is_registered_at_its_first_successful_sign_in_and_reused_after()
    {
        Advance(TimeSpan.FromMinutes(3));
        await SignedInToken();
        AddUser("student2", StudentPassword, Role.Student);
        await SignedInToken("student2", "lab-07");   // the same PC, other letter case

        var pc = Assert.Single(LabPcRows());
        Assert.Equal(Pc, pc.Name);
        Assert.Equal(T0.UtcDateTime + TimeSpan.FromMinutes(3), pc.RegisteredUtc);
        Assert.False(pc.IsBlocked);
        Assert.All(SessionRows(), s => Assert.Equal(pc.Id, s.LabPcId));
    }

    [Fact]
    public async Task Two_students_signing_in_at_the_same_moment_on_a_new_lab_pc_make_one_row_and_two_sessions()
    {
        AddUser("student2", StudentPassword, Role.Student);
        _hasher.Gate = new Barrier(2);   // both requests are past the password check before either registers the PC

        var results = await Task.WhenAll(
            Task.Run(() => SignIn("student1")),
            Task.Run(() => SignIn("student2")));

        Assert.All(results, r => Assert.True(r.Succeeded, r.Error?.ToString()));
        Assert.Single(LabPcRows());
        Assert.Equal(2, SessionRows().Count);
    }

    [Fact]
    public async Task A_blocked_lab_pc_refuses_sign_ins_without_touching_the_account()
    {
        var admin = Self(AddUser("admin1", "Admin-2026a", Role.Teacher, Role.Administrator));
        await SignedInToken();
        var pcId = Assert.Single(LabPcRows()).Id;
        Assert.True(await _labPcs.SetBlockedAsync(admin, pcId, blocked: true));
        var verifiesBefore = _hasher.VerifyCalls;

        Assert.Same(NetworkSignInResult.LabPcBlocked, await SignIn());
        Assert.Same(NetworkSignInResult.LabPcBlocked, await SignIn(password: "Wrong-2026z"));   // same answer: no password oracle

        Assert.Equal(verifiesBefore, _hasher.VerifyCalls);
        Assert.Equal(0, LoadUser(_student).FailedSignIns);
        Assert.Equal("NetworkSignInRefused", Audit()[^1].Action);
    }

    [Fact]
    public async Task Blocking_a_lab_pc_ends_its_open_sessions_and_unblocking_does_not_revive_them()
    {
        var admin = Self(AddUser("admin1", "Admin-2026a", Role.Teacher, Role.Administrator));
        var token = await SignedInToken();
        var pcId = Assert.Single(LabPcRows()).Id;
        Advance(TimeSpan.FromMinutes(2));

        Assert.True(await _labPcs.SetBlockedAsync(admin, pcId, blocked: true));
        Assert.Null(await _sessions.AuthenticateAsync(token, Pc));
        Assert.Equal(T0.UtcDateTime + TimeSpan.FromMinutes(2), Assert.Single(SessionRows()).EndedUtc);

        Assert.True(await _labPcs.SetBlockedAsync(admin, pcId, blocked: false));
        Assert.Null(await _sessions.AuthenticateAsync(token, Pc));
        Assert.True((await SignIn()).Succeeded);   // a new sign-in works again

        var actions = Audit().Select(a => a.Action).ToList();
        Assert.Contains("LabPcBlocked", actions);
        Assert.Contains("LabPcUnblocked", actions);
    }

    [Fact]
    public async Task A_session_on_a_lab_pc_blocked_directly_in_the_database_is_refused()
    {
        var token = await SignedInToken();
        using (var db = _factory.Create())
        {
            db.LabPcs.Single().IsBlocked = true;   // the flag alone, no ended session: Authenticate must check it too
            db.SaveChanges();
        }

        Assert.Null(await _sessions.AuthenticateAsync(token, Pc));
    }

    [Fact]
    public async Task The_lab_pc_list_shows_each_pc_with_its_open_sessions()
    {
        var admin = Self(AddUser("admin1", "Admin-2026a", Role.Teacher, Role.Administrator));
        AddUser("student2", StudentPassword, Role.Student);
        await SignedInToken();
        var signedOut = await SignedInToken("student2", "LAB-08");
        await _sessions.SignOutAsync(signedOut, "LAB-08");

        var list = await _labPcs.ListAsync(admin);

        Assert.Equal(["LAB-07", "LAB-08"], list.Select(p => p.Name));
        Assert.Equal([1, 0], list.Select(p => p.OpenSessions));
        Assert.All(list, p => Assert.False(p.IsBlocked));
    }

    [Fact]
    public async Task Blocking_an_unknown_lab_pc_answers_false()
    {
        var admin = Self(AddUser("admin1", "Admin-2026a", Role.Teacher, Role.Administrator));

        Assert.False(await _labPcs.SetBlockedAsync(admin, 999, blocked: true));
    }
}
