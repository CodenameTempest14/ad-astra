using AdAstra.UI.Components.Shell;
using Xunit;

namespace AdAstra.UnitTests.Shell;

[Trait("Category", "Fast")]
public sealed class UserInitialsTests
{
    [Theory]
    [InlineData("Sample Teacher", "ST")]
    [InlineData("ana", "A")]
    [InlineData("  maria   de la cruz ", "MD")]
    [InlineData("Émile Zola", "ÉZ")]
    public void Takes_the_first_letter_of_the_first_two_words(string name, string expected)
    {
        Assert.Equal(expected, UserInitials.From(name));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Blank_name_gives_a_question_mark(string? name)
    {
        Assert.Equal("?", UserInitials.From(name));
    }
}
