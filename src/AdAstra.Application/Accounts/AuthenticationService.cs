using System.Globalization;
using AdAstra.Application.Data;
using AdAstra.Domain;
using Microsoft.EntityFrameworkCore;

namespace AdAstra.Application.Accounts;

/// <summary>
/// Sign-in, the first administrator and changing one's own password (P04-03). The rules:
/// <list type="bullet">
/// <item>D-042: every sign-in failure returns the same <see cref="SignInResult.Failed"/>; only the audit row says why.</item>
/// <item>Every sign-in runs exactly ONE password check, also when the username is unknown, the account is locked or
/// deactivated (against a dummy hash), so the time taken doesn't reveal which usernames exist (s39 decision 11).</item>
/// <item>Lockout: <see cref="MaxFailedSignIns"/> wrong passwords in a row lock the account for <see cref="LockoutDuration"/>.
/// Attempts while locked neither count nor extend the lock. Times come from <see cref="TimeProvider"/> (D-030).</item>
/// <item>D-037: a right password whose hash uses weaker settings is re-hashed on the spot.</item>
/// <item>D-038: the first administrator can be created only while no account exists. It gets Teacher + Administrator (D-007).</item>
/// <item>D-041: new passwords must pass <see cref="PasswordPolicy"/>; usernames must pass <see cref="UsernameRule"/>.</item>
/// <item>Audit rows never hold a password, a hash, or text typed as an unknown username (it may be a mistyped password).</item>
/// <item>A <see cref="SignInChannel"/> (the P06 host) adds its origin to every audit row and may admit students only.</item>
/// </list>
/// Wrong passwords are counted by the database in one statement, so requests arriving at the same moment each count
/// (P06 host, s92; the P04 read-then-write count could lose one).
/// </summary>
public sealed class AuthenticationService(IAppDbContextFactory factory, IPasswordHasher hasher, TimeProvider clock, Guard guard)
{
    /// <summary>System Setting (F-ADM-12) holding the minimum password length; never effective below 8 (D-041).</summary>
    public const string MinimumLengthSettingKey = "Accounts.PasswordMinimumLength";

    public const int MaxFailedSignIns = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    // Audit action names (AuditEvents.Action).
    private const string SignInAction = "SignIn";
    private const string SignInFailedAction = "SignInFailed";
    private const string AccountLockedAction = "AccountLocked";
    private const string AccountCreatedAction = "AccountCreated";
    private const string PasswordChangedAction = "PasswordChanged";

    // A real hash of a random value, made once with today's settings, so checking against it costs as much as a real check.
    private readonly Lazy<string> _dummyHash = new(() => hasher.Hash(Guid.NewGuid().ToString("N")));

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<bool> NeedsFirstAdministratorAsync()
    {
        using var db = factory.Create();
        return !await db.Users.AnyAsync();
    }

    public async Task<AccountResult> CreateFirstAdministratorAsync(string username, string displayName, string password)
    {
        username = username?.Trim() ?? "";
        displayName = displayName?.Trim() ?? "";

        using var db = factory.Create();
        if (await db.Users.AnyAsync()) return AccountResult.Refused(AccountError.NotAllowed);
        if (!UsernameRule.IsValid(username)) return AccountResult.Refused(AccountError.InvalidUsername);
        if (displayName.Length == 0) return AccountResult.Refused(AccountError.DisplayNameRequired);
        var problems = PasswordPolicy.Check(password, await MinimumLengthAsync(db));
        if (problems.Count > 0) return AccountResult.Weak(problems);

        var admin = new User
        {
            Username = username,
            DisplayName = displayName,
            PasswordHash = hasher.Hash(password),
            CreatedUtc = Now,
        };
        admin.Roles.Add(new UserRole { Role = Role.Teacher });
        admin.Roles.Add(new UserRole { Role = Role.Administrator });

        // The user row first (its id is needed by the audit row), then the audit row, in one transaction.
        using var transaction = await db.Database.BeginTransactionAsync();
        db.Users.Add(admin);
        await db.SaveChangesAsync();
        db.AuditEvents.Add(Audit(AccountCreatedAction, AuditOutcome.Succeeded, admin.Id, admin.Id, "first administrator"));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return AccountResult.Ok;
    }

    public Task<SignInResult> SignInAsync(string username, string password) => SignInAsync(username, password, null);

