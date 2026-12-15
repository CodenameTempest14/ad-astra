using System.Globalization;
using AdAstra.Application.Data;
using AdAstra.Domain;
using Microsoft.EntityFrameworkCore;

namespace AdAstra.Application.Accounts;

// P04-03a / P04-04: who is acting, what each role may do, and the check every service method starts with.
// The service layer is the authority: hiding a button is not security (CLAUDE.md), and the P06 host checks the
// same Actor for every request that arrives over the network.

/// <summary>Something a person may be allowed to do. Services name the permission they need; roles grant them.</summary>
public enum Permission
{
    /// <summary>Change the password of the account you are signed in with. Every role has it.</summary>
    ChangeOwnPassword,
    ManageAccounts,
    ManageSystemSettings,
    ManageBackups,
    ManageAcademicStructure,
    ImportClassLists,
    ViewAuditLog,

    /// <summary>See the sections you are assigned to and the students in them (F-TCH-02). Teachers have it; an Administrator is always also a Teacher (D-007).</summary>
    ViewOwnClasses,

    /// <summary>Create, edit and delete your own questions and their test cases (P05, F-TCH-04).</summary>
    ManageQuestions,

    /// <summary>Create, edit, schedule and delete your own assessments (P05, F-TCH-08).</summary>
    ManageAssessments,

    /// <summary>Move your own assessment from Draft to Published (P05-04). Separate from editing so the step can be audited and, later, restricted.</summary>
    PublishAssessment,

    /// <summary>Browse your own questions and the ones other teachers shared (F-TCH-03).</summary>
    ViewQuestionBank,

    /// <summary>See the lab PCs known to the host and block or unblock one (P06, F-ADM-15). Administrators only.</summary>
    ManageLabPcs,

    /// <summary>
    /// See and take the assessments given to your own classes from a lab PC (P06, F-PLT-04). Students only: a teacher
    /// tries an assessment through the preview (P05-UI-06), never as a student.
    /// </summary>
    TakeAssessments,
}

/// <summary>The role combinations an account may hold (D-007) and the permission each role grants.</summary>
public static class RoleRules
{
    /// <summary>Student alone, Teacher, or Teacher + Administrator. Anything else (none, Administrator alone, Student + another) is refused.</summary>
    public static bool IsAllowedCombination(IEnumerable<Role> roles)
    {
        var set = roles.ToHashSet();
        return set.SetEquals([Role.Student])
            || set.SetEquals([Role.Teacher])
            || set.SetEquals([Role.Teacher, Role.Administrator]);
    }

    private static readonly IReadOnlySet<Permission> StudentPermissions = new HashSet<Permission>
    {
        Permission.ChangeOwnPassword,
        Permission.TakeAssessments,
    };

    // Marking permissions arrive with the phase that builds them.
    private static readonly IReadOnlySet<Permission> TeacherPermissions = new HashSet<Permission>
    {
        Permission.ChangeOwnPassword,
        Permission.ViewOwnClasses,
        Permission.ManageQuestions,
        Permission.ManageAssessments,
        Permission.PublishAssessment,
        Permission.ViewQuestionBank,
    };

    private static readonly IReadOnlySet<Permission> AdministratorPermissions = new HashSet<Permission>
    {
        Permission.ChangeOwnPassword,
        Permission.ManageAccounts,
        Permission.ManageSystemSettings,
        Permission.ManageBackups,
        Permission.ManageAcademicStructure,
        Permission.ImportClassLists,
        Permission.ViewAuditLog,
        Permission.ManageLabPcs,
    };

    /// <summary>The word the sidebar shows under the name: the highest role the account holds.</summary>
    public static string Label(IReadOnlySet<Role> roles) =>
        roles.Contains(Role.Administrator) ? "Administrator" : roles.Contains(Role.Teacher) ? "Teacher" : "Student";

    public static bool Grants(Role role, Permission permission) => role switch
    {
        Role.Student => StudentPermissions.Contains(permission),
        Role.Teacher => TeacherPermissions.Contains(permission),
        Role.Administrator => AdministratorPermissions.Contains(permission),
        _ => false,
    };
}

/// <summary>Who is acting: a user id and the roles they held at sign-in. Made from <see cref="SignedInUser"/>.</summary>
public sealed record Actor(long UserId, IReadOnlySet<Role> Roles)
{
    public static Actor From(SignedInUser user) => new(user.UserId, user.Roles);

