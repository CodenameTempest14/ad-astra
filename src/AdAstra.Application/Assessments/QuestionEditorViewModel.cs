using AdAstra.Application.Accounts;
using AdAstra.Application.Execution;
using AdAstra.Domain;

namespace AdAstra.Application.Assessments;

/// <summary>
/// P05-UI-05: the state of the question editor (<c>/question-bank/new</c> and <c>/question-bank/{id}</c>), kept out of the Razor files
/// so it is tested without a browser. The SERVICES are the authority (permission, owner only, field rules, what a non-owner may read,
/// what "ready" means); this class holds the form, puts each refusal beside its field and on its tab, and offers nothing the reader
/// may not do. Fields are saved with <see cref="SaveAsync"/>; adding, editing and deleting a test are their own service calls and
/// happen at once (the typed fields are kept through them). The reference-solution check runs what is SAVED, so it is off while
/// there are unsaved changes. One instance per visit (registered transient).
/// </summary>
public sealed class QuestionEditorViewModel(QuestionService questions, TestCaseService tests, ReferenceSolutionService reference, ICurrentSession session)
{
    public const string NotAllowedMessage = "You are not allowed to edit questions.";

    public const string DetailsTab = "details";
    public const string StatementTab = "statement";
    public const string CodeTab = "code";
    public const string TestsTab = "tests";

    /// <summary>The Statement tab shows the Markdown (write) or what students will see (preview).</summary>
    public const string WriteView = "write";
    public const string PreviewView = "preview";

    /// <summary>The Code tab shows the starter code or the reference solution (owner only).</summary>
    public const string StarterView = "starter";
    public const string SolutionView = "solution";

    public const string DefaultLanguage = "python";
    public const decimal DefaultWeight = 1m;
    public const decimal DefaultAbsoluteTolerance = 0.001m;

    private sealed record Fields(string Title, string Statement, string StarterCode, string Language, QuestionDifficulty Difficulty,
        string Tags, bool IsShared, ScoringMode ScoringMode, string ReferenceSolution);

    private static readonly Fields NewFields = new("", "", "", DefaultLanguage, QuestionDifficulty.Easy, "", false, ScoringMode.PartialCredit, "");

    private Fields saved = NewFields;
    private readonly Dictionary<QuestionField, string> errors = [];
    private readonly Dictionary<TestCaseField, string> testErrors = [];

    /// <summary>Null until the question is saved for the first time.</summary>
    public long? Id { get; private set; }
    public bool IsNew => Id is null;

    /// <summary>True once <see cref="LoadAsync"/> has run (the page shows a spinner before).</summary>
    public bool Loaded { get; private set; }

    /// <summary>The service refused (a student, or nobody signed in): the page shows a notice instead of the form.</summary>
    public bool AccessDenied { get; private set; }

    /// <summary>No such question, or another teacher's private one (the service gives the same answer for both).</summary>
    public bool NotFound { get; private set; }

    /// <summary>Another teacher's shared question: shown, never changed. Its reference solution and hidden tests never reach this class.</summary>
    public bool IsReadOnly { get; private set; }

    public string OwnerName { get; private set; } = "";

    // ---- the form --------------------------------------------------------------------------------------------

    public string Title { get; set; } = NewFields.Title;
    public string Statement { get; set; } = NewFields.Statement;
    public string StarterCode { get; set; } = NewFields.StarterCode;
    public string Language { get; set; } = NewFields.Language;
    public QuestionDifficulty Difficulty { get; set; } = NewFields.Difficulty;
    public string Tags { get; set; } = NewFields.Tags;
    public bool IsShared { get; set; } = NewFields.IsShared;
    public ScoringMode ScoringMode { get; set; } = NewFields.ScoringMode;
    public string ReferenceSolution { get; set; } = NewFields.ReferenceSolution;

    private Fields Current => new(Title ?? "", Statement ?? "", StarterCode ?? "", Language ?? "", Difficulty, Tags ?? "", IsShared, ScoringMode, ReferenceSolution ?? "");

    /// <summary>The form differs from what was last loaded or saved.</summary>
    public bool IsChanged => Current != saved;

    public bool Busy { get; private set; }

    /// <summary>A page-level note ("Changes saved.", or why not). Null = none.</summary>
    public string? Message { get; private set; }
    public bool MessageIsError { get; private set; }

