using AdAstra.Application.Data;
using AdAstra.Domain;
using AdAstra.Infrastructure.Database;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AdAstra.IntegrationTests.Database;

/// <summary>
/// P04-01: the accounts tables (DATABASE.md §2.1) on a real SQLite file. Each test proves a rule that the
/// DATABASE ITSELF enforces (key, unique, CHECK, foreign key), so a service bug or a hand-edited row can't break it.
/// Rules that span rows (role combinations, last administrator) belong to the services (P04-03a/04).
/// Placeholder names only: no real student data.
/// </summary>
[Trait("Category", "Integration")]
public sealed class AccountsSchemaTests : IDisposable
{
    private static readonly DateTime T0 = new(2026, 12, 3, 8, 0, 0, DateTimeKind.Utc);
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "adastra-it-" + Guid.NewGuid().ToString("N"));
    private string DbFile => Path.Combine(_folder, "adastra.db");
    private readonly IAppDbContextFactory _factory;

    public AccountsSchemaTests()
    {
        var init = new DatabaseInitializer(DbFile, NullLogger<DatabaseInitializer>.Instance).Initialize();
        Assert.True(init.Success, init.Problem?.What);
        _factory = new AppDbContextFactory(DbFile);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private static User NewUser(string username, params Role[] roles)
    {
        var user = new User
        {
            Username = username,
            DisplayName = "Test Person",
            PasswordHash = "PBKDF2-SHA256$1$AAAA$AAAA",   // shape only; the hasher arrives in P04-02
            CreatedUtc = T0,
        };
        foreach (var role in roles) user.Roles.Add(new UserRole { Role = role });
        return user;
    }

    private long Save(User user)
    {
        using var db = _factory.Create();
        db.Users.Add(user);
        db.SaveChanges();
        return user.Id;
    }

    [Fact]
    public void A_user_with_roles_survives_a_new_context_with_every_column_intact()
    {
        var user = NewUser("teacher.one", Role.Teacher, Role.Administrator);
        user.MustChangePassword = true;
        user.FailedSignIns = 2;
        user.LockedUntilUtc = T0.AddMinutes(15);
        user.LastSignInUtc = T0.AddDays(-1);
        user.ThemeId = "astra-light";
        var id = Save(user);

        using var db = _factory.Create();
        var back = db.Users.Include(u => u.Roles).Single(u => u.Id == id);
        Assert.Equal("teacher.one", back.Username);
        Assert.Equal(UserStatus.Active, back.Status);   // the default for a new account
        Assert.True(back.MustChangePassword);
        Assert.Equal(2, back.FailedSignIns);
        Assert.Equal(T0.AddMinutes(15), back.LockedUntilUtc);
        Assert.Equal("astra-light", back.ThemeId);
        Assert.Equal([Role.Teacher, Role.Administrator], back.Roles.Select(r => r.Role).Order());   // enum order
    }

    [Fact]
    public void Times_come_back_from_the_database_marked_as_UTC()
    {
        // SQLite stores DateTime as text without a zone; EF would hand it back as "Unspecified", and a later
        // ToUniversalTime() would then shift it by the PC's offset (+8 h in the Philippines). DATABASE.md §1: times are UTC.
        var user = NewUser("student.one", Role.Student);
        user.LockedUntilUtc = T0;
        var id = Save(user);

        using var db = _factory.Create();
        var back = db.Users.Single(u => u.Id == id);
        Assert.Equal(DateTimeKind.Utc, back.CreatedUtc.Kind);
        Assert.Equal(DateTimeKind.Utc, back.LockedUntilUtc!.Value.Kind);
    }

    [Fact]
    public void Usernames_are_unique_whatever_their_letter_case()
    {
        Save(NewUser("Teacher.One", Role.Teacher));

        var ex = Assert.Throws<DbUpdateException>(() => Save(NewUser("teacher.ONE", Role.Teacher)));
        Assert.Contains("UNIQUE", ex.InnerException!.Message);
    }

    [Fact]
    public void A_username_is_found_whatever_letter_case_the_person_types()
    {
        Save(NewUser("Teacher.One", Role.Teacher));

        using var db = _factory.Create();
        Assert.Equal("Teacher.One", db.Users.Single(u => u.Username == "TEACHER.one").Username);
    }

    [Fact]
    public void An_unknown_account_status_is_refused_by_the_database()
    {
        var user = NewUser("student.two", Role.Student);
        user.Status = (UserStatus)99;   // what a bug or a hand-edited row could write

        var ex = Assert.Throws<DbUpdateException>(() => Save(user));
        Assert.Contains("CHECK", ex.InnerException!.Message);
    }

    [Fact]
    public void An_unknown_role_is_refused_by_the_database()
    {
        var ex = Assert.Throws<DbUpdateException>(() => Save(NewUser("student.three", (Role)99)));
        Assert.Contains("CHECK", ex.InnerException!.Message);
    }

    [Fact]
    public void The_same_role_cannot_be_given_twice()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Save(NewUser("teacher.two", Role.Teacher, Role.Teacher)));
        Assert.Contains("UserRole", ex.Message);   // EF already refuses the duplicate key before SQL is sent
    }

    [Fact]
    public void A_role_for_a_user_that_does_not_exist_is_refused()
    {
        using var db = _factory.Create();
        db.UserRoles.Add(new UserRole { UserId = 999, Role = Role.Student });

        var ex = Assert.Throws<DbUpdateException>(() => db.SaveChanges());
        Assert.Contains("FOREIGN KEY", ex.InnerException!.Message);
    }

    [Fact]
    public void A_user_who_still_has_roles_cannot_be_deleted()
    {
        // Users are deactivated, never deleted (DATABASE.md §4). The database backs that up: no cascade.
        var id = Save(NewUser("teacher.three", Role.Teacher));

        using var db = _factory.Create();
        db.Users.Remove(db.Users.Single(u => u.Id == id));   // roles not loaded, so EF sends the DELETE to SQLite

        var ex = Assert.Throws<DbUpdateException>(() => db.SaveChanges());
        Assert.Contains("FOREIGN KEY", ex.InnerException!.Message);
    }

    [Fact]
    public void An_audit_event_may_have_no_actor_but_never_an_unknown_one()
    {
        using (var db = _factory.Create())
        {
            db.AuditEvents.Add(new AuditEvent { OccurredUtc = T0, Action = "SignInFailed", Outcome = AuditOutcome.Refused });
            db.SaveChanges();   // nobody signed in yet: a null actor is allowed
        }

        using (var db = _factory.Create())
        {
            db.AuditEvents.Add(new AuditEvent { OccurredUtc = T0, ActorUserId = 999, Action = "SignIn", Outcome = AuditOutcome.Succeeded });
            var ex = Assert.Throws<DbUpdateException>(() => db.SaveChanges());
            Assert.Contains("FOREIGN KEY", ex.InnerException!.Message);
        }
    }

    [Fact]
    public void An_audit_event_with_a_real_actor_and_target_is_stored()
    {
        var id = Save(NewUser("admin.one", Role.Teacher, Role.Administrator));

        using (var db = _factory.Create())
        {
            db.AuditEvents.Add(new AuditEvent
            {
                OccurredUtc = T0, ActorUserId = id, Action = "PasswordReset",
                TargetType = "User", TargetId = "42", Outcome = AuditOutcome.Succeeded, Details = "must change at next sign-in",
            });
            db.SaveChanges();
        }

        using var read = _factory.Create();
        var back = read.AuditEvents.Single();
        Assert.Equal(id, back.ActorUserId);
        Assert.Equal(AuditOutcome.Succeeded, back.Outcome);
        Assert.Equal(DateTimeKind.Utc, back.OccurredUtc.Kind);
    }

    [Fact]
    public void An_unknown_audit_outcome_is_refused_by_the_database()
    {
        using var db = _factory.Create();
        db.AuditEvents.Add(new AuditEvent { OccurredUtc = T0, Action = "SignIn", Outcome = (AuditOutcome)99 });

        var ex = Assert.Throws<DbUpdateException>(() => db.SaveChanges());
        Assert.Contains("CHECK", ex.InnerException!.Message);
    }

    [Fact]
    public void A_system_setting_key_exists_only_once()
    {
        using (var db = _factory.Create())
        {
            db.SystemSettings.Add(new SystemSetting { Key = "LockoutThreshold", Value = "5" });
            db.SaveChanges();
        }

        using (var db = _factory.Create())
        {
            db.SystemSettings.Add(new SystemSetting { Key = "LockoutThreshold", Value = "6" });
            var ex = Assert.Throws<DbUpdateException>(() => db.SaveChanges());
            Assert.Contains("UNIQUE", ex.InnerException!.Message);
        }
    }

    [Fact]
    public void The_model_has_no_change_that_is_missing_a_migration()
    {
        // Guards against editing the mapping without `dotnet ef migrations add` (the app would then run on a stale schema).
        using var db = AdAstraDbContext.ForFile(DbFile);
        Assert.False(db.Database.HasPendingModelChanges(), "The model changed but no migration was added.");
    }
}
