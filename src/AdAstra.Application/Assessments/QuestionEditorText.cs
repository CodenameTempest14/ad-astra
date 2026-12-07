using System.Globalization;
using AdAstra.Application.Execution;
using AdAstra.Domain;

namespace AdAstra.Application.Assessments;

/// <summary>
/// The words of the question editor (P05-UI-05), kept out of the Razor files so they are tested without a browser. Every
/// sentence comes back as ONE string (s56/s57 lesson: text split over several nodes is drawn differently by Chromium and
/// WebView2). Numbers use the invariant culture.
/// </summary>
public static class QuestionEditorText
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public const string Created = "Question saved. You can now add test cases.";
    public const string Saved = "Changes saved.";
    public const string FixErrors = "Nothing was saved. Fix the fields marked in red.";
    public const string FixTestErrors = "The test was not saved. Fix the fields marked in red.";
    public const string NotFoundTitle = "Question not found";
    public const string NotFoundSubtitle = "It may have been deleted, or it belongs to another teacher and is not shared.";
    public const string TitleHint = "Students see this title. Up to 200 characters.";
    public const string TagsHint = "Separate tags with commas, for example loops, input. They help you find the question later.";
    public const string SharedLabel = "Share with other teachers";
    public const string SharedHint = "Other teachers can read and clone a shared question. They never see its reference solution or hidden tests.";
    public const string StatementHint = "Markdown is supported. Raw HTML is shown as text, never run.";
    public const string EmptyPreview = "Nothing to preview yet. Write the statement first.";
    public const string LanguageHint = "Students write in this language. Changing it means the reference solution must be checked again.";
    public const string StarterHint = "Students start from this code. Leave it empty to give them a blank editor.";
    public const string SolutionHint = "Only you see this. Ad Astra runs it on every test to prove the tests are right before you publish.";
    public const string SaveFirstTitle = "Save the question first";
    public const string SaveFirstSubtitle = "Test cases are added once the question has a title and is saved.";
    public const string NoTestsTitle = "No test cases yet";
    public const string NoTestsSubtitle = "Add the first test: an input and the output a correct program prints for it.";
    public const string SaveBeforeCheck = "Save your changes first: the check runs what is saved.";
    public const string NeedSolution = "Write a reference solution on the Code tab first.";
    public const string NeedTests = "Add at least one test first.";
    public const string CheckIntro = "Runs your reference solution on every test. The question can be published once it passes them all.";
    public const string HiddenHint = "Students never see a hidden test's input or output, only how many hidden tests there are.";
    public const string WeightHint = "Partial credit shares a question's points out by weight.";
    public const string ToleranceHint = "Absolute: how far a number may be off. Relative: a fraction of the larger number (0.01 = 1 %).";
    public const string InputHint = "What the program reads from standard input.";
    public const string ExpectedHint = "What a correct program prints. Leave it empty to fill it in from the reference solution.";

    public static string Difficulty(QuestionDifficulty difficulty) => difficulty.ToString();

    public static string Scoring(ScoringMode mode) => mode switch
    {
        ScoringMode.PartialCredit => "Partial credit",
        ScoringMode.AllOrNothing => "All or nothing",
        _ => mode.ToString(),
    };

    public static string ScoringHint(ScoringMode mode) => mode switch
    {
        ScoringMode.PartialCredit => "Partial credit: the points are shared out by the weight of the tests that pass.",
        ScoringMode.AllOrNothing => "All or nothing: the full points only when every test passes, otherwise none.",
        _ => "",
    };

    public static string Comparison(ComparisonKind kind) => kind switch
    {
        ComparisonKind.Exact => "Exact match",
        ComparisonKind.IgnoreTrailingWhitespace => "Ignore trailing whitespace",
        ComparisonKind.NumericTolerance => "Numeric tolerance",
        _ => kind.ToString(),
    };

    public static string ComparisonHint(ComparisonKind kind) => kind switch
    {
        ComparisonKind.Exact => "Every character must be the same, including spaces and line endings.",
        ComparisonKind.IgnoreTrailingWhitespace => "Spaces at the end of a line and blank lines at the end are ignored.",
        ComparisonKind.NumericTolerance => "Numbers match when they are within the tolerance below; other words must match.",
        _ => "",
    };

    /// <summary>"312 / 20,000 characters".</summary>
    public static string Characters(int count, int max) =>
        $"{count.ToString("N0", Invariant)} / {max.ToString("N0", Invariant)} characters";

    /// <summary>A test weight without trailing zeros: 1, 2.5, 0.25.</summary>
    public static string Weight(decimal weight) => (weight / 1.000000000000000000000000000000000m).ToString(Invariant);

    /// <summary>"4 tests · 2 visible, 2 hidden".</summary>
    public static string TestSummary(IReadOnlyList<TestCaseView> tests)
    {
        if (tests.Count == 0) return "No tests yet";
        var hidden = tests.Count(t => t.IsHidden);
        return $"{tests.Count.ToString(Invariant)} {(tests.Count == 1 ? "test" : "tests")} · {(tests.Count - hidden).ToString(Invariant)} visible, {hidden.ToString(Invariant)} hidden";
    }

    public static string TotalWeight(IReadOnlyList<TestCaseView> tests) => "Total weight: " + Weight(tests.Sum(t => t.Weight));

    private const int CellLength = 40;

    /// <summary>One table cell of input or output: line breaks shown as ↵, cut at 40 characters, "(empty)" for nothing.</summary>
    public static string Cell(string text)
    {
        if (string.IsNullOrEmpty(text)) return "(empty)";
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var shown = string.Join(" ↵ ", lines).TrimEnd();
        return shown.Length <= CellLength ? shown : shown[..(CellLength - 1)] + "…";
    }

    public static string Visibility(bool hidden) => hidden ? "Hidden" : "Visible";

    /// <summary>The question's badge: whether the reference solution has passed every test (F-TCH-05).</summary>
    public static string Readiness(bool ready, int testCount) => testCount == 0 ? "No tests" : ready ? "Ready" : "Not checked";

    public static string TestDialogTitle(int? position) => position is { } p ? $"Edit test {p.ToString(Invariant)}" : "Add a test case";

    public static string TestAdded(int position) => $"Test {position.ToString(Invariant)} added. Run the check again before publishing.";

    public static string TestSaved(int position) => $"Test {position.ToString(Invariant)} saved. Run the check again before publishing.";

    public static string TestDeleted(int position) => $"Test {position.ToString(Invariant)} deleted. Run the check again before publishing.";

    public static string SharedNotice(string owner) =>
        $"This question belongs to {owner} and is shared with you. You can read it but not change it; its reference solution and hidden tests are not shown.";

    public static string Describe(QuestionError error) => error switch
    {
        QuestionError.Invalid => FixErrors,
        QuestionError.NotFound => "The question was not found. It may have been deleted.",
        QuestionError.InUse => "An assessment uses this question, so it cannot be deleted.",
        _ => error.ToString(),
    };

    public static string Describe(TestCaseError error) => error switch
    {
        TestCaseError.Invalid => FixTestErrors,
        TestCaseError.NotFound => "The test was not found. It may have been deleted.",
        TestCaseError.TooMany => $"A question can have at most {TestCaseRules.MaxPerQuestion.ToString(Invariant)} tests.",
        _ => error.ToString(),
    };

    /// <summary>What the expected-output generator did (F-TCH-06), in one sentence.</summary>
    public static string Generated(GenerateResult result)
    {
        if (result.Succeeded)
        {
            var n = result.FilledCount;
            return $"Filled in {n.ToString(Invariant)} expected {(n == 1 ? "output" : "outputs")} from the reference solution. Run the check to mark the question ready.";
        }
        return result.Error switch
        {
            ReferenceSolutionError.NoTests => "Every test already has an expected output, so nothing was filled in.",
            ReferenceSolutionError.RunFailed when result.CompileOutput is not null => "The reference solution does not compile, so nothing was filled in.",
            ReferenceSolutionError.RunFailed =>
                $"The reference solution did not run cleanly on {Places(result.Runs.Where(r => r.Outcome != ExecutionOutcome.Success).Select(r => r.Position).ToList())}, so nothing was filled in.",
            { } e => ReferenceSolutionRules.Describe(e),
            null => "",
        };
    }

    /// <summary>One failed test of a check, for the list under its summary: "Test 2 (hidden): wrong output; it printed 41."</summary>
    public static string FailedRun(ReferenceTestRun run)
    {
        var what = run.Verdict == TestVerdict.NotGraded ? "Ad Astra could not run it." : run.Outcome switch
        {
            ExecutionOutcome.Success => $"wrong output; it printed {Cell(run.ActualOutput.TrimEnd('\r', '\n'))}.",
            ExecutionOutcome.TimedOut => "it ran out of time.",
            ExecutionOutcome.OutputLimitExceeded => "it printed too much.",
            ExecutionOutcome.CompileError => "it does not compile.",
            ExecutionOutcome.Cancelled => "it was stopped.",
            _ => "it stopped with an error.",
        };
        return $"Test {run.Position.ToString(Invariant)}{(run.IsHidden ? " (hidden)" : "")}: {what}";
    }

    private static string Places(List<int> positions) =>
        positions.Count == 0 ? "every test" : (positions.Count == 1 ? "test " : "tests ") + string.Join(", ", positions.Select(p => p.ToString(Invariant)));
}
