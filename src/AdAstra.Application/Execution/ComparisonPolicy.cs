using System.Globalization;

namespace AdAstra.Application.Execution;

/// <summary>How a test case's expected output is compared with what the program printed (F-TCH-07, MASTER-PLAN §9.3).</summary>
public enum ComparisonKind
{
    /// <summary>Character for character. Nothing is trimmed or normalised.</summary>
    Exact,
    /// <summary>Line endings, spaces/tabs at the end of a line, and blank lines at the end of the output are ignored. Everything else must match.</summary>
    IgnoreTrailingWhitespace,
    /// <summary>Output is read as words; plain decimal numbers match when close enough, every other word must match exactly.</summary>
    NumericTolerance,
}

/// <summary>
/// One comparison rule, as the teacher picks it for a test case. A value, so it can be stored with the test and shown on screen.
/// Use the factories (<see cref="Exact"/>, <see cref="IgnoreTrailingWhitespace"/>, <see cref="NumericTolerance"/>) rather than the constructor.
/// </summary>
/// <param name="Kind">The rule.</param>
/// <param name="AbsoluteTolerance">Only for <see cref="ComparisonKind.NumericTolerance"/>: the biggest allowed difference between two numbers.</param>
/// <param name="RelativeTolerance">Only for <see cref="ComparisonKind.NumericTolerance"/>: the biggest allowed difference as a fraction of the larger number (0.01 = 1 %).</param>
public sealed record ComparisonPolicy(ComparisonKind Kind, double AbsoluteTolerance = 0, double RelativeTolerance = 0)
{
    public static ComparisonPolicy Exact { get; } = new(ComparisonKind.Exact);

    public static ComparisonPolicy IgnoreTrailingWhitespace { get; } = new(ComparisonKind.IgnoreTrailingWhitespace);

    /// <summary>Two numbers match when they differ by at most <paramref name="absolute"/>, or by at most <paramref name="relative"/> of the larger one. Both zero means equal numbers only.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A tolerance is negative, NaN or infinite.</exception>
    public static ComparisonPolicy NumericTolerance(double absolute, double relative = 0)
    {
        if (!double.IsFinite(absolute) || absolute < 0)
            throw new ArgumentOutOfRangeException(nameof(absolute), absolute, "The absolute tolerance must be a finite number, zero or more.");
        if (!double.IsFinite(relative) || relative < 0)
            throw new ArgumentOutOfRangeException(nameof(relative), relative, "The relative tolerance must be a finite number, zero or more.");
        return new ComparisonPolicy(ComparisonKind.NumericTolerance, absolute, relative);
    }

    /// <summary>A plain-language sentence for the teacher screen: the rule must be visible, never silent (MASTER-PLAN §9.3).</summary>
    public string Describe() => Kind switch
    {
        ComparisonKind.Exact =>
            "Exact: the output must match character for character, including line endings, spaces and capital letters.",
        ComparisonKind.IgnoreTrailingWhitespace =>
            "Ignore trailing whitespace: line endings (Windows or Unix), spaces and tabs at the end of a line, and blank lines at the end are ignored. Everything else, including spaces inside a line, must match.",
        ComparisonKind.NumericTolerance =>
            "Numeric tolerance: words must match exactly (spacing and line breaks between them are ignored); "
            + $"numbers may differ by at most {AbsoluteTolerance.ToString("R", CultureInfo.InvariantCulture)}"
            + $" or by {(RelativeTolerance * 100).ToString("R", CultureInfo.InvariantCulture)} % of the larger number.",
        _ => throw new ArgumentOutOfRangeException(nameof(Kind), Kind, "Unknown comparison kind."),
    };
}