    /// <summary>The service's message for a field after the last save, or null.</summary>
    public string? Error(QuestionField field) => errors.GetValueOrDefault(field);
    public bool HasErrors => errors.Count > 0;

    /// <summary>The tab on screen. After a refused save it is the first tab with a message, so the teacher sees what to fix.</summary>
    public string Tab { get; set; } = DetailsTab;
    public string StatementView { get; set; } = WriteView;
    public string CodeView { get; set; } = StarterView;

    /// <summary>True when a field on <paramref name="tab"/> has a message (the tab is marked).</summary>
    public bool TabHasErrors(string tab) => errors.Keys.Any(f => TabOf(f) == tab);

    /// <summary>The statement as students will see it: the service's own safe rendering (raw HTML shown as text).</summary>
    public string StatementHtml => StatementRenderer.ToHtml(Statement);

    // ---- tests and readiness ---------------------------------------------------------------------------------

    /// <summary>The reference solution passed every current test (F-TCH-05), as the service last said.</summary>
    public bool IsReady { get; private set; }

    /// <summary>The tests the reader may see: all of them for the owner, the visible ones for anybody else (the service filters).</summary>
    public IReadOnlyList<TestCaseView> Tests { get; private set; } = [];

    public bool CanEditTests => CanEdit && !IsNew;

    public bool TestOpen { get; private set; }

    /// <summary>The id of the test in the dialog; null while adding a new one.</summary>
    public long? TestId { get; private set; }

    /// <summary>The place of the test in the dialog ("Edit test 3"); null while adding.</summary>
    public int? TestPosition { get; private set; }

    public string TestInput { get; set; } = "";
    public string TestExpected { get; set; } = "";
    public bool TestHidden { get; set; }
    public ComparisonKind TestComparison { get; set; } = ComparisonKind.IgnoreTrailingWhitespace;
    public decimal? AbsoluteTolerance { get; set; } = DefaultAbsoluteTolerance;
    public decimal? RelativeTolerance { get; set; } = 0m;
    public decimal? TestWeight { get; set; } = DefaultWeight;

    /// <summary>A refusal that belongs to no field (not found, too many tests), shown in the dialog.</summary>
    public string? TestMessage { get; private set; }

    public string? TestError(TestCaseField field) => testErrors.GetValueOrDefault(field);

    // ---- the reference-solution check ------------------------------------------------------------------------

    /// <summary>Why the check can't run now, or null when it can. It runs what is saved, so unsaved changes block it.</summary>
    public string? CheckBlockedReason =>
        !CanEdit || IsNew ? QuestionEditorText.NeedSolution
        : IsChanged ? QuestionEditorText.SaveBeforeCheck
        : string.IsNullOrWhiteSpace(saved.ReferenceSolution) ? QuestionEditorText.NeedSolution
        : Tests.Count == 0 ? QuestionEditorText.NeedTests
        : null;

    public bool CanCheck => CanEdit && !IsNew && CheckBlockedReason is null;

    /// <summary>A check or a generation is running (it can take a while: every test is compiled and run).</summary>
    public bool Checking { get; private set; }

    /// <summary>The last check's answer, cleared by any change it no longer describes.</summary>
    public ReferenceCheckResult? CheckResult { get; private set; }

    // ---- loading and saving ----------------------------------------------------------------------------------

    public async Task LoadAsync(long? id)
    {
        Id = id;
        AccessDenied = NotFound = IsReadOnly = false;
        OwnerName = "";
        Message = null;
        MessageIsError = false;
        errors.Clear();
        CheckResult = null;
        CloseTest();
        try
        {
            if (id is null)
            {
                await questions.ListAsync(session.Actor, new QuestionFilter(QuestionScope.Mine));   // the permission check: a student is refused here
                IsReady = false;
                Tests = [];
                SetFields(NewFields);
            }
            else if (!await RefreshAsync(resetFields: true))
            {
                NotFound = true;
                SetFields(NewFields);
                Tests = [];
            }
        }
        catch (NotAuthorizedException)
        {
            Deny();
        }
        Loaded = true;
    }

    /// <summary>Puts the form back to what was last loaded or saved.</summary>
    public void Discard()
    {
        SetFields(saved);
        errors.Clear();
        Message = null;
    }