    public bool Can(Permission permission) => Roles.Any(role => RoleRules.Grants(role, permission));
}

/// <summary>Thrown by <see cref="Guard"/> when the actor lacks a permission. The refusal is already in the audit log.</summary>
public sealed class NotAuthorizedException(Permission permission)
    : Exception($"Not allowed: the {permission} permission is required.")
{
    public Permission Permission { get; } = permission;
}

/// <summary>The signed-in person of this app instance. One per desktop app; the P06 host builds an Actor per request instead.</summary>
public interface ICurrentSession
{
    /// <summary>Null = nobody is signed in.</summary>
    Actor? Actor { get; }

    /// <summary>Who is signed in (name and roles, for the sidebar); null = nobody. Always in step with <see cref="Actor"/>.</summary>
    SignedInUser? User { get; }

    /// <summary>Raised after someone signed in or out. The theme service listens: the theme follows the account (P04-09).</summary>
    event Action? Changed;

    void SignIn(SignedInUser user);

    void SignOut();

    /// <summary>The signed-in person chose their own password (forced change after a reset): the session stops asking for it.</summary>
    void MarkPasswordChanged();
}

public sealed class CurrentSession : ICurrentSession
{
    private volatile SignedInUser? _user;

    public SignedInUser? User => _user;

    public Actor? Actor => _user is null ? null : Accounts.Actor.From(_user);

    public event Action? Changed;

    public void SignIn(SignedInUser user)
    {
        _user = user;
        Changed?.Invoke();
    }

    public void SignOut()
    {
        _user = null;
        Changed?.Invoke();
    }

    public void MarkPasswordChanged()
    {
        var user = _user;
        if (user is null) return;
        _user = user with { MustChangePassword = false };
        Changed?.Invoke();
    }
}

/// <summary>
/// The check every service method starts with: <c>await guard.RequireAsync(actor, Permission.X, "Action")</c>.
/// A refusal writes one <c>Refused</c> audit row (actor, action, the missing permission; nothing secret) and throws
/// <see cref="NotAuthorizedException"/>. It is a service, not a static method, because the audit row needs the database.
/// The permission is decided by the account as it is NOW in the database (active, and its current roles), not by the
/// roles the actor carried since sign-in (s60, P04-21): someone deactivated or demoted while signed in loses the rights
/// at their next action, and an actor made up in code cannot claim roles its account does not have.
/// </summary>
public sealed class Guard(IAppDbContextFactory factory, TimeProvider clock)
{
    public async Task RequireAsync(Actor? actor, Permission permission, string action)
    {
        using var db = factory.Create();
        string reason;
        long? auditActor = null;
        if (actor is null)
        {
            reason = "nobody signed in";
        }
        else
        {
            var account = await db.Users.AsNoTracking()
                .Where(u => u.Id == actor.UserId)
                .Select(u => new { u.Status, Roles = u.Roles.Select(r => r.Role).ToList() })
                .SingleOrDefaultAsync();
            if (account is null)
            {
                reason = $"no account {actor.UserId}";   // cannot be stored as the actor: the column is a foreign key to Users
            }
            else
            {
                auditActor = actor.UserId;
                if (account.Status != UserStatus.Active) reason = "account not active";
                else if (account.Roles.Any(role => RoleRules.Grants(role, permission))) return;
                else reason = "role does not grant it";
            }
        }

        db.AuditEvents.Add(new AuditEvent
        {
            OccurredUtc = clock.GetUtcNow().UtcDateTime,
            ActorUserId = auditActor,
            Action = action,
            Outcome = AuditOutcome.Refused,
            Details = $"{reason}; needs {permission}",
        });
        await db.SaveChangesAsync();
        throw new NotAuthorizedException(permission);
    }
}