    /// <summary>A sign-in through another channel (the P06 host): the same rules, plus <see cref="SignInChannel"/>.</summary>
    public async Task<SignInResult> SignInAsync(string username, string password, SignInChannel? channel)
    {
        username = username?.Trim() ?? "";
        password ??= "";

        using var db = factory.Create();
        // Username has NOCASE collation, so this comparison ignores letter case (A-Z) inside SQLite.
        var user = await db.Users.Include(u => u.Roles).SingleOrDefaultAsync(u => u.Username == username);

        var origin = channel?.Origin;
        if (user is null)
        {
            hasher.Verify(password, _dummyHash.Value);   // same work as a real check; result ignored
            return await FailAsync(db, null, With("unknown username", origin));
        }

        var check = hasher.Verify(password, user.PasswordHash);   // always exactly one check, whatever happens next

        if (user.Status != UserStatus.Active) return await FailAsync(db, user, With("deactivated", origin));
        if (user.LockedUntilUtc is { } until && until > Now) return await FailAsync(db, user, With("locked", origin));

        if (check == PasswordVerification.Failed)
        {
            await CountWrongPasswordAsync(db, user.Id);
            return await FailAsync(db, user, With("wrong password", origin));
        }

        // The right password, but this channel serves students only (D-047): not a wrong password, so nothing is counted.
        if (channel is { StudentsOnly: true } && user.Roles.All(r => r.Role != Role.Student))
            return await FailAsync(db, user, With("not a student account", origin));

        // The right password, but it was reset and this channel cannot offer the forced change (s92 decision 12): its own
        // answer, now that the password is known to be right. Nothing counted, reset or stamped: no sign-in happened.
        if (channel is { RefuseWhilePasswordMustChange: true } && user.MustChangePassword)
        {
            db.AuditEvents.Add(Audit(SignInFailedAction, AuditOutcome.Refused, null, user.Id, With("password change required", origin)));
            await db.SaveChangesAsync();
            return SignInResult.PasswordChangeRequired;
        }

        if (check == PasswordVerification.SucceededButRehash) user.PasswordHash = hasher.Hash(password);
        user.FailedSignIns = 0;
        user.LockedUntilUtc = null;
        user.LastSignInUtc = Now;
        db.AuditEvents.Add(Audit(SignInAction, AuditOutcome.Succeeded, user.Id, user.Id, origin));
        await db.SaveChangesAsync();

        return SignInResult.Success(new SignedInUser(
            user.Id, user.Username, user.DisplayName, user.Roles.Select(r => r.Role).ToHashSet(), user.MustChangePassword));
    }

    /// <summary>
    /// The signed-in user changes their OWN password (also the forced change after a reset). The actor is the account:
    /// there is no user id to pass, so nobody can change another person's password through this method (P04-04).
    /// </summary>
    public async Task<AccountResult> ChangePasswordAsync(Actor? actor, string currentPassword, string newPassword)
    {
        await guard.RequireAsync(actor, Permission.ChangeOwnPassword, PasswordChangedAction);
        var userId = actor!.UserId;

        using var db = factory.Create();
        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == userId);
        if (user is null || user.Status != UserStatus.Active) return AccountResult.Refused(AccountError.NotAllowed);

        if (hasher.Verify(currentPassword ?? "", user.PasswordHash) == PasswordVerification.Failed)
        {
            db.AuditEvents.Add(Audit(PasswordChangedAction, AuditOutcome.Failed, user.Id, user.Id, "wrong current password"));
            await db.SaveChangesAsync();
            return AccountResult.Refused(AccountError.WrongCurrentPassword);
        }

        var problems = PasswordPolicy.Check(newPassword, await MinimumLengthAsync(db));
        if (problems.Count > 0) return AccountResult.Weak(problems);
        // Keeping the same password would defeat a forced change after a reset.
        if (hasher.Verify(newPassword, user.PasswordHash) != PasswordVerification.Failed) return AccountResult.Refused(AccountError.SameAsCurrent);