    /// <summary>Creates the question (first save) or saves its fields. A refusal puts each message beside its field, opens the first tab
    /// with a message, and saves nothing.</summary>
    public async Task<bool> SaveAsync()
    {
        if (!CanEdit || Busy) return false;
        Busy = true;
        try
        {
            var f = Current;
            var input = new QuestionInput(f.Title, f.Statement, f.StarterCode, f.Language, f.Difficulty, f.Tags, f.IsShared, f.ScoringMode, f.ReferenceSolution);
            var creating = IsNew;
            var result = creating ? await questions.CreateAsync(session.Actor, input) : await questions.UpdateAsync(session.Actor, Id!.Value, input);
            errors.Clear();
            if (result.Succeeded)
            {
                Id = result.Id;
                CheckResult = null;
                await RefreshAsync(resetFields: true);
                SetMessage(creating ? QuestionEditorText.Created : QuestionEditorText.Saved, isError: false);
                return true;
            }

            if (result.Error == QuestionError.Invalid)
            {
                foreach (var problem in result.Problems) errors.TryAdd(problem.Field, problem.Message);
                ShowFirstError();
            }
            SetMessage(QuestionEditorText.Describe(result.Error!.Value), isError: true);
            return false;
        }
        catch (NotAuthorizedException)
        {
            Deny();
            return false;
        }
        finally
        {
            Busy = false;
        }
    }

    // ---- the test dialog -------------------------------------------------------------------------------------

    public void OpenNewTest()
    {
        if (!CanEditTests) return;
        OpenTest(null, null, "", "", false, ComparisonKind.IgnoreTrailingWhitespace, DefaultAbsoluteTolerance, 0m, DefaultWeight);
    }

    public void OpenEditTest(long testId)
    {
        if (!CanEditTests || Tests.FirstOrDefault(t => t.Id == testId) is not { } t) return;
        var numeric = t.Comparison == ComparisonKind.NumericTolerance;
        OpenTest(t.Id, t.Position, t.Input, t.ExpectedOutput, t.IsHidden, t.Comparison,
            numeric ? (decimal)t.AbsoluteTolerance : DefaultAbsoluteTolerance, numeric ? (decimal)t.RelativeTolerance : 0m, t.Weight);
    }

    public void CloseTest()
    {
        TestOpen = false;
        TestId = null;
        TestPosition = null;
        TestMessage = null;
        testErrors.Clear();
    }

    /// <summary>Adds or saves the test in the dialog. A refusal stays in the dialog beside its field; success closes it and reads the tests again.</summary>
    public async Task<bool> SaveTestAsync()
    {
        if (!TestOpen || !CanEditTests || Busy) return false;
        var input = new TestCaseInput(TestInput ?? "", TestExpected ?? "", TestHidden, TestComparison,
            (double)(AbsoluteTolerance ?? 0m), (double)(RelativeTolerance ?? 0m), TestWeight ?? 0m);
        var adding = TestId is null;
        var ok = await ChangeTestsAsync(
            () => adding ? tests.AddAsync(session.Actor, Id!.Value, input) : tests.UpdateAsync(session.Actor, TestId!.Value, input),
            id => adding ? QuestionEditorText.TestAdded(Tests.First(t => t.Id == id).Position) : QuestionEditorText.TestSaved(TestPosition ?? 0));
        return ok;
    }

    /// <summary>Deletes the test in the dialog (the dialog shows which one, so there is no second question).</summary>
    public async Task<bool> DeleteTestAsync()
    {
        if (!TestOpen || TestId is not { } testId || !CanEditTests || Busy) return false;
        var position = TestPosition ?? 0;
        return await ChangeTestsAsync(() => tests.DeleteAsync(session.Actor, testId), _ => QuestionEditorText.TestDeleted(position));
    }

    // ---- the check and the generator -------------------------------------------------------------------------

    /// <summary>Runs the reference solution on every saved test (F-TCH-05). The answer is kept in <see cref="CheckResult"/>.</summary>
    public async Task<bool> CheckAsync(CancellationToken ct)
    {
        if (!CanCheck || Busy) return false;
        Busy = Checking = true;
        try
        {
            var result = await reference.CheckAsync(session.Actor, Id!.Value, ct);
            await RefreshAsync(resetFields: false);
            CheckResult = result;
            Message = null;
            return result.Completed;
        }
        catch (NotAuthorizedException)
        {
            Deny();
            return false;
        }
        finally
        {
            Busy = Checking = false;
        }
    }

