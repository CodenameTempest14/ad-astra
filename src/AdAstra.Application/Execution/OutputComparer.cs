using System.Globalization;
using System.Text.RegularExpressions;

namespace AdAstra.Application.Execution;

/// <summary>
/// Decides whether a program's output matches the expected output under a <see cref="ComparisonPolicy"/> (P03-12).
/// Pure functions: no I/O, no clock, no state. Nothing is changed silently: each rule changes exactly what its description says.
/// </summary>
public static partial class OutputComparer
{
    public static bool AreEqual(ComparisonPolicy policy, string expected, string actual)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(actual);

        return policy.Kind switch
        {
            ComparisonKind.Exact => string.Equals(expected, actual, StringComparison.Ordinal),
            ComparisonKind.IgnoreTrailingWhitespace => SameLines(NormaliseLines(expected), NormaliseLines(actual)),
            ComparisonKind.NumericTolerance => SameTokens(policy, expected, actual),
            _ => throw new ArgumentOutOfRangeException(nameof(policy), policy.Kind, "Unknown comparison kind."),
        };
    }

    // ---- IgnoreTrailingWhitespace ----

    // Only these two are "trailing whitespace". string.TrimEnd() with no arguments would also eat no-break spaces, form feeds
    // and other Unicode spaces, which the rule does not promise to forgive (s33 review finding 6).
    private static readonly char[] SpaceAndTab = [' ', '\t'];

    // Split at CRLF, CR or LF (so line endings stop mattering), cut spaces/tabs off each line's end, drop blank lines at the very end.
    // Leading whitespace, inner whitespace, blank lines in the middle and letter case are all kept.
    private static List<string> NormaliseLines(string text)
    {
        var lines = new List<string>();
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c != '\n' && c != '\r') continue;
            lines.Add(text[start..i].TrimEnd(SpaceAndTab));
            if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
            start = i + 1;
        }
        lines.Add(text[start..].TrimEnd(SpaceAndTab));

        var last = lines.Count;
        while (last > 0 && lines[last - 1].Length == 0) last--;
        lines.RemoveRange(last, lines.Count - last);
        return lines;
    }

    private static bool SameLines(List<string> a, List<string> b)
    {
        if (a.Count != b.Count) return false;
        for (var i = 0; i < a.Count; i++)
            if (!string.Equals(a[i], b[i], StringComparison.Ordinal)) return false;
        return true;
    }

    // ---- NumericTolerance ----

    // Words are separated by any whitespace, so spacing and line breaks between them are layout, not content.
    // A word is a number only if it is a plain decimal literal: optional sign, digits with an optional point, optional exponent.
    // "NaN", "Infinity", "0x10" and "1,5" are therefore words, compared character for character.
    private static bool SameTokens(ComparisonPolicy policy, string expected, string actual)
    {
        var a = expected.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var b = actual.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (a.Length != b.Length) return false;

        for (var i = 0; i < a.Length; i++)
        {
            if (string.Equals(a[i], b[i], StringComparison.Ordinal)) continue;
            if (!TryReadNumber(a[i], out var x) || !TryReadNumber(b[i], out var y)) return false;
            if (!WithinTolerance(policy, x, y)) return false;
        }
        return true;
    }

    private static bool TryReadNumber(string token, out double value)
    {
        value = 0;
        if (!DecimalLiteral().IsMatch(token)) return false;
        // "1e999" matches the pattern but overflows to infinity: not a usable number, so it stays a word.
        return double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);
    }

    private static bool WithinTolerance(ComparisonPolicy policy, double x, double y)
    {
        var difference = Math.Abs(x - y);
        if (difference <= policy.AbsoluteTolerance) return true;
        return difference <= policy.RelativeTolerance * Math.Max(Math.Abs(x), Math.Abs(y));
    }

    [GeneratedRegex(@"^[+-]?([0-9]+\.?[0-9]*|\.[0-9]+)([eE][+-]?[0-9]+)?$", RegexOptions.CultureInvariant)]
    private static partial Regex DecimalLiteral();
}
