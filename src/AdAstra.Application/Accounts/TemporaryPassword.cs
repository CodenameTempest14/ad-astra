using System.Security.Cryptography;

namespace AdAstra.Application.Accounts;

/// <summary>
/// Makes the temporary password an administrator reads out after creating an account or resetting a password (owner
/// decision s47: the app makes it, nobody invents a weak one). Groups of four characters joined by hyphens, from an
/// alphabet without look-alikes (no 0 O 1 l I), because someone else reads it off a screen and types it. The hyphens
/// supply the "special character" of D-041; the generator retries until <see cref="PasswordPolicy"/> is satisfied.
/// Randomness comes from the operating system's cryptographic generator, never from <see cref="Random"/>.
/// </summary>
public static class TemporaryPassword
{
    /// <summary>Shorter than this is never made, even when the configured minimum is 8.</summary>
    public const int DefaultLength = 12;

    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789";
    private const int GroupSize = 4;

    public static string Generate(int minimumLength)
    {
        var target = Math.Max(DefaultLength, minimumLength);
        var groups = (target + 1 + GroupSize) / (GroupSize + 1);   // n groups = 5n - 1 characters; round up
        while (true)
        {
            var parts = Enumerable.Range(0, groups)
                .Select(_ => string.Create(GroupSize, 0, static (span, _) =>
                {
                    for (var i = 0; i < span.Length; i++) span[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
                }));
            var password = string.Join('-', parts);
            if (password.Length >= target && PasswordPolicy.Check(password, minimumLength).Count == 0) return password;
        }
    }
}
