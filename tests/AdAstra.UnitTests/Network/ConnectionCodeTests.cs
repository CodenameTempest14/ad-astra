using System.Security.Cryptography;
using AdAstra.Application.Network;
using Xunit;

namespace AdAstra.UnitTests.Network;

/// <summary>D-046: the connection code is a truncated SHA-256 fingerprint of the host certificate, written so a
/// person can type it. The lab client trusts a server only when the code matches exactly (fails closed).</summary>
[Trait("Category", "Fast")]
public class ConnectionCodeTests
{
    // Stand-ins for certificate bytes: the rule only hashes bytes, so any bytes will do here.
    private static readonly byte[] CertA = [1, 2, 3, 4, 5];
    private static readonly byte[] CertB = [1, 2, 3, 4, 6];

    [Fact]
    public void Code_is_four_groups_of_four_characters_from_the_crockford_alphabet()
    {
        var code = ConnectionCode.For(CertA);

        Assert.Matches("^[0-9A-HJKMNP-TV-Z]{4}-[0-9A-HJKMNP-TV-Z]{4}-[0-9A-HJKMNP-TV-Z]{4}-[0-9A-HJKMNP-TV-Z]{4}$", code);
    }

    [Fact]
    public void Code_is_the_first_80_bits_of_the_sha256_in_base32()
    {
        // Worked out by hand from the hash so the test does not repeat the code's own steps:
        // SHA-256 of {1,2,3,4,5}, first 10 bytes, big-endian base32, Crockford alphabet.
        var hash = SHA256.HashData(CertA);
        var expected = ReferenceBase32(hash.AsSpan(0, 10));

        Assert.Equal(expected, ConnectionCode.For(CertA).Replace("-", "", StringComparison.Ordinal));
    }

    [Fact]
    public void Same_certificate_gives_the_same_code_and_a_different_one_a_different_code()
    {
        Assert.Equal(ConnectionCode.For(CertA), ConnectionCode.For(CertA.ToArray()));
        Assert.NotEqual(ConnectionCode.For(CertA), ConnectionCode.For(CertB));
    }

    [Fact]
    public void Matches_the_right_certificate()
        => Assert.True(ConnectionCode.Matches(ConnectionCode.For(CertA), CertA));

    [Fact]
    public void Refuses_a_different_certificate()
        => Assert.False(ConnectionCode.Matches(ConnectionCode.For(CertA), CertB));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("ABCD")]                    // too short
    [InlineData("ABCD-EFGH-JKMN-PQRS-TVWX")] // too long
    [InlineData("ABCD-EFGH-JKMN-PQR!")]     // not in the alphabet
    [InlineData("ABCD-EFGH-JKMN-PQRU")]     // U is not in the Crockford alphabet
    public void Refuses_input_that_is_not_a_code(string? typed)
    {
        Assert.False(ConnectionCode.TryNormalize(typed, out _));
        Assert.False(ConnectionCode.Matches(typed, CertA));
    }

    [Fact]
    public void Accepts_the_code_typed_in_lower_case_with_spaces_and_without_dashes()
    {
        var code = ConnectionCode.For(CertA);
        var typed = " " + code.Replace("-", " ", StringComparison.Ordinal).ToLowerInvariant() + " ";

        Assert.True(ConnectionCode.TryNormalize(typed, out var normalized));
        Assert.Equal(code, normalized);
        Assert.True(ConnectionCode.Matches(code.Replace("-", "", StringComparison.Ordinal), CertA));
    }

    [Fact]
    public void Reads_the_letters_people_confuse_with_digits_as_those_digits()
    {
        // Crockford: O is read as 0, I and L as 1. A code with 0 and 1 typed as O and I/L must still match.
        var code = ConnectionCode.For(CertA);
        var confused = code.Replace('0', 'O').Replace('1', 'I');

        Assert.True(ConnectionCode.TryNormalize(confused, out var normalized));
        Assert.Equal(code, normalized);
        Assert.True(ConnectionCode.TryNormalize(code.Replace('1', 'l'), out var fromL));
        Assert.Equal(code, fromL);
    }

    [Fact]
    public void Every_single_character_change_is_refused()
    {
        // The pin must compare all 16 characters, not a prefix.
        var code = ConnectionCode.For(CertA).Replace("-", "", StringComparison.Ordinal);
        for (var i = 0; i < code.Length; i++)
        {
            var other = code[i] == 'Z' ? 'Y' : 'Z';
            var changed = code[..i] + other + code[(i + 1)..];
            Assert.False(ConnectionCode.Matches(changed, CertA), $"character {i} changed but still matched");
        }
    }

    private static string ReferenceBase32(ReadOnlySpan<byte> bytes)
    {
        const string alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
        var bits = string.Concat(bytes.ToArray().Select(b => Convert.ToString(b, 2).PadLeft(8, '0')));
        return string.Concat(Enumerable.Range(0, bits.Length / 5).Select(i => alphabet[Convert.ToInt32(bits.Substring(i * 5, 5), 2)]));
    }
}
