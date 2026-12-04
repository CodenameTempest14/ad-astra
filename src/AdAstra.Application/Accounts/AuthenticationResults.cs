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
    public static readonly SignInResult Failed = new(null);

    private SignInResult(SignedInUser? user) => User = user;

    public static SignInResult Success(SignedInUser user) => new(user);

    /// <summary>Null when the sign-in failed.</summary>
    public SignedInUser? User { get; }

    public bool Succeeded => User is not null;
}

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
}

/// <summary>The result of creating an account or changing a password.</summary>
public sealed record AccountResult(AccountError? Error, IReadOnlyList<PasswordProblem> PasswordProblems)
{
    public static readonly AccountResult Ok = new(null, []);

    public static AccountResult Refused(AccountError error) => new(error, []);

    public static AccountResult Weak(IReadOnlyList<PasswordProblem> problems) => new(AccountError.WeakPassword, problems);

    public bool Succeeded => Error is null;
}
