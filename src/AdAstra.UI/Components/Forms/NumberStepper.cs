using System.Globalization;

namespace AdAstra.UI.Components.Forms;

/// <summary>
/// The rules behind <c>NumberInput</c> (template `number-input`). Tabler draws this control with its own JavaScript, which Ad Astra
/// does not ship (D-029), so stepping, bounds, rounding and reading typed text are done here, in C#, where they can be tested.
/// Numbers are read and written with a dot as the decimal point whatever the Windows region is (invariant culture).
/// </summary>
public static class NumberStepper
{
    /// <summary>How many decimals a value keeps: as many as the step has (step 0.25 keeps 2, step 1 keeps 0).</summary>
    // Dividing by 1.000…0 (28 decimals) drops trailing zeros, so 0.250m has scale 2, not 3.
    public static int Decimals(decimal step) => Math.Abs(step / 1.0000000000000000000000000000m).Scale;

    /// <summary>Rounds to the step's decimals (half away from zero) and keeps the value inside min..max.</summary>
    public static decimal Normalize(decimal value, decimal step, decimal? min, decimal? max)
    {
        var rounded = Math.Round(value, Decimals(step), MidpointRounding.AwayFromZero);
        if (min is { } lo && rounded < lo) return lo;
        if (max is { } hi && rounded > hi) return hi;
        return rounded;
    }

    /// <summary>One click of a button: <paramref name="direction"/> is +1 or -1. An empty field starts at min (or 0), without a step.</summary>
    public static decimal StepBy(decimal? current, int direction, decimal step, decimal? min, decimal? max) =>
        current is { } value
            ? Normalize(value + Math.Sign(direction) * step, step, min, max)
            : Normalize(min ?? 0m, step, min, max);

    /// <summary>False when the value already sits at the bound in that direction (the button is drawn disabled, like Tabler's).</summary>
    public static bool CanStep(decimal? current, int direction, decimal? min, decimal? max) => current switch
    {
        null => true,
        { } v when direction < 0 => min is not { } lo || v > lo,
        { } v => max is not { } hi || v < hi,
    };

    private const NumberStyles Plain =
        NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite | NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;

    /// <summary>Reads typed text. Empty means "no value" (true, null). Anything that is not a plain number is refused (false).</summary>
    public static bool TryParse(string? text, out decimal? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text)) return true;
        if (!decimal.TryParse(text, Plain, CultureInfo.InvariantCulture, out var parsed)) return false;
        value = parsed;
        return true;
    }

    /// <summary>The text shown in the field: the step's decimals, dot as the decimal point, empty for no value.</summary>
    public static string Format(decimal? value, decimal step) =>
        value is { } v ? v.ToString("F" + Decimals(step), CultureInfo.InvariantCulture) : "";
}
