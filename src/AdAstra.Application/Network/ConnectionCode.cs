using System.Security.Cryptography;
using System.Text;

namespace AdAstra.Application.Network;

/// <summary>
/// The code a lab PC types to trust the host (D-046). It is the first 80 bits (10 bytes) of the SHA-256 hash of the
/// host certificate, written in Crockford base32 as <c>XXXX-XXXX-XXXX-XXXX</c>.
/// <para>Why 80 bits: to pass as our host, an attacker would need a certificate whose hash starts with the same 80
/// bits (a second preimage, about 2^80 tries), which is out of reach for anyone in a classroom; 16 characters is
/// still short enough to type. Why Crockford: no I, L, O or U, and O/I/L typed by mistake are read as 0/1.</para>
/// <para>The code is not a secret (it is written on the board); it is what the lab PC checks the server against.</para>
/// </summary>
public static class ConnectionCode
{
    /// <summary>Bytes of the SHA-256 hash the code keeps (80 bits = 16 base32 characters).</summary>
    public const int FingerprintBytes = 10;

    private const int Characters = FingerprintBytes * 8 / 5;
    private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    /// <summary>The code for a certificate, from its DER bytes (<c>X509Certificate2.RawData</c>).</summary>
    public static string For(ReadOnlySpan<byte> certificateDer)
    {
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(certificateDer, hash);
        var plain = Base32(hash[..FingerprintBytes]);
        return string.Join('-', plain[..4], plain[4..8], plain[8..12], plain[12..]);
    }

    /// <summary>
    /// Reads what a person typed: spaces and dashes ignored, any case, O read as 0, I and L as 1. Gives the code in
    /// its written form; false for anything that is not exactly 16 characters of the alphabet.
    /// </summary>
    public static bool TryNormalize(string? typed, out string code)
    {
        code = "";
        if (typed is null) return false;

        var plain = new StringBuilder(Characters);
        foreach (var raw in typed)
        {
            if (raw is ' ' or '-') continue;
            var c = char.ToUpperInvariant(raw) switch
            {
                'O' => '0',
                'I' or 'L' => '1',
                var other => other,
            };
            if (Alphabet.IndexOf(c, StringComparison.Ordinal) < 0) return false;
            plain.Append(c);
            if (plain.Length > Characters) return false;
        }
        if (plain.Length != Characters) return false;

        var s = plain.ToString();
        code = string.Join('-', s[..4], s[4..8], s[8..12], s[12..]);
        return true;
    }

    /// <summary>
    /// True only when <paramref name="typed"/> is a well-formed code AND equals the code of this certificate.
    /// Anything else (no code, a malformed code, another certificate) is false: the caller refuses the server.
    /// </summary>
    public static bool Matches(string? typed, ReadOnlySpan<byte> certificateDer)
    {
        if (!TryNormalize(typed, out var code)) return false;
        var expected = For(certificateDer);
        // All 16 characters compared; the code is not secret, but a fixed-time compare costs nothing.
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(code), Encoding.ASCII.GetBytes(expected));
    }

    private static string Base32(ReadOnlySpan<byte> bytes)
    {
        var result = new StringBuilder(bytes.Length * 8 / 5);
        int buffer = 0, bits = 0;
        foreach (var b in bytes)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                bits -= 5;
                result.Append(Alphabet[(buffer >> bits) & 31]);
            }
        }
        return result.ToString();
    }
}
