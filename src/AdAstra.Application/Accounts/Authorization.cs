using System.Globalization;
using AdAstra.Application.Data;
using AdAstra.Domain;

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

    private static readonly IReadOnlySet<Permission> StudentPermissions = new HashSet<Permission> { Permission.ChangeOwnPassword };

    // Teacher permissions for assessments, classes and marking arrive with the phases that build them.
    private static readonly IReadOnlySet<Permission> TeacherPermissions = new HashSet<Permission> { Permission.ChangeOwnPassword };

    private static readonly IReadOnlySet<Permission> AdministratorPermissions = new HashSet<Permission>
    {
        Permission.ChangeOwnPassword,
        Permission.ManageAccounts,
        Permission.ManageSystemSettings,
        Permission.ManageBackups,
        Permission.ManageAcademicStructure,
        Permission.ImportClassLists,
        Permission.ViewAuditLog,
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
}

/// <summary>
/// The check every service method starts with: <c>await guard.RequireAsync(actor, Permission.X, "Action")</c>.
/// A refusal writes one <c>Refused</c> audit row (actor, action, the missing permission; nothing secret) and throws
/// <see cref="NotAuthorizedException"/>. It is a service, not a static method, because the audit row needs the database.
/// </summary>
public sealed class Guard(IAppDbContextFactory factory, TimeProvider clock)
{
    public async Task RequireAsync(Actor? actor, Permission permission, string action)
    {
        if (actor is not null && actor.Can(permission)) return;

        using var db = factory.Create();
        db.AuditEvents.Add(new AuditEvent
        {
            OccurredUtc = clock.GetUtcNow().UtcDateTime,
            ActorUserId = actor?.UserId,
            Action = action,
            Outcome = AuditOutcome.Refused,
            Details = actor is null ? $"nobody signed in; needs {permission}" : $"needs {permission}",
        });
        await db.SaveChangesAsync();
        throw new NotAuthorizedException(permission);
    }
}

/// <summary>
/// Account administration (the P04-F01 service starts here): role changes, deactivate, reactivate. Every method needs
/// <see cref="Permission.ManageAccounts"/>. Rules: D-007 role combinations, and the last active administrator can
/// neither be deactivated nor lose the Administrator role (PHASE_PLAN point 4), or nobody could manage accounts again.
/// Creating accounts, resetting passwords and listing arrive with the account screens (P04-UI-03).
/// </summary>
public sealed class AccountAdministrationService(IAppDbContextFactory factory, Guard guard, TimeProvider clock)
{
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
