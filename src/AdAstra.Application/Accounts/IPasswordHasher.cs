namespace AdAstra.Application.Accounts;

/// <summary>The result of checking a typed password against the stored value.</summary>
public enum PasswordVerification
{
    /// <summary>Wrong password, or the stored value is damaged. The caller treats both the same way (D-042).</summary>
    Failed,

    /// <summary>Right password; the stored hash already uses today's settings.</summary>
    Succeeded,

    /// <summary>Right password, but the stored hash uses weaker settings: store <see cref="IPasswordHasher.Hash"/> of it now (D-037).</summary>
    SucceededButRehash,
}

/// <summary>
/// Turns a password into a value that is safe to store, and checks a typed password against it (P04-02, D-037).
/// The password itself is never stored, logged or returned. Implemented in Infrastructure (<c>Pbkdf2PasswordHasher</c>).
/// </summary>
public interface IPasswordHasher
{
    /// <summary>A new stored value with a fresh random salt. Hashing the same password twice gives two different values.</summary>
    string Hash(string password);

    /// <summary>Never throws for a damaged stored value: that is <see cref="PasswordVerification.Failed"/>.</summary>
    PasswordVerification Verify(string password, string storedHash);
}
