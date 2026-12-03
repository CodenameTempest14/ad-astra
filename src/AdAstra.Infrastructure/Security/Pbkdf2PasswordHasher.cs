using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using AdAstra.Application.Accounts;

namespace AdAstra.Infrastructure.Security;

/// <summary>
/// D-037: PBKDF2-HMAC-SHA256 from .NET itself (no third-party package), 600,000 iterations (OWASP Password Storage
/// Cheat Sheet), a 16-byte random salt per password and a 32-byte hash, stored as
/// <c>PBKDF2-SHA256$&lt;iterations&gt;$&lt;salt base64&gt;$&lt;hash base64&gt;</c> so the settings travel with the hash.
/// </summary>
public sealed class Pbkdf2PasswordHasher : IPasswordHasher
{
    public const int DefaultIterations = 600_000;
    private const string Prefix = "PBKDF2-SHA256";
    private const int SaltBytes = 16;
    private const int HashBytes = 32;

    /// <summary>
    /// A stored value asking for more than this is treated as damaged. Without the cap, one planted row with
    /// 2,147,483,647 iterations would keep a sign-in busy for many minutes.
    /// </summary>
    private const int MaxStoredIterations = 10_000_000;

    private readonly int _iterations;

    /// <param name="iterations">Production uses the default. Tests pass a small number so they run quickly.</param>
    public Pbkdf2PasswordHasher(int iterations = DefaultIterations)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(iterations, 1);
        _iterations = iterations;
    }

    public string Hash(string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var hash = Derive(password, salt, _iterations, HashBytes);
        return string.Join('$', Prefix, _iterations.ToString(CultureInfo.InvariantCulture),
            Convert.ToBase64String(salt), Convert.ToBase64String(hash));
    }

    public PasswordVerification Verify(string password, string storedHash)
    {
        ArgumentNullException.ThrowIfNull(password);
        if (!TryParse(storedHash, out var iterations, out var salt, out var expected))
            return PasswordVerification.Failed;

        var actual = Derive(password, salt, iterations, expected.Length);
        // Compares every byte whatever the first difference, so the time taken says nothing about how close a guess was.
        if (!CryptographicOperations.FixedTimeEquals(actual, expected))
            return PasswordVerification.Failed;

        var weaker = iterations < _iterations || salt.Length < SaltBytes || expected.Length < HashBytes;
        return weaker ? PasswordVerification.SucceededButRehash : PasswordVerification.Succeeded;
    }

    private static byte[] Derive(string password, byte[] salt, int iterations, int length)
    {
        var bytes = Encoding.UTF8.GetBytes(Normalise(password));
        try
        {
            return Rfc2898DeriveBytes.Pbkdf2(bytes, salt, iterations, HashAlgorithmName.SHA256, length);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);   // don't leave the password's bytes lying in memory
        }
    }

    /// <summary>
    /// NIST SP 800-63B: normalise before hashing, so "é" typed as one character or as "e" + an accent is the same
    /// password. NFKC is chosen once, here; changing it later would break every stored hash. A string that is not valid
    /// Unicode (a lone surrogate) can't be normalised and is used as it is, the same way in Hash and Verify.
    /// </summary>
    private static string Normalise(string password)
    {
        try { return password.Normalize(NormalizationForm.FormKC); }
        catch (ArgumentException) { return password; }
    }

    private static bool TryParse(string? stored, out int iterations, out byte[] salt, out byte[] hash)
    {
        iterations = 0;
        salt = hash = [];
        var parts = stored?.Split('$');
        if (parts is not { Length: 4 } || parts[0] != Prefix) return false;
        if (!int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out iterations)
            || iterations < 1 || iterations > MaxStoredIterations) return false;
        try
        {
            salt = Convert.FromBase64String(parts[2]);
            hash = Convert.FromBase64String(parts[3]);
        }
        catch (FormatException)
        {
            return false;
        }
        return salt.Length > 0 && hash.Length > 0;
    }
}
