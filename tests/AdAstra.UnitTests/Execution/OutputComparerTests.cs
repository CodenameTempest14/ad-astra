using AdAstra.Application.Execution;
using Xunit;

namespace AdAstra.UnitTests.Execution;

/// <summary>P03-12 / F-TCH-07: the three output comparison policies. Every rule here is the visible, tested definition (MASTER-PLAN §9.3).</summary>
public class OutputComparerTests
{
    // ---- Exact: nothing is changed, nothing is forgiven ----

    [Theory]
    [Trait("Category", "Fast")]
    [InlineData("42\n", "42\n", true)]
    [InlineData("", "", true)]
    [InlineData("42\n", "42", false)]          // newline at the end matters
    [InlineData("42", "42\n", false)]
    [InlineData("42\n", "42\r\n", false)]      // line endings matter
    [InlineData("a b", "a  b", false)]          // inner spaces matter
    [InlineData("42 \n", "42\n", false)]        // trailing space matters
    [InlineData("Hello", "hello", false)]       // capitalisation matters
    [InlineData("1.0", "1.00", false)]          // no numeric reading
    public void Exact_means_character_for_character(string expected, string actual, bool matches)
        => Assert.Equal(matches, OutputComparer.AreEqual(ComparisonPolicy.Exact, expected, actual));

    // ---- IgnoreTrailingWhitespace: only line endings, trailing spaces/tabs and trailing blank lines are forgiven ----

    [Theory]
    [Trait("Category", "Fast")]
    [InlineData("42\n", "42", true)]                     // missing final newline
    [InlineData("42", "42\n\n\n", true)]                 // extra blank lines at the end
    [InlineData("a\nb\n", "a\r\nb\r\n", true)]           // CRLF vs LF
    [InlineData("a\nb\n", "a\rb\r", true)]               // lone CR
    [InlineData("a \t\nb\n", "a\nb\n", true)]            // trailing spaces and tabs on a line
    [InlineData("a\nb", "a \nb   \n  \n", true)]         // trailing whitespace-only lines
    [InlineData("", "\n\n", true)]                       // nothing vs only blank lines
    [InlineData("", "   ", true)]
    [InlineData("a b", "a  b", false)]                   // inner spaces are NOT collapsed
    [InlineData(" a", "a", false)]                       // leading spaces are NOT trimmed
    [InlineData("a\n\nb", "a\nb", false)]                // a blank line in the middle is a difference
    [InlineData("\na", "a", false)]                      // a blank line at the start is a difference
    [InlineData("Hello", "hello", false)]                // capitalisation still matters
    [InlineData("a\nb", "a b", false)]                   // a line break is not a space
    [InlineData("1.0", "1.00", false)]                   // no numeric reading
    [InlineData("total", "total ", false)]          // a no-break space is not a space/tab (s33 review finding 6)
    [InlineData("total", "total\f", false)]              // form feed is content too
    [InlineData("total", "total\v", false)]              // vertical tab
    [InlineData("total", "total　", false)]          // ideographic space
    public void IgnoreTrailingWhitespace_forgives_only_trailing_differences(string expected, string actual, bool matches)
        => Assert.Equal(matches, OutputComparer.AreEqual(ComparisonPolicy.IgnoreTrailingWhitespace, expected, actual));

    // ---- NumericTolerance ----

    [Theory]
    [Trait("Category", "Fast")]
    [InlineData("3.14159", "3.1416", 0.001, 0, true)]     // within absolute tolerance
    [InlineData("3.14159", "3.1416", 0.000001, 0, false)] // outside absolute tolerance
    [InlineData("100", "101", 0, 0.02, true)]             // 1 % off, 2 % allowed
    [InlineData("100", "103", 0, 0.02, false)]            // 3 % off, 2 % allowed
    [InlineData("1000000", "1000001", 0, 0.00001, true)]  // relative scales with the size
    [InlineData("0", "0.0000001", 0, 0.5, false)]         // relative tolerance never rescues a difference from zero
    [InlineData("0", "0.0000001", 0.001, 0, true)]        // ...absolute does
    [InlineData("0", "0.0000001", 0.001, 0.5, true)]      // either rule is enough
    [InlineData("1.5", "1.5", 0, 0, true)]                // zero tolerance = equal numbers only
    [InlineData("1.5", "1.50", 0, 0, true)]               // same number, different text
    [InlineData("1e3", "1000", 0, 0, true)]               // exponent form
    [InlineData("-2.5", "-2.5000001", 0.001, 0, true)]
    [InlineData("-2.5", "2.5", 0.001, 0, false)]          // sign matters
    public void NumericTolerance_compares_numbers_by_value(string expected, string actual, double abs, double rel, bool matches)
        => Assert.Equal(matches, OutputComparer.AreEqual(ComparisonPolicy.NumericTolerance(abs, rel), expected, actual));

    [Theory]
    [Trait("Category", "Fast")]
    [InlineData("x = 3.14159\n", "x = 3.1416\n", true)]       // words must match, numbers within tolerance
    [InlineData("x = 3.14159\n", "y = 3.14159\n", false)]     // a different word fails even with equal numbers
    [InlineData("Total: 10\n", "total: 10\n", false)]         // words are case-sensitive
    [InlineData("1 2 3", "1\n2\n3", true)]                    // line breaks between tokens are layout, not content
    [InlineData("1  2   3\n", "1 2 3", true)]                 // spacing between tokens is layout
    [InlineData("1 2 3", "1 2", false)]                       // a missing token
    [InlineData("1 2", "1 2 3", false)]                       // an extra token
    [InlineData("", "", true)]
    [InlineData("", "  \n ", true)]                           // no tokens either side
    [InlineData("1", "", false)]
    [InlineData("abc", "abd", false)]
    [InlineData("0.5, 0.25", "0.5000001, 0.25", false)]       // "0.5," is a word, not a number: ordinal comparison
    public void NumericTolerance_compares_tokens_one_by_one(string expected, string actual, bool matches)
        => Assert.Equal(matches, OutputComparer.AreEqual(ComparisonPolicy.NumericTolerance(0.001, 0), expected, actual));

