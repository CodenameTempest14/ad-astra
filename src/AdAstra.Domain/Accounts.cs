namespace AdAstra.Domain;

// P04-01: the accounts tables (documentation/DATABASE.md §2.1). Plain classes: the table mapping (names, lengths,
// keys, CHECK constraints, collation) lives in AdAstraDbContext; the rules that span rows live in the services.

/// <summary>What a person may do. A user holds Student alone, Teacher, or Teacher + Administrator (D-007, checked by the service).</summary>
public enum Role
{
    Student,
    Teacher,
    Administrator,
}

/// <summary>
/// Whether the account can be used at all. "Locked" is not a status: it is <see cref="User.LockedUntilUtc"/> in the
/// future, so a lockout ends by itself when the time passes.
/// </summary>
public enum UserStatus
{
    Active,
    Deactivated,
}

/// <summary>How an audited action ended.</summary>
public enum AuditOutcome
{
    Succeeded,
    Refused,
    Failed,
}

/// <summary>A local account. Never deleted, only deactivated, so later records keep their owner (DATABASE.md §4).</summary>
public sealed class User
{
    public long Id { get; set; }

    /// <summary>Unique regardless of letter case (SQLite NOCASE). Students use their student number.</summary>
    public required string Username { get; set; }

    public required string DisplayName { get; set; }

    /// <summary><c>PBKDF2-SHA256$iterations$salt$hash</c> (D-037). Never logged, never shown.</summary>
    public required string PasswordHash { get; set; }

    /// <summary>True after the account is created or its password is reset: the next sign-in must change it.</summary>
    public bool MustChangePassword { get; set; }

    public UserStatus Status { get; set; } = UserStatus.Active;

    /// <summary>Wrong passwords in a row; reset to 0 by a successful sign-in or an unlock.</summary>
    public int FailedSignIns { get; set; }

    /// <summary>Null = not locked. A time in the past = the lock has run out.</summary>
    public DateTime? LockedUntilUtc { get; set; }

    public DateTime CreatedUtc { get; set; }

    public DateTime? LastSignInUtc { get; set; }

    /// <summary>The person's chosen theme (P04-09, F-PLT-05). Null = the default theme.</summary>
    public string? ThemeId { get; set; }

    public List<UserRole> Roles { get; } = [];
}

/// <summary>One role of one user. The pair (UserId, Role) is the key, so a role can't be held twice.</summary>
public sealed class UserRole
{
    public long UserId { get; set; }
    public Role Role { get; set; }
}

/// <summary>
/// Who did what to what, and how it ended (P04-08). Never holds a password, hash or reset value (DATABASE.md §1).
/// </summary>
public sealed class AuditEvent
{
    public long Id { get; set; }
    public DateTime OccurredUtc { get; set; }

    /// <summary>Null = the system, or nobody was signed in (for example a failed sign-in).</summary>
    public long? ActorUserId { get; set; }

    /// <summary>SignIn, SignInFailed, AccountCreated, PasswordReset, Refused, … (open list, named by the services).</summary>
    public required string Action { get; set; }

    public string? TargetType { get; set; }
    public string? TargetId { get; set; }
    public AuditOutcome Outcome { get; set; }

    /// <summary>Short and never secret.</summary>
    public string? Details { get; set; }
}

/// <summary>One administrator setting (F-ADM-12), stored as text; the service that owns the key gives it its type.</summary>
public sealed class SystemSetting
{
    public required string Key { get; set; }
    public required string Value { get; set; }
}
