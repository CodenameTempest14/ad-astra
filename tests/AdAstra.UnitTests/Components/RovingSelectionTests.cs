using AdAstra.UI.Components.Tabs;
using Xunit;

namespace AdAstra.UnitTests.Components;

/// <summary>Arrow keys in the tabs and the segmented control (P05-UI-01): WAI-ARIA roving tabindex, disabled choices skipped.</summary>
[Trait("Category", "Fast")]
public sealed class RovingSelectionTests
{
    private static readonly bool[] AllOn = [false, false, false, false];

    [Theory]
    [InlineData(0, "ArrowRight", 1)]
    [InlineData(1, "ArrowLeft", 0)]
    [InlineData(3, "ArrowRight", 0)] // wraps
    [InlineData(0, "ArrowLeft", 3)]  // wraps
    [InlineData(2, "Home", 0)]
    [InlineData(1, "End", 3)]
    [InlineData(0, "ArrowDown", 1)]  // a vertical reader may use up/down
    [InlineData(1, "ArrowUp", 0)]
    public void Arrow_keys_move_the_choice(int current, string key, int expected) =>
        Assert.Equal(expected, RovingSelection.Move(AllOn, current, key));

    [Theory]
    [InlineData("Tab")]
    [InlineData("Enter")]
    [InlineData("a")]
    public void Other_keys_do_not_move_the_choice(string key) => Assert.Null(RovingSelection.Move(AllOn, 1, key));

    [Fact]
    public void Disabled_choices_are_skipped()
    {
        bool[] disabled = [false, true, true, false];
        Assert.Equal(3, RovingSelection.Move(disabled, 0, "ArrowRight"));
        Assert.Equal(0, RovingSelection.Move(disabled, 3, "ArrowLeft"));
    }

    [Fact]
    public void Home_and_End_skip_disabled_ends()
    {
        bool[] disabled = [true, false, false, true];
        Assert.Equal(1, RovingSelection.Move(disabled, 2, "Home"));
        Assert.Equal(2, RovingSelection.Move(disabled, 1, "End"));
    }

    [Fact]
    public void With_nothing_else_enabled_the_choice_stays() =>
        Assert.Equal(0, RovingSelection.Move([false, true, true], 0, "ArrowRight"));

    [Fact]
    public void With_nothing_enabled_no_key_moves() =>
        Assert.Null(RovingSelection.Move([true, true], 0, "ArrowRight"));
}
