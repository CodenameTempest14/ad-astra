using AdAstra.Application.Accounts;
using Xunit;

namespace AdAstra.UnitTests.Application;

/// <summary>
/// P04-UI-03 (owner decision s47): when an administrator creates an account or resets a password, the APP makes the
/// temporary password, so nobody has to invent a weak one. It must always satisfy the password rules (D-041), be
/// long enough for the configured minimum, differ every time and avoid look-alike characters (it is read off a
/// screen and typed by someone else).
/// </summary>
[Trait("Category", "Fast")]
public sealed class TemporaryPasswordTests
{
    [Theory]
    [InlineData(8)]
    [InlineData(12)]
    [InlineData(20)]
    [InlineData(40)]
    public void Every_generated_password_meets_the_rules_and_the_minimum_length(int minimum)
    {
        for (var i = 0; i < 300; i++)
        {
            var password = TemporaryPassword.Generate(minimum);

            Assert.Empty(PasswordPolicy.Check(password, minimum));
            Assert.True(password.Length >= minimum, $"'{password.Length}' chars is shorter than {minimum}");
        }
    }

    [Fact]
    public void The_default_is_at_least_twelve_characters_even_when_the_minimum_is_eight()
    {
        Assert.All(Enumerable.Range(0, 50), _ => Assert.True(TemporaryPassword.Generate(8).Length >= 12));
    }

    [Fact]
    public void Two_passwords_are_never_the_same()
    {
        var many = Enumerable.Range(0, 500).Select(_ => TemporaryPassword.Generate(8)).ToList();

        Assert.Equal(many.Count, many.Distinct().Count());
    }

    [Fact]
    public void Look_alike_characters_are_never_used()
    {
        foreach (var password in Enumerable.Range(0, 300).Select(_ => TemporaryPassword.Generate(8)))
            Assert.DoesNotContain(password, c => "0O1lI".Contains(c));
    }

    [Fact]
    public void Letters_and_digits_vary_between_positions()
    {
        // Guards against a generator that always puts the same kind of character in the same place.
        var passwords = Enumerable.Range(0, 200).Select(_ => TemporaryPassword.Generate(8)).ToList();

        Assert.True(passwords.Select(p => char.IsUpper(p[0])).Distinct().Count() == 2, "first character is always the same kind");
        Assert.True(passwords.Select(p => char.IsDigit(p[1])).Distinct().Count() == 2, "second character is always the same kind");
    }
}
