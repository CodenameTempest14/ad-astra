using AdAstra.Domain;

namespace AdAstra.Application.Accounts;

/// <summary>Who signed in. <see cref="Actor.From"/> turns this into the <c>Actor</c> that services check (P04-04).</summary>
public sealed record SignedInUser(long UserId, string Username, string DisplayName, IReadOnlySet<Role> Roles, bool MustChangePassword);

/// <summary>
/// The result of a sign-in. Every failure is the SAME object, <see cref="Failed"/> (D-042): the login page can't
/// show, and a caller can't learn, whether the username exists, the password was wrong, or the account is locked or
/// deactivated. The reason is written only to the audit log, which administrators read.
/// </summary>
public sealed class SignInResult
{
    public static readonly SignInResult Failed = new(null, false);

    /// <summary>
    /// Only through a <see cref="SignInChannel"/> with <see cref="SignInChannel.RefuseWhilePasswordMustChange"/>: the right
    /// password of an account whose password was reset. Never returned to the desktop login page, which shows the forced
    /// change instead (s92 decision 12).
    /// </summary>
    public static readonly SignInResult PasswordChangeRequired = new(null, true);

    private SignInResult(SignedInUser? user, bool passwordChangeRequired)
    {
        User = user;
        IsPasswordChangeRequired = passwordChangeRequired;
    }

    public static SignInResult Success(SignedInUser user) => new(user, false);

    /// <summary>Null when the sign-in failed.</summary>
    public SignedInUser? User { get; }

    public bool Succeeded => User is not null;

    public bool IsPasswordChangeRequired { get; }
}

/// <summary>
/// Where a sign-in comes from, when it is not the desktop app's own login page (P06, D-047). <paramref name="Origin"/>
/// goes into the audit row of every outcome (for example "lab PC LAB-07"); it must not hold anything the person typed
/// except an already-checked lab PC name. <paramref name="StudentsOnly"/>: a right password for an account without
/// the Student role is still refused, with the same generic failure (D-042), and is not counted as a wrong password.
/// <paramref name="RefuseWhilePasswordMustChange"/>: the right password of an account whose password was reset gives
/// <see cref="SignInResult.PasswordChangeRequired"/>, checked LAST (after the password, lockout, status and role), so
/// only someone who knows the password learns it; the account is left as it was (s92 decision 12, lab PCs).
/// </summary>
public sealed record SignInChannel(string Origin, bool StudentsOnly, bool RefuseWhilePasswordMustChange = false);

/// <summary>Why an account change was refused. Shown to the person making the change (never on the login page).</summary>
public enum AccountError
{
    /// <summary>Not allowed now: a first administrator when accounts exist, or a deactivated account.</summary>
    NotAllowed,
    InvalidUsername,
    DisplayNameRequired,
    /// <summary>See <see cref="AccountResult.PasswordProblems"/> for the rules still unmet (D-041).</summary>
    WeakPassword,
    WrongCurrentPassword,
    SameAsCurrent,
    /// <summary>Not Student alone, Teacher, or Teacher + Administrator (D-007).</summary>
    InvalidRoles,
    /// <summary>The last active administrator can neither be deactivated nor lose the role.</summary>
    LastAdministrator,
    UnknownAccount,
    /// <summary>Another account already has this username (any letter case; deactivated accounts count).</summary>
    UsernameTaken,
}

/// <summary>The result of creating an account or changing a password.</summary>
public sealed record AccountResult(AccountError? Error, IReadOnlyList<PasswordProblem> PasswordProblems)
{
    public static readonly AccountResult Ok = new(null, []);

    public static AccountResult Refused(AccountError error) => new(error, []);

    public static AccountResult Weak(IReadOnlyList<PasswordProblem> problems) => new(AccountError.WeakPassword, problems);

    public bool Succeeded => Error is null;
}

/// <summary>What the account list can be narrowed by. Null = no narrowing on that point.</summary>
public sealed record AccountFilter(string? Search = null, Role? Role = null, UserStatus? Status = null);

/// <summary>One row of the account list. Never carries the hash.</summary>
public sealed record AccountSummary(long Id, string Username, string DisplayName, IReadOnlySet<Role> Roles, UserStatus Status,
    bool IsLocked, bool MustChangePassword, DateTime? LastSignInUtc);

/// <summary>
/// The result of creating an account or resetting a password. <see cref="TemporaryPassword"/> exists only here, for the
/// administrator to read out once: it is not stored (only its hash), not audited and not logged.
/// </summary>
public sealed record AccountProvisionResult(AccountResult Result, long? UserId, string? TemporaryPassword);
