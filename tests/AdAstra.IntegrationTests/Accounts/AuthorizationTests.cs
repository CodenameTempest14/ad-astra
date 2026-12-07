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
/// P04-04 / P04-21: the service layer is the authority (CLAUDE.md). These tests call the services directly as
/// Student, Teacher and Administrator actors, the way a UI that hid a button would NOT stop anyone, and prove that
/// administrator operations are refused, leave the data untouched and leave one <c>Refused</c> audit row.
/// Also: role combinations (D-007) and the last-active-administrator rule. Placeholder names only.
/// </summary>
[Trait("Category", "Integration")]
public sealed class AuthorizationTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 4, 8, 0, 0, TimeSpan.Zero);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "adastra-it-" + Guid.NewGuid().ToString("N"));
    private string DbFile => Path.Combine(_folder, "adastra.db");
    private readonly IAppDbContextFactory _factory;
    private readonly FakeTimeProvider _clock = new(T0);
    private readonly Guard _guard;
    private readonly AccountAdministrationService _admin;

    public AuthorizationTests()
    {
        var init = new DatabaseInitializer(DbFile, NullLogger<DatabaseInitializer>.Instance).Initialize();
        Assert.True(init.Success, init.Problem?.What);
        _factory = new AppDbContextFactory(DbFile);
        _guard = new Guard(_factory, _clock);
        _admin = new AccountAdministrationService(_factory, _guard, new Pbkdf2PasswordHasher(iterations: 1000), _clock);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private long AddUser(string username, UserStatus status, params Role[] roles)
    {
        using var db = _factory.Create();
        var user = new User { Username = username, DisplayName = "Sample " + username, PasswordHash = "FAKE$x", Status = status, CreatedUtc = T0.UtcDateTime };
        foreach (var role in roles) user.Roles.Add(new UserRole { Role = role });
        db.Users.Add(user);
        db.SaveChanges();
        return user.Id;
    }

    private Actor AdminActor(string name = "admin1") => new(AddUser(name, UserStatus.Active, Role.Teacher, Role.Administrator), new HashSet<Role> { Role.Teacher, Role.Administrator });
    private Actor TeacherActor() => new(AddUser("teacher1", UserStatus.Active, Role.Teacher), new HashSet<Role> { Role.Teacher });
    private Actor StudentActor() => new(AddUser("student1", UserStatus.Active, Role.Student), new HashSet<Role> { Role.Student });

    private User Load(long id)
    {
        using var db = _factory.Create();
        return db.Users.Single(u => u.Id == id);
    }

    private List<Role> RolesOf(long id)
    {
        using var db = _factory.Create();
        return db.UserRoles.Where(r => r.UserId == id).Select(r => r.Role).ToList().Order().ToList();   // roles are stored as text: sort by enum value in memory
    }

    private List<AuditEvent> Audit()
    {
        using var db = _factory.Create();
        return db.AuditEvents.OrderBy(a => a.Id).ToList();
    }

    // ---- Guard -------------------------------------------------------------------------------------

    [Fact]
    public async Task An_allowed_permission_passes_and_writes_nothing()
    {
        var admin = AdminActor();

        await _guard.RequireAsync(admin, Permission.ManageAccounts, "ListAccounts");

        Assert.Empty(Audit());
    }

    [Fact]
    public async Task A_refused_permission_throws_and_writes_one_Refused_audit_row()
    {
        var student = StudentActor();

        var ex = await Assert.ThrowsAsync<NotAuthorizedException>(() => _guard.RequireAsync(student, Permission.ManageBackups, "BackupNow"));

        Assert.Equal(Permission.ManageBackups, ex.Permission);
        var row = Assert.Single(Audit());
        Assert.Equal(("BackupNow", AuditOutcome.Refused, student.UserId), (row.Action, row.Outcome, row.ActorUserId));
        Assert.Contains("ManageBackups", row.Details);
        Assert.Equal(T0.UtcDateTime, row.OccurredUtc);
    }

    [Fact]
    public async Task Nobody_signed_in_is_refused_with_no_actor_on_the_audit_row()
    {
        await Assert.ThrowsAsync<NotAuthorizedException>(() => _guard.RequireAsync(null, Permission.ChangeOwnPassword, "ChangePassword"));

        var row = Assert.Single(Audit());
        Assert.Null(row.ActorUserId);
        Assert.Equal(AuditOutcome.Refused, row.Outcome);
    }

    // ---- the signed-in session ---------------------------------------------------------------------

    [Fact]
    public void The_session_holds_the_signed_in_actor_until_sign_out()
    {
        ICurrentSession session = new CurrentSession();
        Assert.Null(session.Actor);

        session.SignIn(new SignedInUser(5, "t1", "Sample Teacher", new HashSet<Role> { Role.Teacher }, false));
        Assert.Equal(5, session.Actor!.UserId);

        session.SignOut();
        Assert.Null(session.Actor);
    }

    // ---- administrator operations are refused for Student and Teacher actors -----------------------

    [Fact]
    public async Task A_student_cannot_change_roles_even_when_the_screen_would_have_hidden_the_button()
    {
        var student = StudentActor();
        var before = RolesOf(student.UserId);

        await Assert.ThrowsAsync<NotAuthorizedException>(() =>
            _admin.ChangeRolesAsync(student, student.UserId, [Role.Teacher, Role.Administrator]));

        Assert.Equal(before, RolesOf(student.UserId));
        var row = Assert.Single(Audit());
        Assert.Equal((AuditOutcome.Refused, student.UserId), (row.Outcome, row.ActorUserId));
    }

    [Fact]
    public async Task A_teacher_cannot_deactivate_an_account()
    {
        var teacher = TeacherActor();
        var victim = AddUser("student2", UserStatus.Active, Role.Student);

        await Assert.ThrowsAsync<NotAuthorizedException>(() => _admin.DeactivateAsync(teacher, victim));

        Assert.Equal(UserStatus.Active, Load(victim).Status);
        Assert.Equal(AuditOutcome.Refused, Assert.Single(Audit()).Outcome);
    }

    [Fact]
    public async Task A_teacher_cannot_reactivate_an_account()
    {
        var teacher = TeacherActor();
        var victim = AddUser("student2", UserStatus.Deactivated, Role.Student);

        await Assert.ThrowsAsync<NotAuthorizedException>(() => _admin.ReactivateAsync(teacher, victim));

        Assert.Equal(UserStatus.Deactivated, Load(victim).Status);
    }

    // ---- role changes by an administrator ----------------------------------------------------------

    [Fact]
    public async Task An_administrator_can_make_a_student_a_teacher_and_the_change_is_audited()
    {
        var admin = AdminActor();
        var student = AddUser("student2", UserStatus.Active, Role.Student);

        var result = await _admin.ChangeRolesAsync(admin, student, [Role.Teacher]);

        Assert.True(result.Succeeded);
        Assert.Equal([Role.Teacher], RolesOf(student));
        var row = Assert.Single(Audit());
        Assert.Equal(("RolesChanged", AuditOutcome.Succeeded, admin.UserId, student.ToString()), (row.Action, row.Outcome, row.ActorUserId, row.TargetId));
    }

    [Theory]
    [InlineData(new Role[0])]
    [InlineData(new[] { Role.Administrator })]
    [InlineData(new[] { Role.Student, Role.Teacher })]
    public async Task A_disallowed_role_combination_is_refused_and_nothing_changes(Role[] roles)
    {
        var admin = AdminActor();
        var student = AddUser("student2", UserStatus.Active, Role.Student);

        var result = await _admin.ChangeRolesAsync(admin, student, roles);

        Assert.Equal(AccountError.InvalidRoles, result.Error);
        Assert.Equal([Role.Student], RolesOf(student));
    }

    [Fact]
    public async Task Changing_the_roles_of_an_unknown_account_is_refused()
    {
        var admin = AdminActor();
        Assert.Equal(AccountError.UnknownAccount, (await _admin.ChangeRolesAsync(admin, 9999, [Role.Teacher])).Error);
    }

    // ---- last active administrator -----------------------------------------------------------------

    [Fact]
    public async Task The_last_active_administrator_cannot_be_deactivated()
    {
        var admin = AdminActor();

        var result = await _admin.DeactivateAsync(admin, admin.UserId);

        Assert.Equal(AccountError.LastAdministrator, result.Error);
        Assert.Equal(UserStatus.Active, Load(admin.UserId).Status);
    }

    [Fact]
    public async Task The_last_active_administrator_cannot_lose_the_role()
    {
        var admin = AdminActor();

        var result = await _admin.ChangeRolesAsync(admin, admin.UserId, [Role.Teacher]);

        Assert.Equal(AccountError.LastAdministrator, result.Error);
        Assert.Equal([Role.Teacher, Role.Administrator], RolesOf(admin.UserId));
    }

    [Fact]
    public async Task With_two_active_administrators_one_can_be_deactivated_but_not_the_second()
    {
        var first = AdminActor("admin1");
        var second = AdminActor("admin2");

        Assert.True((await _admin.DeactivateAsync(first, second.UserId)).Succeeded);
        Assert.Equal(UserStatus.Deactivated, Load(second.UserId).Status);

        Assert.Equal(AccountError.LastAdministrator, (await _admin.DeactivateAsync(first, first.UserId)).Error);
    }

    [Fact]
    public async Task A_deactivated_administrator_does_not_count_as_an_active_one()
    {
        var active = AdminActor("admin1");
        AddUser("admin2", UserStatus.Deactivated, Role.Teacher, Role.Administrator);

        Assert.Equal(AccountError.LastAdministrator, (await _admin.DeactivateAsync(active, active.UserId)).Error);
    }

    [Fact]
    public async Task A_deactivated_account_can_be_reactivated_by_an_administrator()
    {
        var admin = AdminActor();
        var gone = AddUser("student2", UserStatus.Deactivated, Role.Student);

        Assert.True((await _admin.ReactivateAsync(admin, gone)).Succeeded);

        Assert.Equal(UserStatus.Active, Load(gone).Status);
    }

    // ---- own password: the actor decides whose password changes ------------------------------------

    [Fact]
    public async Task Changing_a_password_without_being_signed_in_is_refused_and_audited()
    {
        var auth = new AuthenticationService(_factory, new FakeHasher(), _clock, _guard);

        await Assert.ThrowsAsync<NotAuthorizedException>(() => auth.ChangePasswordAsync(null, "Start-2026a", "Second-2026b"));

        Assert.Equal(AuditOutcome.Refused, Assert.Single(Audit()).Outcome);
    }

    [Fact]
    public async Task A_student_changes_only_their_own_password_the_actor_is_the_target()
    {
        var student = StudentActor();
        var other = AddUser("student2", UserStatus.Active, Role.Student);
        var hasher = new FakeHasher();
        using (var db = _factory.Create())
        {
            foreach (var u in db.Users) u.PasswordHash = hasher.Hash("Start-2026a");
            db.SaveChanges();
        }
        var otherBefore = Load(other).PasswordHash;
        var auth = new AuthenticationService(_factory, hasher, _clock, _guard);

        var result = await auth.ChangePasswordAsync(student, "Start-2026a", "Second-2026b");

        Assert.True(result.Succeeded);
        Assert.Equal(hasher.Hash("Second-2026b"), Load(student.UserId).PasswordHash);
        Assert.Equal(otherBefore, Load(other).PasswordHash);
    }

    private sealed class FakeHasher : IPasswordHasher
    {
        public string Hash(string password) => "FAKE$" + password;

        public PasswordVerification Verify(string password, string storedHash) =>
            storedHash == "FAKE$" + password ? PasswordVerification.Succeeded : PasswordVerification.Failed;
    }

    [Fact]
    public void Marking_the_password_changed_keeps_the_person_signed_in_and_only_clears_the_flag()
    {
        ICurrentSession session = new CurrentSession();
        var changes = 0;
        session.Changed += () => changes++;
        session.SignIn(new SignedInUser(7, "student1", "Sam Student", new HashSet<Role> { Role.Student }, MustChangePassword: true));

        session.MarkPasswordChanged();

        Assert.False(session.User!.MustChangePassword);
        Assert.Equal("student1", session.User.Username);
        Assert.Equal(7, session.Actor!.UserId);
        Assert.Equal(2, changes);   // sign-in + this
    }

    [Fact]
    public void Marking_the_password_changed_with_nobody_signed_in_does_nothing()
    {
        ICurrentSession session = new CurrentSession();
        session.MarkPasswordChanged();
        Assert.Null(session.User);
    }
}