/// <summary>
/// Account administration (the P04-F01 service starts here): role changes, deactivate, reactivate. Every method needs
/// <see cref="Permission.ManageAccounts"/>. Rules: D-007 role combinations, and the last active administrator can
/// neither be deactivated nor lose the Administrator role (PHASE_PLAN point 4), or nobody could manage accounts again.
/// Also (P04-UI-03): list, create, rename and reset password. Temporary passwords are made by the app
/// (<see cref="TemporaryPassword"/>) and returned once to the caller; they are never stored, audited or logged.
/// </summary>
public sealed class AccountAdministrationService(IAppDbContextFactory factory, Guard guard, IPasswordHasher hasher, TimeProvider clock)
{
    public async Task<IReadOnlyList<AccountSummary>> ListAsync(Actor? actor, AccountFilter filter)
    {
        await guard.RequireAsync(actor, Permission.ManageAccounts, "ListAccounts");

        using var db = factory.Create();
        var query = db.Users.Include(u => u.Roles).AsQueryable();
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            // % _ and \ typed by the person are text, not wildcards.
            var pattern = "%" + filter.Search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
            query = query.Where(u => EF.Functions.Like(u.Username, pattern, "\\") || EF.Functions.Like(u.DisplayName, pattern, "\\"));
        }
        if (filter.Role is { } role) query = query.Where(u => u.Roles.Any(r => r.Role == role));
        if (filter.Status is { } status) query = query.Where(u => u.Status == status);

        var now = clock.GetUtcNow().UtcDateTime;
        var users = await query.ToListAsync();
        return users
            .OrderBy(u => u.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(u => u.Username, StringComparer.OrdinalIgnoreCase)
            .Select(u => new AccountSummary(u.Id, u.Username, u.DisplayName, u.Roles.Select(r => r.Role).ToHashSet(), u.Status,
                u.LockedUntilUtc > now, u.MustChangePassword, u.LastSignInUtc))
            .ToList();
    }

    /// <summary>Creates an active account with an app-made temporary password the person must change at first sign-in.</summary>
    public async Task<AccountProvisionResult> CreateAsync(Actor? actor, string username, string displayName, IReadOnlyCollection<Role> roles)
    {
        await guard.RequireAsync(actor, Permission.ManageAccounts, "CreateAccount");

        username = username?.Trim() ?? "";
        displayName = displayName?.Trim() ?? "";
        var wanted = roles.Distinct().ToList();
        if (!UsernameRule.IsValid(username)) return Refused(AccountError.InvalidUsername);
        if (displayName.Length == 0) return Refused(AccountError.DisplayNameRequired);
        if (!RoleRules.IsAllowedCombination(wanted)) return Refused(AccountError.InvalidRoles);

        using var db = factory.Create();
        if (await db.Users.AnyAsync(u => u.Username == username)) return Refused(AccountError.UsernameTaken);

        var password = TemporaryPassword.Generate(await AuthenticationService.MinimumLengthAsync(db));
        var user = new User
        {
            Username = username,
            DisplayName = displayName,
            PasswordHash = hasher.Hash(password),
            MustChangePassword = true,
            CreatedUtc = clock.GetUtcNow().UtcDateTime,
        };
        foreach (var role in wanted) user.Roles.Add(new UserRole { Role = role });

        using var transaction = await db.Database.BeginTransactionAsync();
        db.Users.Add(user);
        await db.SaveChangesAsync();
        db.AuditEvents.Add(Audit(actor!, "AccountCreated", user.Id, string.Join(", ", wanted.OrderBy(r => r))));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return new AccountProvisionResult(AccountResult.Ok, user.Id, password);
    }

    public async Task<AccountResult> UpdateDisplayNameAsync(Actor? actor, long userId, string displayName)
    {
        await guard.RequireAsync(actor, Permission.ManageAccounts, "ChangeDisplayName");

        displayName = displayName?.Trim() ?? "";
        if (displayName.Length == 0) return AccountResult.Refused(AccountError.DisplayNameRequired);

        using var db = factory.Create();
        var user = db.Users.SingleOrDefault(u => u.Id == userId);
        if (user is null) return AccountResult.Refused(AccountError.UnknownAccount);

        user.DisplayName = displayName;
        db.AuditEvents.Add(Audit(actor!, "DisplayNameChanged", userId, null));
        await db.SaveChangesAsync();
        return AccountResult.Ok;
    }

    /// <summary>A new app-made temporary password; also lifts a lockout. The person must change it at the next sign-in.</summary>
    public async Task<AccountProvisionResult> ResetPasswordAsync(Actor? actor, long userId)
    {
        await guard.RequireAsync(actor, Permission.ManageAccounts, "PasswordReset");

        using var db = factory.Create();
        var user = db.Users.SingleOrDefault(u => u.Id == userId);
        if (user is null) return Refused(AccountError.UnknownAccount);
        if (user.Status == UserStatus.Deactivated) return Refused(AccountError.NotAllowed);

        var password = TemporaryPassword.Generate(await AuthenticationService.MinimumLengthAsync(db));
        user.PasswordHash = hasher.Hash(password);
        user.MustChangePassword = true;
        user.FailedSignIns = 0;
        user.LockedUntilUtc = null;
        db.AuditEvents.Add(Audit(actor!, "PasswordReset", userId, null));
        await db.SaveChangesAsync();
        return new AccountProvisionResult(AccountResult.Ok, userId, password);
    }

