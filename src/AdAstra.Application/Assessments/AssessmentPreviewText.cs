using System.Globalization;

namespace AdAstra.Application.Assessments;

/// <summary>
/// The words of the assessment preview (P05-UI-06), kept out of the Razor file so they are tested without a browser. Every
/// sentence comes back as ONE string (s56/s57 lesson: text split over several nodes is drawn differently by Chromium and
/// WebView2). Numbers use the invariant culture. Language and mode names come from <see cref="AssessmentListText"/>.
/// </summary>
public static class AssessmentPreviewText
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    /// <summary>The longest line a test sample shows; the tests card is narrow.</summary>
    public const int SampleLineLength = 28;
    private const int SampleInputLines = 3;

    public const string Banner = "Preview: this is what a student sees. Run and Submit are off, and nothing here is saved or scored.";
    /// <summary>The editor's Preview button is off while there are unsaved changes; this is its hover text.</summary>
    public const string SaveFirst = "Save your changes first: the preview shows what is saved.";
    public const string NoQuestionsTitle = "Nothing to preview yet";
    public const string NoQuestionsSubtitle = "This assessment has no questions. Add questions in the editor, then preview it again.";
    public const string NoVisibleTests = "No visible tests.";
    public const string NotRun = "Not run";
    public const string RunOnSubmit = "Run on Submit";

    public static string QuestionOf(int number, int count) => string.Create(Invariant, $"Question {number} of {count}");

    /// <summary>"20 pts", "1 pt", "12.5 pts".</summary>
    public static string Points(decimal points) => points.ToString("#,0.##", Invariant) + (points == 1m ? " pt" : " pts");

    /// <summary>Visible tests are numbered 1, 2, 3 in the order the student meets them (stored positions may have gaps).</summary>
    public static string VisibleTest(int number) => string.Create(Invariant, $"Visible test {number}");

    public static string HiddenTests(int count) => string.Create(Invariant, $"{count} hidden test{(count == 1 ? "" : "s")}");

    /// <summary>
    /// A visible test in a few short lines: up to three input lines (a fourth becomes "…"), then "→ " and the first output line
    /// (" …" when there are more). Every line is cut at <see cref="SampleLineLength"/> characters, so it fits the tests card.
    /// </summary>
    public static string Sample(string input, string expectedOutput)
    {
        var lines = new List<string>();
        var inputLines = Lines(input);
        lines.AddRange(inputLines.Take(SampleInputLines).Select(l => Cut(l, SampleLineLength)));
        if (inputLines.Count > SampleInputLines) lines[^1] = "…";

        var outputLines = Lines(expectedOutput);
        var first = outputLines.Count == 0 ? "(no output)" : outputLines[0] + (outputLines.Count > 1 ? " …" : "");
        lines.Add("→ " + Cut(first, SampleLineLength - 2));
        return string.Join("\n", lines);
    }

    /// <summary>The lines of a text, with Windows line ends read and the last line end dropped. Empty text has no lines.</summary>
    private static List<string> Lines(string text)
    {
        var normal = (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n');
        if (normal.EndsWith('\n')) normal = normal[..^1];
        return normal.Length == 0 ? [] : [.. normal.Split('\n')];
    }

    private static string Cut(string line, int max) => line.Length <= max ? line : line[..(max - 1)] + "…";
}
