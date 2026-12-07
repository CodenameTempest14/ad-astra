using AdAstra.UI.Components.Forms;
using Xunit;

namespace AdAstra.UnitTests.Components;

/// <summary>
/// The number input's rules (P05-UI-01). Tabler does these in its JavaScript, which Ad Astra does not ship (D-029), so they are
/// C# and tested here. The P05 fields that use it: points, test weight (at most 1,000), attempts, penalty %, time limit.
/// </summary>
[Trait("Category", "Fast")]
public sealed class NumberStepperTests
{
    [Theory]
    [InlineData("1", 0)]
    [InlineData("100", 0)]
    [InlineData("0.5", 1)]
    [InlineData("0.25", 2)]
    [InlineData("0.250", 2)] // trailing zeros of a decimal literal do not add precision
    public void Decimals_follow_the_step(string step, int decimals) =>
        Assert.Equal(decimals, NumberStepper.Decimals(decimal.Parse(step, System.Globalization.CultureInfo.InvariantCulture)));

    [Theory]
    [InlineData(5, 1, 10, 6)]
    [InlineData(5, -1, 10, 4)]
    [InlineData(10, 1, 10, 10)] // at max: stays
    [InlineData(1, -1, 10, 1)]  // at min: stays
    public void A_click_steps_and_stays_inside_the_bounds(int current, int direction, int max, int expected) =>
        Assert.Equal(expected, NumberStepper.StepBy(current, direction, 1m, 1m, max));

    [Fact]
    public void A_click_never_jumps_past_a_bound_even_with_a_big_step() =>
        Assert.Equal(1000m, NumberStepper.StepBy(950m, +1, 100m, 0m, 1000m));

    [Fact]
    public void A_fractional_step_keeps_its_decimals_and_does_not_drift() =>
        Assert.Equal(1.75m, NumberStepper.StepBy(1.5m, +1, 0.25m, 0m, 10m));

    [Fact]
    public void An_empty_field_starts_at_min_or_zero_without_a_step()
    {
        Assert.Equal(1m, NumberStepper.StepBy(null, +1, 1m, 1m, 99m));
        Assert.Equal(0m, NumberStepper.StepBy(null, -1, 1m, null, null));
    }

    [Fact]
    public void Without_bounds_the_value_goes_below_zero() =>
        Assert.Equal(-1m, NumberStepper.StepBy(0m, -1, 1m, null, null));

    [Theory]
    [InlineData(150, 100)]
    [InlineData(-3, 0)]
    [InlineData(42, 42)]
    public void Normalize_clamps_a_typed_value(int typed, int expected) =>
        Assert.Equal(expected, NumberStepper.Normalize(typed, 1m, 0m, 100m));

    [Fact]
    public void Normalize_rounds_to_the_step_decimals_half_away_from_zero()
    {
        Assert.Equal(2.13m, NumberStepper.Normalize(2.125m, 0.25m, null, null));
        Assert.Equal(3m, NumberStepper.Normalize(2.5m, 1m, null, null));
    }

    [Theory]
    [InlineData(1, -1, false)] // at min
    [InlineData(1, 1, true)]
    [InlineData(10, 1, false)] // at max
    [InlineData(10, -1, true)]
    public void A_button_at_its_bound_is_off(int current, int direction, bool can) =>
        Assert.Equal(can, NumberStepper.CanStep(current, direction, 1m, 10m));

    [Fact]
    public void Both_buttons_work_on_an_empty_field_or_without_bounds()
    {
        Assert.True(NumberStepper.CanStep(null, -1, 1m, 10m));
        Assert.True(NumberStepper.CanStep(null, +1, 1m, 10m));
        Assert.True(NumberStepper.CanStep(5m, -1, null, null));
    }

    [Theory]
    [InlineData("12", "12")]
    [InlineData(" 7 ", "7")]
    [InlineData("1.5", "1.5")]
    [InlineData("-2", "-2")]
    public void Typed_numbers_are_read_with_a_dot(string text, string expected)
    {
        Assert.True(NumberStepper.TryParse(text, out var value));
        Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void An_empty_field_reads_as_no_value(string? text)
    {
        Assert.True(NumberStepper.TryParse(text, out var value));
        Assert.Null(value);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("1,000")] // a comma is a thousands mark in some regions and a decimal point in others: refused, not guessed
    [InlineData("1e3")]
    [InlineData("12abc")]
    [InlineData("1.2.3")]
    public void Text_that_is_not_a_plain_number_is_refused(string text) =>
        Assert.False(NumberStepper.TryParse(text, out _));

    [Theory]
    [InlineData("1.5", "0.25", "1.50")]
    [InlineData("500", "100", "500")]
    [InlineData("3", "1", "3")]
    public void Format_shows_the_step_decimals_with_a_dot(string value, string step, string expected) =>
        Assert.Equal(expected, NumberStepper.Format(
            decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture),
            decimal.Parse(step, System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    public void Format_of_no_value_is_empty() => Assert.Equal("", NumberStepper.Format(null, 1m));

    [Fact]
    public void Format_uses_a_dot_even_in_a_comma_region()
    {
        var before = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            Assert.Equal("1.50", NumberStepper.Format(1.5m, 0.25m));
            Assert.True(NumberStepper.TryParse("1.5", out var v));
            Assert.Equal(1.5m, v);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = before;
        }
    }
}
