using AdAstra.Application.Accounts;
using AdAstra.Application.Data;
using AdAstra.Domain;
using AdAstra.Infrastructure.Database;
using AdAstra.Infrastructure.Security;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace AdAstra.IntegrationTests.Accounts;

/// <summary>
/// P04-UI-03 / P04-F01 (F-ADM-02): listing, creating, renaming and resetting accounts. The service layer is the
/// authority (CLAUDE.md): every method is refused for a non-administrator whatever the screen shows, and a refusal
/// changes nothing. Temporary passwords are made by the app (owner decision, s47) and must work, force a change at
/// the next sign-in, and never reach the audit log. Placeholder names only.
/// </summary>
[Trait("Category", "Integration")]
public sealed class AccountManagementServiceTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 4, 8, 0, 0, TimeSpan.Zero);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "adastra-it-" + Guid.NewGuid().ToString("N"));
    private string DbFile => Path.Combine(_folder, "adastra.db");
    private readonly IAppDbContextFactory _factory;
    private readonly FakeTimeProvider _clock = new(T0);
    private readonly Pbkdf2PasswordHasher _hasher = new(iterations: 1000);
    private readonly Guard _guard;
    private readonly AccountAdministrationService _admin;
    private readonly AuthenticationService _auth;

    public AccountManagementServiceTests()
    {
        var init = new DatabaseInitializer(DbFile, NullLogger<DatabaseInitializer>.Instance).Initialize();
        Assert.True(init.Success, init.Problem?.What);
        _factory = new AppDbContextFactory(DbFile);
        _guard = new Guard(_factory, _clock);
        _admin = new AccountAdministrationService(_factory, _guard, _hasher, _clock);
        _auth = new AuthenticationService(_factory, _hasher, _clock, _guard);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private long AddUser(string username, string displayName, UserStatus status, params Role[] roles)
    {
        using var db = _factory.Create();
        var user = new User { Username = username, DisplayName = displayName, PasswordHash = _hasher.Hash("Old-Password-1!"), Status = status, CreatedUtc = T0.UtcDateTime };
        foreach (var role in roles) user.Roles.Add(new UserRole { Role = role });
        db.Users.Add(user);
        db.SaveChanges();
        return user.Id;
    }

    private Actor AdminActor() => new(AddUser("admin1", "Sample Admin", UserStatus.Active, Role.Teacher, Role.Administrator), new HashSet<Role> { Role.Teacher, Role.Administrator });
    private Actor TeacherActor() => new(AddUser("teacher1", "Sample Teacher", UserStatus.Active, Role.Teacher), new HashSet<Role> { Role.Teacher });
    private Actor StudentActor() => new(AddUser("student1", "Sample Student", UserStatus.Active, Role.Student), new HashSet<Role> { Role.Student });

    private User Load(long id)
    {
        using var db = _factory.Create();
        return db.Users.Single(u => u.Id == id);
    }

    private List<Role> RolesOf(long id)
    {
        using var db = _factory.Create();
        return db.UserRoles.Where(r => r.UserId == id).Select(r => r.Role).ToList().Order().ToList();
    }

    private List<AuditEvent> Audit()
    {
        using var db = _factory.Create();
        return db.AuditEvents.OrderBy(a => a.Id).ToList();
    }

    private int UserCount()
    {
        using var db = _factory.Create();
        return db.Users.Count();
    }

    // ---- refused for everyone who is not an administrator ------------------------------------------

    [Fact]
    public async Task A_teacher_cannot_list_accounts()
    {
        var teacher = TeacherActor();

        await Assert.ThrowsAsync<NotAuthorizedException>(() => _admin.ListAsync(teacher, new AccountFilter()));

        var row = Assert.Single(Audit());
        Assert.Equal((AuditOutcome.Refused, "ListAccounts"), (row.Outcome, row.Action));
    }

    [Fact]
    public async Task A_teacher_cannot_create_an_account_even_when_the_screen_would_have_hidden_the_button()
    {
        var teacher = TeacherActor();
        var before = UserCount();

        await Assert.ThrowsAsync<NotAuthorizedException>(() => _admin.CreateAsync(teacher, "new.person", "New Person", [Role.Student]));

        Assert.Equal(before, UserCount());
        Assert.Equal(AuditOutcome.Refused, Assert.Single(Audit()).Outcome);
    }

    [Fact]
    public async Task Nobody_signed_in_cannot_create_an_account()
    {
        await Assert.ThrowsAsync<NotAuthorizedException>(() => _admin.CreateAsync(null, "new.person", "New Person", [Role.Student]));

        Assert.Equal(0, UserCount());
        Assert.Null(Assert.Single(Audit()).ActorUserId);
    }

    [Fact]
    public async Task A_student_cannot_rename_an_account()
    {
        var student = StudentActor();

        await Assert.ThrowsAsync<NotAuthorizedException>(() => _admin.UpdateDisplayNameAsync(student, student.UserId, "Changed Name"));

        Assert.Equal("Sample Student", Load(student.UserId).DisplayName);
        Assert.Equal(AuditOutcome.Refused, Assert.Single(Audit()).Outcome);
    }

    [Fact]
    public async Task A_teacher_cannot_reset_a_password_and_the_old_password_still_works()
    {
        var teacher = TeacherActor();
        var victim = AddUser("student2", "Sample Student Two", UserStatus.Active, Role.Student);
        var hashBefore = Load(victim).PasswordHash;

        await Assert.ThrowsAsync<NotAuthorizedException>(() => _admin.ResetPasswordAsync(teacher, victim));

        var after = Load(victim);
        Assert.Equal(hashBefore, after.PasswordHash);
        Assert.False(after.MustChangePassword);
        Assert.Equal(AuditOutcome.Refused, Assert.Single(Audit()).Outcome);
    }

    // ---- listing ---------------------------------------------------------------------------------

    [Fact]
    public async Task The_list_shows_every_account_by_display_name_with_roles_status_and_flags()
    {
        var admin = AdminActor();
        AddUser("zed", "Zed Student", UserStatus.Active, Role.Student);
        AddUser("amy", "Amy Teacher", UserStatus.Deactivated, Role.Teacher);

        var list = await _admin.ListAsync(admin, new AccountFilter());

        Assert.Equal(["Amy Teacher", "Sample Admin", "Zed Student"], list.Select(a => a.DisplayName));
        var amy = list[0];
        Assert.Equal(("amy", UserStatus.Deactivated), (amy.Username, amy.Status));
        Assert.Equal([Role.Teacher, Role.Administrator], list[1].Roles.Order().ToList());
        Assert.Empty(Audit());   // listing is not audited when allowed
    }

    [Fact]
    public async Task Search_matches_part_of_the_username_or_display_name_ignoring_case()
    {
        var admin = AdminActor();
        AddUser("jdoe", "Jane Doe", UserStatus.Active, Role.Teacher);
        AddUser("asmith", "Alan Smith", UserStatus.Active, Role.Teacher);

        Assert.Equal(["jdoe"], (await _admin.ListAsync(admin, new AccountFilter(Search: "DOE"))).Select(a => a.Username));
        Assert.Equal(["asmith"], (await _admin.ListAsync(admin, new AccountFilter(Search: "alan"))).Select(a => a.Username));
        Assert.Empty(await _admin.ListAsync(admin, new AccountFilter(Search: "nobody-like-this")));
    }

    [Fact]
    public async Task A_percent_sign_in_the_search_is_text_not_a_wildcard()
    {
        var admin = AdminActor();
        AddUser("p1", "Fifty Percent", UserStatus.Active, Role.Teacher);

        Assert.Empty(await _admin.ListAsync(admin, new AccountFilter(Search: "%")));
        Assert.Empty(await _admin.ListAsync(admin, new AccountFilter(Search: "_")));
    }

    [Fact]
    public async Task The_role_and_status_filters_narrow_the_list()
    {
        var admin = AdminActor();
        AddUser("s1", "Student One", UserStatus.Active, Role.Student);
        AddUser("s2", "Student Two", UserStatus.Deactivated, Role.Student);
        AddUser("t2", "Teacher Two", UserStatus.Active, Role.Teacher);

        Assert.Equal(["s1", "s2"], (await _admin.ListAsync(admin, new AccountFilter(Role: Role.Student))).Select(a => a.Username).Order());
        Assert.Equal(["s2"], (await _admin.ListAsync(admin, new AccountFilter(Status: UserStatus.Deactivated))).Select(a => a.Username));
        Assert.Equal(["admin1"], (await _admin.ListAsync(admin, new AccountFilter(Role: Role.Administrator))).Select(a => a.Username));
        Assert.Equal(["s1"], (await _admin.ListAsync(admin, new AccountFilter(Role: Role.Student, Status: UserStatus.Active))).Select(a => a.Username));
    }

    [Fact]
    public async Task An_account_is_locked_only_while_the_lock_time_is_in_the_future()
    {
        var admin = AdminActor();
        var locked = AddUser("l1", "Locked Now", UserStatus.Active, Role.Student);
        var expired = AddUser("l2", "Lock Ran Out", UserStatus.Active, Role.Student);
        using (var db = _factory.Create())
        {
            db.Users.Single(u => u.Id == locked).LockedUntilUtc = T0.UtcDateTime.AddMinutes(5);
            db.Users.Single(u => u.Id == expired).LockedUntilUtc = T0.UtcDateTime.AddMinutes(-5);
            db.SaveChanges();
        }

        var list = await _admin.ListAsync(admin, new AccountFilter(Search: "l"));

        Assert.True(list.Single(a => a.Id == locked).IsLocked);
        Assert.False(list.Single(a => a.Id == expired).IsLocked);
    }

    // ---- creating --------------------------------------------------------------------------------

    [Fact]
    public async Task Create_makes_an_active_account_whose_temporary_password_works_and_must_be_changed()
    {
        var admin = AdminActor();

        var created = await _admin.CreateAsync(admin, "  new.student  ", "  New Student  ", [Role.Student]);

        Assert.True(created.Result.Succeeded);
        Assert.NotNull(created.TemporaryPassword);
        var user = Load(created.UserId!.Value);
        Assert.Equal(("new.student", "New Student", UserStatus.Active, true), (user.Username, user.DisplayName, user.Status, user.MustChangePassword));
        Assert.Equal([Role.Student], RolesOf(user.Id));
        Assert.NotEqual(PasswordVerification.Failed, _hasher.Verify(created.TemporaryPassword!, user.PasswordHash));
        Assert.Empty(PasswordPolicy.Check(created.TemporaryPassword, 8));
        Assert.Equal(T0.UtcDateTime, user.CreatedUtc);
    }

    [Fact]
    public async Task The_new_person_can_sign_in_with_the_temporary_password_and_is_told_to_change_it()
    {
        var admin = AdminActor();
        var created = await _admin.CreateAsync(admin, "new.teacher", "New Teacher", [Role.Teacher]);

        var signIn = await _auth.SignInAsync("new.teacher", created.TemporaryPassword!);

        Assert.True(signIn.Succeeded);
        Assert.True(signIn.User!.MustChangePassword);
    }

    [Fact]
    public async Task Create_writes_one_audit_row_that_does_not_hold_the_password()
    {
        var admin = AdminActor();

        var created = await _admin.CreateAsync(admin, "new.student", "New Student", [Role.Student]);

        var row = Assert.Single(Audit());
        Assert.Equal(("AccountCreated", AuditOutcome.Succeeded, admin.UserId, "User", created.UserId!.Value.ToString()),
            (row.Action, row.Outcome, row.ActorUserId, row.TargetType, row.TargetId));
        Assert.DoesNotContain(created.TemporaryPassword!, row.Details ?? "");
        Assert.Contains("Student", row.Details);
    }

    [Theory]
    [InlineData("")]
    [InlineData("has space")]
    [InlineData("naïve")]
    public async Task Create_refuses_an_invalid_username_and_stores_nothing(string username)
    {
        var admin = AdminActor();
        var before = UserCount();

        var created = await _admin.CreateAsync(admin, username, "Someone", [Role.Student]);

        Assert.Equal(AccountError.InvalidUsername, created.Result.Error);
        Assert.Null(created.TemporaryPassword);
        Assert.Equal(before, UserCount());
    }

    [Fact]
    public async Task Create_refuses_an_empty_display_name()
    {
        var created = await _admin.CreateAsync(AdminActor(), "someone", "   ", [Role.Student]);

        Assert.Equal(AccountError.DisplayNameRequired, created.Result.Error);
    }

    [Theory]
    [InlineData("same.name")]
    [InlineData("SAME.NAME")]
    public async Task Create_refuses_a_username_that_exists_in_any_letter_case(string username)
    {
        var admin = AdminActor();
        AddUser("same.name", "Existing", UserStatus.Active, Role.Student);
        var before = UserCount();

        var created = await _admin.CreateAsync(admin, username, "Another", [Role.Student]);

        Assert.Equal(AccountError.UsernameTaken, created.Result.Error);
        Assert.Equal(before, UserCount());
    }

    [Fact]
    public async Task Create_refuses_a_deactivated_accounts_username_too()
    {
        var admin = AdminActor();
        AddUser("gone", "Left The School", UserStatus.Deactivated, Role.Student);

        Assert.Equal(AccountError.UsernameTaken, (await _admin.CreateAsync(admin, "gone", "Someone Else", [Role.Student])).Result.Error);
    }

    [Fact]
    public async Task Create_refuses_role_combinations_that_D007_does_not_allow()
    {
        var admin = AdminActor();
        var before = UserCount();

        foreach (var roles in new[] { Array.Empty<Role>(), [Role.Administrator], [Role.Student, Role.Teacher], [Role.Student, Role.Administrator] })
            Assert.Equal(AccountError.InvalidRoles, (await _admin.CreateAsync(admin, "combo", "Combo", roles)).Result.Error);

        Assert.Equal(before, UserCount());
    }

    [Fact]
    public async Task Create_accepts_Teacher_plus_Administrator()
    {
        var created = await _admin.CreateAsync(AdminActor(), "second.admin", "Second Admin", [Role.Teacher, Role.Administrator]);

        Assert.True(created.Result.Succeeded);
        Assert.Equal([Role.Teacher, Role.Administrator], RolesOf(created.UserId!.Value));
    }

    // ---- renaming --------------------------------------------------------------------------------

    [Fact]
    public async Task Rename_changes_only_the_display_name_and_is_audited()
    {
        var admin = AdminActor();
        var id = AddUser("jdoe", "Jane Doe", UserStatus.Active, Role.Teacher);
        var hash = Load(id).PasswordHash;

        var result = await _admin.UpdateDisplayNameAsync(admin, id, "  Jane Q. Doe  ");

        Assert.True(result.Succeeded);
        var user = Load(id);
        Assert.Equal(("Jane Q. Doe", "jdoe", hash), (user.DisplayName, user.Username, user.PasswordHash));
        var row = Assert.Single(Audit());
        Assert.Equal(("DisplayNameChanged", id.ToString()), (row.Action, row.TargetId));
    }

    [Fact]
    public async Task Rename_refuses_an_empty_name_and_an_unknown_account()
    {
        var admin = AdminActor();
        var id = AddUser("jdoe", "Jane Doe", UserStatus.Active, Role.Teacher);

        Assert.Equal(AccountError.DisplayNameRequired, (await _admin.UpdateDisplayNameAsync(admin, id, " ")).Error);
        Assert.Equal("Jane Doe", Load(id).DisplayName);
        Assert.Equal(AccountError.UnknownAccount, (await _admin.UpdateDisplayNameAsync(admin, 9999, "Whoever")).Error);
    }

    // ---- resetting a password --------------------------------------------------------------------

    [Fact]
    public async Task Reset_gives_a_new_temporary_password_that_works_and_must_be_changed()
    {
        var admin = AdminActor();
        var id = AddUser("jdoe", "Jane Doe", UserStatus.Active, Role.Teacher);

        var reset = await _admin.ResetPasswordAsync(admin, id);

        Assert.True(reset.Result.Succeeded);
        var user = Load(id);
        Assert.True(user.MustChangePassword);
        Assert.NotEqual(PasswordVerification.Failed, _hasher.Verify(reset.TemporaryPassword!, user.PasswordHash));
        Assert.Equal(PasswordVerification.Failed, _hasher.Verify("Old-Password-1!", user.PasswordHash));
        var signIn = await _auth.SignInAsync("jdoe", reset.TemporaryPassword!);
        Assert.True(signIn.Succeeded);
        Assert.True(signIn.User!.MustChangePassword);
    }

    [Fact]
    public async Task Reset_also_lifts_a_lockout_and_clears_the_failed_count()
    {
        var admin = AdminActor();
        var id = AddUser("jdoe", "Jane Doe", UserStatus.Active, Role.Teacher);
        using (var db = _factory.Create())
        {
            var u = db.Users.Single(x => x.Id == id);
            u.FailedSignIns = 3;
            u.LockedUntilUtc = T0.UtcDateTime.AddMinutes(10);
            db.SaveChanges();
        }

        await _admin.ResetPasswordAsync(admin, id);

        var user = Load(id);
        Assert.Equal((0, null), (user.FailedSignIns, user.LockedUntilUtc));
    }

    [Fact]
    public async Task Reset_writes_one_audit_row_without_the_password_and_two_resets_differ()
    {
        var admin = AdminActor();
        var id = AddUser("jdoe", "Jane Doe", UserStatus.Active, Role.Teacher);

        var first = await _admin.ResetPasswordAsync(admin, id);
        var second = await _admin.ResetPasswordAsync(admin, id);

        Assert.NotEqual(first.TemporaryPassword, second.TemporaryPassword);
        var rows = Audit();
        Assert.Equal(["PasswordReset", "PasswordReset"], rows.Select(r => r.Action));
        Assert.All(rows, r =>
        {
            Assert.Equal(admin.UserId, r.ActorUserId);
            Assert.Equal(id.ToString(), r.TargetId);
            Assert.DoesNotContain(first.TemporaryPassword!, r.Details ?? "");
            Assert.DoesNotContain(second.TemporaryPassword!, r.Details ?? "");
        });
    }

    [Fact]
    public async Task Reset_refuses_an_unknown_and_a_deactivated_account()
    {
        var admin = AdminActor();
        var gone = AddUser("gone", "Left", UserStatus.Deactivated, Role.Student);
        var hash = Load(gone).PasswordHash;

        var unknown = await _admin.ResetPasswordAsync(admin, 9999);
        var deactivated = await _admin.ResetPasswordAsync(admin, gone);

        Assert.Equal(AccountError.UnknownAccount, unknown.Result.Error);
        Assert.Equal(AccountError.NotAllowed, deactivated.Result.Error);
        Assert.Null(deactivated.TemporaryPassword);
        Assert.Equal(hash, Load(gone).PasswordHash);
    }

    [Fact]
    public async Task Temporary_passwords_follow_a_longer_configured_minimum()
    {
        var admin = AdminActor();
        using (var db = _factory.Create())
        {
            db.SystemSettings.Add(new SystemSetting { Key = AuthenticationService.MinimumLengthSettingKey, Value = "30" });
            db.SaveChanges();
        }

        var created = await _admin.CreateAsync(admin, "long.pw", "Long Password", [Role.Student]);

        Assert.True(created.TemporaryPassword!.Length >= 30);
        Assert.Empty(PasswordPolicy.Check(created.TemporaryPassword, 30));
    }
}
