using AdAstra.UI.Components.Forms;
using Xunit;

namespace AdAstra.UnitTests.Components;

/// <summary>The strength bar of the password field (P04-UI-01). It is feedback only: the real rule is PasswordPolicy (D-041).</summary>
[Trait("Category", "Fast")]
public sealed class PasswordStrengthTests
{
    [Fact]
    public void Empty_password_has_no_level_and_no_filled_segments()
    {
        var s = PasswordStrength.Rate("", 8);
        Assert.Null(s.Level);
        Assert.Equal(0, s.Segments);
    }

    [Theory]
    [InlineData("a", "weak", 1)]                 // 4 unmet rules
    [InlineData("abc", "weak", 1)]               // length, upper, digit, special unmet = 4... still weak
    [InlineData("abcdefgh", "weak", 1)]          // upper, digit, special unmet = 3
    [InlineData("Abcdefgh", "fair", 2)]          // digit, special unmet = 2
    [InlineData("Abcdefg1", "good", 3)]          // special unmet = 1
    [InlineData("Abcdef1!", "strong", 4)]        // all rules met
    public void Level_follows_the_number_of_unmet_rules(string password, string level, int segments)
    {
        var s = PasswordStrength.Rate(password, 8);
        Assert.Equal(level, s.Level);
        Assert.Equal(segments, s.Segments);
    }

    [Fact]
    public void A_raised_minimum_length_lowers_the_rating()
    {
        Assert.Equal("strong", PasswordStrength.Rate("Abcdef1!", 8).Level);
        Assert.Equal("good", PasswordStrength.Rate("Abcdef1!", 12).Level);   // too short for 12
    }

    [Fact]
    public void Level_names_match_what_the_user_reads()
    {
        Assert.Equal("Weak", PasswordStrength.Label("weak"));
        Assert.Equal("Fair", PasswordStrength.Label("fair"));
        Assert.Equal("Good", PasswordStrength.Label("good"));
        Assert.Equal("Strong", PasswordStrength.Label("strong"));
    }
}