        user.PasswordHash = hasher.Hash(newPassword);
        user.MustChangePassword = false;
        db.AuditEvents.Add(Audit(PasswordChangedAction, AuditOutcome.Succeeded, user.Id, user.Id, null));
        await db.SaveChangesAsync();
        return AccountResult.Ok;
    }

    /// <summary>
    /// The forced change after an administrator's reset (wireframe change-password-dialog, "Required at first sign-in"): the person
    /// has just signed in with the temporary password, so no current password is asked again. The SERVICE enforces that this route
    /// exists only while <c>MustChangePassword</c> is set: for everybody else the normal <see cref="ChangePasswordAsync"/> (current
    /// password required) is the only way, so a stolen open session can never swap the password without knowing the old one.
    /// </summary>
    public async Task<AccountResult> ChooseNewPasswordAsync(Actor? actor, string newPassword)
    {
        await guard.RequireAsync(actor, Permission.ChangeOwnPassword, PasswordChangedAction);
        var userId = actor!.UserId;

        using var db = factory.Create();
        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == userId);
        if (user is null || user.Status != UserStatus.Active || !user.MustChangePassword) return AccountResult.Refused(AccountError.NotAllowed);

        var problems = PasswordPolicy.Check(newPassword, await MinimumLengthAsync(db));
        if (problems.Count > 0) return AccountResult.Weak(problems);
        if (hasher.Verify(newPassword, user.PasswordHash) != PasswordVerification.Failed) return AccountResult.Refused(AccountError.SameAsCurrent);

        user.PasswordHash = hasher.Hash(newPassword);
        user.MustChangePassword = false;
        db.AuditEvents.Add(Audit(PasswordChangedAction, AuditOutcome.Succeeded, user.Id, user.Id, "forced change"));
        await db.SaveChangesAsync();
        return AccountResult.Ok;
    }

    /// <summary>
    /// One more wrong password, safe when several requests arrive at once (the P06 host). The database adds 1 in ONE
    /// statement (<c>UPDATE … SET FailedSignIns = FailedSignIns + 1</c>) inside a write transaction, then reads the new
    /// count in the same transaction; a second request waits for the first to commit. A read-then-write count in .NET
    /// would let two requests both write "4" and lose a guess (s92 test). The lock decision uses the counted value.
    /// </summary>
    private async Task CountWrongPasswordAsync(IAppDbContext db, long userId)
    {
        using var transaction = await db.Database.BeginTransactionAsync();
        await db.Users.Where(u => u.Id == userId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.FailedSignIns, u => u.FailedSignIns + 1));
        var count = await db.Users.Where(u => u.Id == userId).Select(u => u.FailedSignIns).SingleAsync();
        if (count >= MaxFailedSignIns)
        {
            var lockedUntil = Now + LockoutDuration;
            // After the lock runs out, the next round starts from 0.
            await db.Users.Where(u => u.Id == userId)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.LockedUntilUtc, lockedUntil).SetProperty(u => u.FailedSignIns, 0));
            db.AuditEvents.Add(Audit(AccountLockedAction, AuditOutcome.Succeeded, null, userId,
                $"{MaxFailedSignIns} wrong passwords; locked until {lockedUntil:yyyy-MM-dd HH:mm} UTC"));
            await db.SaveChangesAsync();
        }
        await transaction.CommitAsync();
    }

    private static string With(string reason, string? origin) => origin is null ? reason : $"{reason}; {origin}";

    private async Task<SignInResult> FailAsync(IAppDbContext db, User? user, string reason)
    {
        // The reason goes to the audit row only. For an unknown username nothing typed is stored (no target).
        db.AuditEvents.Add(Audit(SignInFailedAction, AuditOutcome.Failed, null, user?.Id, reason));
        await db.SaveChangesAsync();
        return SignInResult.Failed;
    }

    private AuditEvent Audit(string action, AuditOutcome outcome, long? actorUserId, long? targetUserId, string? details) => new()
    {
        OccurredUtc = Now,
        ActorUserId = actorUserId,
        Action = action,
        TargetType = targetUserId is null ? null : "User",
        TargetId = targetUserId?.ToString(CultureInfo.InvariantCulture),
        Outcome = outcome,
        Details = details,
    };

    internal static async Task<int> MinimumLengthAsync(IAppDbContext db)
    {
        var value = await db.SystemSettings.Where(s => s.Key == MinimumLengthSettingKey).Select(s => s.Value).SingleOrDefaultAsync();
        return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var configured)
            ? PasswordPolicy.EffectiveMinimumLength(configured)
            : PasswordPolicy.LowestMinimumLength;
    }
}
