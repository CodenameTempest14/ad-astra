namespace AdAstra.Application.Accounts;

/// <summary>A D-041 rule that a new password does not meet yet. The form lists every one of them.</summary>
public enum PasswordProblem
{
    TooShort,
    NoUppercase,
    NoLowercase,
    NoDigit,
    NoSpecialCharacter,
}

/// <summary>
/// D-041 password policy (P04-03): at least the minimum length (a System Setting that can never go below 8) and at
/// least one uppercase letter, one lowercase letter, one digit and one special character. Applied by the service,
/// not only by the form. Only NEW passwords are checked; signing in with an older password is never refused by it.
/// </summary>
public static class PasswordPolicy
{
    public const int LowestMinimumLength = 8;

    /// <summary>The configured minimum, raised to 8 when it is lower (D-041: "never below 8").</summary>
    public static int EffectiveMinimumLength(int configured) => Math.Max(configured, LowestMinimumLength);

    /// <summary>Every unmet rule, in a fixed order. Empty = the password is acceptable.</summary>
    public static IReadOnlyList<PasswordProblem> Check(string? password, int minimumLength)
    {
        password ??= "";
        var problems = new List<PasswordProblem>(5);

        // Length in characters (Unicode code points, NIST SP 800-63B), not UTF-16 units: an emoji counts once.
        if (password.EnumerateRunes().Count() < EffectiveMinimumLength(minimumLength)) problems.Add(PasswordProblem.TooShort);

        // Unicode-aware on purpose: 'Ñ' is an uppercase letter. "Special" = anything that is not a letter or a
        // digit, a space included (NIST encourages allowing spaces, so a passphrase can meet the rule).
        if (!password.Any(char.IsUpper)) problems.Add(PasswordProblem.NoUppercase);
        if (!password.Any(char.IsLower)) problems.Add(PasswordProblem.NoLowercase);
        if (!password.Any(char.IsDigit)) problems.Add(PasswordProblem.NoDigit);
        if (password.Length == 0 || password.All(char.IsLetterOrDigit)) problems.Add(PasswordProblem.NoSpecialCharacter);

        return problems;
    }
}

/// <summary>
/// Usernames (owner, s39 review of decision 7): ASCII letters A–Z/a–z, digits and <c>.</c> <c>_</c> <c>-</c>, at most
/// <see cref="MaxLength"/> characters. ASCII only because SQLite NOCASE folds only A–Z, so "PEÑA" and "peña" would be
/// two different accounts. Display names stay free text.
/// </summary>
public static class UsernameRule
{
    /// <summary>The <c>Users.Username</c> column length (AdAstraDbContext).</summary>
    public const int MaxLength = 100;

    public static bool IsValid(string? username) =>
        !string.IsNullOrEmpty(username)
        && username.Length <= MaxLength
        && username.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-');
}