    /// <summary>Fills in empty expected outputs from the reference solution (F-TCH-06), then reads the tests again.</summary>
    public async Task<bool> GenerateAsync(CancellationToken ct)
    {
        if (!CanCheck || Busy) return false;
        Busy = Checking = true;
        try
        {
            var result = await reference.GenerateExpectedOutputsAsync(session.Actor, Id!.Value, overwrite: false, ct);
            await RefreshAsync(resetFields: false);
            CheckResult = null;
            SetMessage(QuestionEditorText.Generated(result), isError: !result.Succeeded);
            return result.Succeeded;
        }
        catch (NotAuthorizedException)
        {
            Deny();
            return false;
        }
        finally
        {
            Busy = Checking = false;
        }
    }

    // ---- helpers ---------------------------------------------------------------------------------------------

    private bool CanEdit => Loaded && !AccessDenied && !NotFound && !IsReadOnly;

    private static string TabOf(QuestionField field) => field switch
    {
        QuestionField.Statement => StatementTab,
        QuestionField.StarterCode or QuestionField.Language or QuestionField.ReferenceSolution => CodeTab,
        _ => DetailsTab,
    };

    private void ShowFirstError()
    {
        foreach (var tab in new[] { DetailsTab, StatementTab, CodeTab })
        {
            if (!TabHasErrors(tab)) continue;
            Tab = tab;
            if (tab == StatementTab) StatementView = WriteView;
            if (tab == CodeTab)
                CodeView = errors.ContainsKey(QuestionField.StarterCode) ? StarterView : errors.ContainsKey(QuestionField.ReferenceSolution) ? SolutionView : CodeView;
            return;
        }
    }

    /// <summary>Reads the question and its tests again. False when the service says it doesn't exist for this reader.</summary>
    private async Task<bool> RefreshAsync(bool resetFields)
    {
        var view = await questions.GetAsync(session.Actor, Id!.Value);
        if (view is null) return false;

        IsReadOnly = !view.IsMine;
        OwnerName = view.OwnerName;
        IsReady = view.IsReady;
        var loaded = new Fields(view.Title, view.Statement, view.StarterCode, view.Language, view.Difficulty, string.Join(", ", view.Tags),
            view.IsShared, view.ScoringMode, view.ReferenceSolution);
        if (resetFields) SetFields(loaded);
        saved = loaded;
        Tests = await tests.ListAsync(session.Actor, Id!.Value) ?? [];
        if (IsReadOnly && CodeView == SolutionView) CodeView = StarterView;
        return true;
    }

    private async Task<bool> ChangeTestsAsync(Func<Task<TestCaseResult>> change, Func<long, string> success)
    {
        Busy = true;
        try
        {
            var result = await change();
            testErrors.Clear();
            TestMessage = null;
            if (result.Succeeded)
            {
                // The form keeps what the teacher typed; only the tests and readiness are read again.
                if (!await RefreshAsync(resetFields: false)) NotFound = true;
                CheckResult = null;
                SetMessage(success(result.Id!.Value), isError: false);
                CloseTest();
                return true;
            }
            if (result.Error == TestCaseError.Invalid)
                foreach (var problem in result.Problems) testErrors.TryAdd(problem.Field, problem.Message);
            TestMessage = QuestionEditorText.Describe(result.Error!.Value);
            return false;
        }
        catch (NotAuthorizedException)
        {
            TestMessage = NotAllowedMessage;
            return false;
        }
        finally
        {
            Busy = false;
        }
    }

    private void OpenTest(long? id, int? position, string input, string expected, bool hidden, ComparisonKind comparison, decimal absolute, decimal relative, decimal weight)
    {
        CloseTest();
        TestOpen = true;
        TestId = id;
        TestPosition = position;
        TestInput = input;
        TestExpected = expected;
        TestHidden = hidden;
        TestComparison = comparison;
        AbsoluteTolerance = absolute;
        RelativeTolerance = relative;
        TestWeight = weight;
    }

    private void SetFields(Fields f)
    {
        Title = f.Title;
        Statement = f.Statement;
        StarterCode = f.StarterCode;
        Language = f.Language;
        Difficulty = f.Difficulty;
        Tags = f.Tags;
        IsShared = f.IsShared;
        ScoringMode = f.ScoringMode;
        ReferenceSolution = f.ReferenceSolution;
        saved = f;
    }

    private void Deny()
    {
        AccessDenied = true;
        SetMessage(NotAllowedMessage, isError: true);
    }

    private void SetMessage(string message, bool isError)
    {
        Message = message;
        MessageIsError = isError;
    }
}