    private static AccountProvisionResult Refused(AccountError error) => new(AccountResult.Refused(error), null, null);

    public async Task<AccountResult> ChangeRolesAsync(Actor? actor, long userId, IReadOnlyCollection<Role> roles)
    {
        await guard.RequireAsync(actor, Permission.ManageAccounts, "ChangeRoles");

        var wanted = roles.Distinct().ToList();
        if (!RoleRules.IsAllowedCombination(wanted)) return AccountResult.Refused(AccountError.InvalidRoles);

        using var db = factory.Create();
        var user = db.Users.Where(u => u.Id == userId).Select(u => new { u.Id, u.Status }).SingleOrDefault();
        if (user is null) return AccountResult.Refused(AccountError.UnknownAccount);

        var current = db.UserRoles.Where(r => r.UserId == userId).ToList();
        var isAdminNow = current.Any(r => r.Role == Role.Administrator) && user.Status == UserStatus.Active;
        if (isAdminNow && !wanted.Contains(Role.Administrator) && ActiveAdministratorCount(db) <= 1)
            return AccountResult.Refused(AccountError.LastAdministrator);

        using var transaction = await db.Database.BeginTransactionAsync();
        db.UserRoles.RemoveRange(current.Where(r => !wanted.Contains(r.Role)));
        foreach (var role in wanted.Where(w => current.All(r => r.Role != w))) db.UserRoles.Add(new UserRole { UserId = userId, Role = role });
        db.AuditEvents.Add(Audit(actor!, "RolesChanged", userId, string.Join(", ", wanted.OrderBy(r => r))));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return AccountResult.Ok;
    }

    public async Task<AccountResult> DeactivateAsync(Actor? actor, long userId)
    {
        await guard.RequireAsync(actor, Permission.ManageAccounts, "DeactivateAccount");

        using var db = factory.Create();
        var user = db.Users.SingleOrDefault(u => u.Id == userId);
        if (user is null) return AccountResult.Refused(AccountError.UnknownAccount);
        if (user.Status == UserStatus.Deactivated) return AccountResult.Ok;

        var isAdmin = db.UserRoles.Any(r => r.UserId == userId && r.Role == Role.Administrator);
        if (isAdmin && ActiveAdministratorCount(db) <= 1) return AccountResult.Refused(AccountError.LastAdministrator);

        user.Status = UserStatus.Deactivated;
        db.AuditEvents.Add(Audit(actor!, "AccountDeactivated", userId, null));
        await db.SaveChangesAsync();
        return AccountResult.Ok;
    }

    public async Task<AccountResult> ReactivateAsync(Actor? actor, long userId)
    {
        await guard.RequireAsync(actor, Permission.ManageAccounts, "ReactivateAccount");

        using var db = factory.Create();
        var user = db.Users.SingleOrDefault(u => u.Id == userId);
        if (user is null) return AccountResult.Refused(AccountError.UnknownAccount);
        if (user.Status == UserStatus.Active) return AccountResult.Ok;

        user.Status = UserStatus.Active;
        db.AuditEvents.Add(Audit(actor!, "AccountReactivated", userId, null));
        await db.SaveChangesAsync();
        return AccountResult.Ok;
    }

    private static int ActiveAdministratorCount(IAppDbContext db) =>
        db.UserRoles.Count(r => r.Role == Role.Administrator && db.Users.Any(u => u.Id == r.UserId && u.Status == UserStatus.Active));

    private AuditEvent Audit(Actor actor, string action, long targetUserId, string? details) => new()
    {
        OccurredUtc = clock.GetUtcNow().UtcDateTime,
        ActorUserId = actor.UserId,
        Action = action,
        TargetType = "User",
        TargetId = targetUserId.ToString(CultureInfo.InvariantCulture),
        Outcome = AuditOutcome.Succeeded,
        Details = details,
    };
}
