using AdAstra.UI.Components.Avatar;
using Xunit;

namespace AdAstra.UnitTests.Components;

/// <summary>The initials shown in an avatar when there is no photo (P04-UI-01).</summary>
[Trait("Category", "Fast")]
public sealed class AvatarInitialsTests
{
    [Theory]
    [InlineData("Ada Lovelace", "AL")]
    [InlineData("ada lovelace", "AL")]
    [InlineData("Ada", "A")]
    [InlineData("  Ada   Byron   Lovelace ", "AL")]   // first and last word
    [InlineData("Ñandú Ibáñez", "ÑI")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    [InlineData(null, "")]
    public void Initials_are_the_first_letters_of_the_first_and_last_word(string? name, string expected)
        => Assert.Equal(expected, AvatarInitials.From(name));

    [Fact]
    public void A_name_that_starts_with_a_symbol_uses_the_first_letter_it_finds()
        => Assert.Equal("AL", AvatarInitials.From("(Ada) Lovelace"));

    [Fact]
    public void A_name_with_no_letters_gives_no_initials_so_the_icon_shows()
        => Assert.Equal("", AvatarInitials.From("123 456"));
}
