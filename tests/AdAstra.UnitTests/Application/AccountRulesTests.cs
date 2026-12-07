using AdAstra.Application.Accounts;
using Xunit;

namespace AdAstra.UnitTests.Application;

/// <summary>
/// P04-03: the two input rules the authentication service applies before it touches the database.
/// D-041 password policy, and the username rule from the owner's s39 review (SQLite NOCASE folds ASCII only,
/// so usernames are ASCII letters, digits and <c>.</c> <c>_</c> <c>-</c>).
/// </summary>
[Trait("Category", "Fast")]
public class AccountRulesTests
{
    // ---- D-041 password policy --------------------------------------------------------------------

    [Theory]
    [InlineData("Abcdef1!")]            // exactly 8, every class once
    [InlineData("correct Horse 9")]     // a space counts as a special character
    [InlineData("Ñandú-2026x")]         // non-ASCII letters count as upper/lower
    public void A_password_that_meets_every_rule_has_no_problems(string password)
    {
        Assert.Empty(PasswordPolicy.Check(password, minimumLength: 8));
    }

    [Theory]
    [InlineData("Abcde1!", PasswordProblem.TooShort)]          // 7 characters
    [InlineData("abcdef1!", PasswordProblem.NoUppercase)]
    [InlineData("ABCDEF1!", PasswordProblem.NoLowercase)]
    [InlineData("Abcdefg!", PasswordProblem.NoDigit)]
    [InlineData("Abcdefg1", PasswordProblem.NoSpecialCharacter)]
    public void Each_missing_rule_is_reported_on_its_own(string password, PasswordProblem expected)
    {
        Assert.Equal([expected], PasswordPolicy.Check(password, minimumLength: 8));
    }

    [Fact]
    public void Every_unmet_rule_is_reported_so_the_form_can_list_them_all()
    {
        Assert.Equal(
            [PasswordProblem.TooShort, PasswordProblem.NoUppercase, PasswordProblem.NoDigit, PasswordProblem.NoSpecialCharacter],
            PasswordPolicy.Check("abc", minimumLength: 8));
    }

    [Fact]
    public void An_empty_or_missing_password_fails_every_rule()
    {
        Assert.Equal(5, PasswordPolicy.Check("", 8).Count);
        Assert.Equal(5, PasswordPolicy.Check(null, 8).Count);
    }

    [Fact]
    public void A_higher_configured_minimum_is_applied()
    {
        Assert.Equal([PasswordProblem.TooShort], PasswordPolicy.Check("Abcdefgh1!", minimumLength: 12));
        Assert.Empty(PasswordPolicy.Check("Abcdefghij1!", minimumLength: 12));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(-1)]
    public void The_minimum_never_goes_below_8_whatever_the_setting_says(int configured)
    {
        Assert.Equal(8, PasswordPolicy.EffectiveMinimumLength(configured));
        Assert.Equal([PasswordProblem.TooShort], PasswordPolicy.Check("Abcde1!", configured));
    }

    [Fact]
    public void Length_counts_characters_not_UTF16_units()
    {
        // 7 characters, one of them outside the Basic Multilingual Plane (two UTF-16 units): still too short.
        Assert.Equal([PasswordProblem.TooShort], PasswordPolicy.Check("Abcd1!\U0001F600", 8));
    }

    // ---- Username rule (owner, s39 review of decision 7) ------------------------------------------

    [Theory]
    [InlineData("admin")]
    [InlineData("2026-00123")]          // student number
    [InlineData("j.dela_cruz-2")]
    [InlineData("A")]
    public void Ascii_letters_digits_dot_underscore_and_dash_are_allowed(string username)
    {
        Assert.True(UsernameRule.IsValid(username));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("peña")]                // non-ASCII letter: NOCASE would not fold it
    [InlineData("Ｊuan")]               // full-width letter
    [InlineData("juan dela")]           // space
    [InlineData("juan@school")]
    [InlineData("x'--")]
    [InlineData(null)]
    public void Anything_else_is_refused(string? username)
    {
        Assert.False(UsernameRule.IsValid(username));
    }

    [Fact]
    public void A_username_longer_than_the_column_is_refused()
    {
        Assert.True(UsernameRule.IsValid(new string('a', UsernameRule.MaxLength)));
        Assert.False(UsernameRule.IsValid(new string('a', UsernameRule.MaxLength + 1)));
    }
}
