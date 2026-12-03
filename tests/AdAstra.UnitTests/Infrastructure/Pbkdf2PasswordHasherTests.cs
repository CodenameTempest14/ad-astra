using System.Diagnostics;
using System.Text.RegularExpressions;
using AdAstra.Application.Accounts;
using AdAstra.Infrastructure.Security;
using Xunit;

namespace AdAstra.UnitTests.Infrastructure;

/// <summary>
/// P04-02 / D-037: PBKDF2-HMAC-SHA256, 600,000 iterations, 16-byte salt, 32-byte hash, stored as
/// <c>PBKDF2-SHA256$iterations$salt$hash</c>. Most tests use a small iteration count for speed; the ones that
/// prove the production setting use the default constructor.
/// </summary>
[Trait("Category", "Fast")]
public sealed class Pbkdf2PasswordHasherTests(ITestOutputHelper output)
{
    private readonly Pbkdf2PasswordHasher _fast = new(iterations: 1_000);

    // RFC 7914 §11 PBKDF2-HMAC-SHA256 test vectors (also reproduced with Python hashlib.pbkdf2_hmac in s39, not by
    // this code). Only the first 32 bytes are kept, because D-037 stores a 32-byte hash.
    [Theory]
    [InlineData("passwd", "PBKDF2-SHA256$1$c2FsdA==$VawEblbjCJ/sFpHCJUS2BflBhSFt3gRl5oudV8INrLw=")]
    [InlineData("Password", "PBKDF2-SHA256$80000$TmFDbA==$TdzY9guYviGDDO5e8icB+WQaRBjQTAQUrv8Ih2s0q1Y=")]
    public void A_published_test_vector_verifies(string password, string stored)
    {
        // Both vectors use fewer iterations than 600,000, so they verify AND ask for a stronger hash.
        Assert.Equal(PasswordVerification.SucceededButRehash, new Pbkdf2PasswordHasher().Verify(password, stored));
    }

    [Theory]
    [InlineData("Passwd")]     // letter case
    [InlineData("passwd ")]    // a trailing space is part of the password
    [InlineData("passw")]
    [InlineData("")]
    public void Anything_but_the_exact_password_fails(string attempt)
        => Assert.Equal(PasswordVerification.Failed,
            new Pbkdf2PasswordHasher().Verify(attempt, "PBKDF2-SHA256$1$c2FsdA==$VawEblbjCJ/sFpHCJUS2BflBhSFt3gRl5oudV8INrLw="));

    [Fact]
    public void A_fresh_hash_has_the_D037_shape_and_production_settings()
    {
        var stored = new Pbkdf2PasswordHasher().Hash("Correct-Horse-9");

        var m = Regex.Match(stored, @"^PBKDF2-SHA256\$(\d+)\$([A-Za-z0-9+/=]+)\$([A-Za-z0-9+/=]+)$");
        Assert.True(m.Success, stored);
        Assert.Equal("600000", m.Groups[1].Value);
        Assert.Equal(16, Convert.FromBase64String(m.Groups[2].Value).Length);
        Assert.Equal(32, Convert.FromBase64String(m.Groups[3].Value).Length);
        Assert.DoesNotContain("Correct-Horse-9", stored);
    }

    [Fact]
    public void A_password_verifies_against_its_own_hash_and_needs_no_rehash()
    {
        var stored = _fast.Hash("Correct-Horse-9");

        Assert.Equal(PasswordVerification.Succeeded, _fast.Verify("Correct-Horse-9", stored));
        Assert.Equal(PasswordVerification.Failed, _fast.Verify("correct-horse-9", stored));
    }

    [Fact]
    public void The_same_password_hashed_twice_gives_two_different_values()
        => Assert.NotEqual(_fast.Hash("Correct-Horse-9"), _fast.Hash("Correct-Horse-9"));   // random salt each time