    [Theory]
    [Trait("Category", "Fast")]
    [InlineData("nan", "nan", true)]            // not parsed as numbers: ordinal text
    [InlineData("nan", "NaN", false)]
    [InlineData("inf", "-inf", false)]
    [InlineData("NaN", "NaN", true)]            // words, not numbers: equal because the text is equal
    [InlineData("NaN", "0", false)]
    [InlineData("Infinity", "Infinity", true)]  // same infinity equal
    [InlineData("Infinity", "-Infinity", false)]
    [InlineData("Infinity", "1e308", false)]    // an infinity is never "close" to a finite number
    [InlineData("1e999", "1e999", true)]        // overflows to infinity: a word, equal because the text is equal
    [InlineData("1e999", "1e998", false)]       // ...and never "close" to anything else
    [InlineData("1e308", "1.0000001e308", true)] // huge numbers use relative tolerance without overflow
    [InlineData("0x10", "16", false)]           // hex is not a number here
    [InlineData("1,5", "1.5", false)]           // a decimal comma is not a number here (invariant culture)
    [InlineData("+1", "1", true)]
    public void NumericTolerance_edge_cases(string expected, string actual, bool matches)
        => Assert.Equal(matches, OutputComparer.AreEqual(ComparisonPolicy.NumericTolerance(1e-3, 1e-6), expected, actual));

    [Theory]
    [Trait("Category", "Fast")]
    [InlineData("100", "102")]
    [InlineData("102", "100")]
    public void The_relative_tolerance_is_a_fraction_of_the_larger_number_whichever_side_it_is_on(string expected, string actual)
    {
        // difference 2: 1.97 % of the smaller (100) is 1.97 (too little), 1.97 % of the larger (102) is 2.009 (enough)
        Assert.True(OutputComparer.AreEqual(ComparisonPolicy.NumericTolerance(0, 0.0197), expected, actual));
        Assert.False(OutputComparer.AreEqual(ComparisonPolicy.NumericTolerance(0, 0.0195), expected, actual));
    }

    // ---- The policy value itself ----

    [Fact]
    [Trait("Category", "Fast")]
    public void Policies_describe_themselves_for_the_teacher_screen()
    {
        Assert.Equal(ComparisonKind.Exact, ComparisonPolicy.Exact.Kind);
        Assert.Equal(ComparisonKind.IgnoreTrailingWhitespace, ComparisonPolicy.IgnoreTrailingWhitespace.Kind);
        var n = ComparisonPolicy.NumericTolerance(0.01, 0.5);
        Assert.Equal(ComparisonKind.NumericTolerance, n.Kind);
        Assert.Equal(0.01, n.AbsoluteTolerance);
        Assert.Equal(0.5, n.RelativeTolerance);
        // each policy has a distinct, non-empty plain-language description (F-TCH-07: "shown clearly")
        var descriptions = new[] { ComparisonPolicy.Exact.Describe(), ComparisonPolicy.IgnoreTrailingWhitespace.Describe(), n.Describe() };
        Assert.All(descriptions, d => Assert.False(string.IsNullOrWhiteSpace(d)));
        Assert.Equal(3, descriptions.Distinct().Count());
        Assert.Contains("0.01", n.Describe(), StringComparison.Ordinal);
    }

    [Theory]
    [Trait("Category", "Fast")]
    [InlineData(-1.0, 0.0)]
    [InlineData(0.0, -0.1)]
    [InlineData(double.NaN, 0.0)]
    [InlineData(0.0, double.NaN)]
    [InlineData(double.PositiveInfinity, 0.0)]
    [InlineData(0.0, double.PositiveInfinity)]
    public void NumericTolerance_rejects_nonsense_tolerances(double abs, double rel)
        => Assert.Throws<ArgumentOutOfRangeException>(() => ComparisonPolicy.NumericTolerance(abs, rel));

    [Fact]
    [Trait("Category", "Fast")]
    public void Null_input_is_a_programming_error_not_a_silent_mismatch()
    {
        Assert.Throws<ArgumentNullException>(() => OutputComparer.AreEqual(ComparisonPolicy.Exact, null!, ""));
        Assert.Throws<ArgumentNullException>(() => OutputComparer.AreEqual(ComparisonPolicy.Exact, "", null!));
        Assert.Throws<ArgumentNullException>(() => OutputComparer.AreEqual(null!, "", ""));
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void An_unknown_kind_is_refused_not_treated_as_a_match()
        => Assert.Throws<ArgumentOutOfRangeException>(
            () => OutputComparer.AreEqual(new ComparisonPolicy((ComparisonKind)99, 0, 0), "a", "a"));

    [Fact]
    [Trait("Category", "Fast")]
    public void A_large_output_compares_in_reasonable_time()
    {
        // 200,000 lines of numbers: must not be quadratic.
        var lines = string.Join('\n', Enumerable.Range(0, 200_000).Select(i => (i * 0.5).ToString("R", System.Globalization.CultureInfo.InvariantCulture)));
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Assert.True(OutputComparer.AreEqual(ComparisonPolicy.NumericTolerance(0.001, 0), lines, lines + "\n"));
        Assert.True(OutputComparer.AreEqual(ComparisonPolicy.IgnoreTrailingWhitespace, lines, lines + "\r\n"));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(3), $"took {sw.Elapsed}");
    }
}