    [Fact]
    public void A_hash_made_with_fewer_iterations_asks_for_a_rehash_only_when_the_password_is_right()
    {
        var weak = new Pbkdf2PasswordHasher(iterations: 500).Hash("Correct-Horse-9");

        Assert.Equal(PasswordVerification.SucceededButRehash, _fast.Verify("Correct-Horse-9", weak));
        Assert.Equal(PasswordVerification.Failed, _fast.Verify("wrong", weak));   // never a hint for a wrong password
    }

    [Fact]
    public void A_hash_made_with_more_iterations_than_today_still_verifies_and_is_kept()
    {
        var stronger = new Pbkdf2PasswordHasher(iterations: 2_000).Hash("Correct-Horse-9");
        Assert.Equal(PasswordVerification.Succeeded, _fast.Verify("Correct-Horse-9", stronger));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not a hash")]
    [InlineData("PBKDF2-SHA256$1000$c2FsdA==")]                                    // a part missing
    [InlineData("PBKDF2-SHA1$1000$c2FsdA==$VawEblbjCJ/sFpHCJUS2BflBhSFt3gRl5oudV8INrLw=")]   // another algorithm
    [InlineData("PBKDF2-SHA256$abc$c2FsdA==$VawEblbjCJ/sFpHCJUS2BflBhSFt3gRl5oudV8INrLw=")]  // iterations not a number
    [InlineData("PBKDF2-SHA256$0$c2FsdA==$VawEblbjCJ/sFpHCJUS2BflBhSFt3gRl5oudV8INrLw=")]
    [InlineData("PBKDF2-SHA256$-5$c2FsdA==$VawEblbjCJ/sFpHCJUS2BflBhSFt3gRl5oudV8INrLw=")]
    [InlineData("PBKDF2-SHA256$2147483647$c2FsdA==$VawEblbjCJ/sFpHCJUS2BflBhSFt3gRl5oudV8INrLw=")] // would freeze sign-in
    [InlineData("PBKDF2-SHA256$1000$!!notbase64!!$VawEblbjCJ/sFpHCJUS2BflBhSFt3gRl5oudV8INrLw=")]
    [InlineData("PBKDF2-SHA256$1000$c2FsdA==$")]                                   // empty hash part
    public void A_damaged_stored_value_fails_quietly_and_never_throws(string stored)
    {
        var watch = Stopwatch.StartNew();
        Assert.Equal(PasswordVerification.Failed, _fast.Verify("passwd", stored));
        Assert.True(watch.ElapsedMilliseconds < 2_000, $"took {watch.ElapsedMilliseconds} ms");
    }

    [Fact]
    public void The_same_letters_typed_in_two_Unicode_forms_are_the_same_password()
    {
        // "é" as one character (U+00E9) or as "e" + combining accent (U+0065 U+0301), which some keyboards send.
        // NIST SP 800-63B: normalise before hashing (we use NFKC).
        var stored = _fast.Hash("Café-pass-1");
        Assert.Equal(PasswordVerification.Succeeded, _fast.Verify("Café-pass-1", stored));
    }

    [Fact]
    public void A_null_password_is_a_programming_error()
    {
        Assert.Throws<ArgumentNullException>(() => _fast.Hash(null!));
        Assert.Throws<ArgumentNullException>(() => _fast.Verify(null!, _fast.Hash("x")));
    }

    [Fact]
    public void Iteration_counts_below_one_are_refused_when_the_hasher_is_made()
        => Assert.Throws<ArgumentOutOfRangeException>(() => new Pbkdf2PasswordHasher(iterations: 0));

    [Fact]
    public void One_sign_in_check_at_the_production_setting_is_measured_and_stays_under_two_seconds()
    {
        var hasher = new Pbkdf2PasswordHasher();
        var stored = hasher.Hash("Correct-Horse-9");

        var watch = Stopwatch.StartNew();
        var result = hasher.Verify("Correct-Horse-9", stored);
        watch.Stop();

        output.WriteLine($"PBKDF2-SHA256 x 600,000 verify: {watch.ElapsedMilliseconds} ms");
        Assert.Equal(PasswordVerification.Succeeded, result);
        Assert.True(watch.ElapsedMilliseconds < 2_000, $"one verify took {watch.ElapsedMilliseconds} ms");
    }
}
