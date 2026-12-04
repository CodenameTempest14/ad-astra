using System.Globalization;
using AdAstra.Application.Academic;
using AdAstra.Application.Accounts;
using AdAstra.Domain;

namespace AdAstra.Application.Import;

/// <summary>The three steps of the import wizard (template admin-class-import).</summary>
public enum ImportStep
{
    /// <summary>Choose the section and the file.</summary>
    Choose,

    /// <summary>What each row would do; error rows in red. Nothing is saved yet.</summary>
    Preview,

    /// <summary>Imported: the summary and the one-time passwords of the new accounts.</summary>
    Done,
}

// P04-UI-06 (F-ADM-03): the state and rules of the class-list import wizard, kept out of the Razor files so they can be tested without
// a browser. The page only binds fields and shows what this class says. The SERVICE is the authority (both permissions are checked
// there on every call); this class adds what only a screen needs: the steps, the section list, the file's problems in plain words,
// and forgetting the one-time passwords when the person leaves the last step. One instance per visit (registered transient).
public sealed class ClassImportViewModel(ClassListImportService importer, IClassListFileReader reader, AcademicStructureService academic, ICurrentSession session)
{
    public const string NotAllowedMessage = "You are not allowed to import class lists.";

    private bool _busy;

    public ImportStep Step { get; private set; } = ImportStep.Choose;

    /// <summary>True when the service refused the read (not an administrator, or nobody signed in). The page shows a notice instead.</summary>
    public bool AccessDenied { get; private set; }

    /// <summary>The sections a list can go into: those of active terms (an archived term is read-only), newest school year first.</summary>
    public IReadOnlyList<AcademicChoice> SectionChoices { get; private set; } = [];

    public string SectionId { get; set; } = "";

    public string? FileName { get; private set; }

    /// <summary>Why the chosen file can't be used at all (wrong type, too big, no student columns). Null = none.</summary>
    public UserFacingProblem? FileProblem { get; private set; }

    /// <summary>The students read from the chosen file, before the database is asked about them.</summary>
    public IReadOnlyList<ClassListRow> Rows { get; private set; } = [];

    public string? FileSummary => Rows.Count == 0 || FileName is null ? null : $"{Count(Rows.Count, "student")} found in {FileName}.";

    /// <summary>A refusal or a missing choice, shown above the step. Null = none.</summary>
    public string? Error { get; private set; }

    public ImportPreview? Preview { get; private set; }

    /// <summary>The import's outcome, with the new accounts' passwords. Kept only until <see cref="StartOver"/>.</summary>
    public ImportResult? Result { get; private set; }

    public string? ResultSummary => Result is null
        ? null
        : $"{Count(Result.Created, "account")} made, {Count(Result.Enrolled, "student")} enrolled, {Count(Result.Skipped.Count, "row")} skipped.";

    /// <summary>The chosen section in words (the preview and the last step say where the list goes).</summary>
    public string SectionText => SectionChoices.FirstOrDefault(c => c.Value == SectionId)?.Text ?? "";

    public bool Busy => _busy;

    public async Task LoadAsync()
    {
        try
        {
            var structure = await academic.GetAsync(session.Actor);
            SectionChoices = structure.Sections
                .Where(s => s.TermStatus == TermStatus.Active)
                .Select(s => new AcademicChoice(s.Id.ToString(CultureInfo.InvariantCulture), Label(s)))
                .ToList();
            AccessDenied = false;
        }
        catch (NotAuthorizedException)
        {
            SectionChoices = [];
            AccessDenied = true;
            Error = NotAllowedMessage;
        }
    }

    /// <summary>Reads the chosen file at once, so a bad file is reported before Next. A new file replaces the old one's students.</summary>
    public async Task ChooseFileAsync(string fileName, Stream content)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            FileName = fileName;
            FileProblem = null;
            Rows = [];
            Error = null;

            var read = await reader.ReadAsync(fileName, content);
            if (read.Problem is not null || read.Table is null)
            {
                FileProblem = read.Problem;
                return;
            }

            var parsed = ClassListInterpreter.Interpret(read.Table);
            if (parsed.Problem is not null)
            {
                FileProblem = parsed.Problem;
                return;
            }
            Rows = parsed.Rows;
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>Step 1 → 2. True = the preview is shown. Saves nothing.</summary>
    public async Task<bool> PreviewAsync()
    {
        if (_busy || Step != ImportStep.Choose) return false;
        Error = null;
        if (!TryId(SectionId, out var sectionId)) return Fail("Choose a section.");
        if (Rows.Count == 0) return Fail("Choose a class-list file.");

        _busy = true;
        try
        {
            ImportPreviewResult result;
            try
            {
                result = await importer.PreviewAsync(session.Actor, sectionId, Rows);
            }
            catch (NotAuthorizedException)
            {
                return Fail(NotAllowedMessage);
            }
            if (result.Error is { } error) return Fail(Describe(error));

            Preview = result.Preview;
            Step = ImportStep.Preview;
            return true;
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>Step 2 → 1, keeping the section and the file so one can be changed.</summary>
    public void Back()
    {
        if (Step != ImportStep.Preview) return;
        Step = ImportStep.Choose;
        Preview = null;
        Error = null;
    }

    /// <summary>Step 2 → 3: imports the rows that are not errors. True = imported. A refusal stays on the preview with its reason.</summary>
    public async Task<bool> ImportAsync()
    {
        if (_busy || Step != ImportStep.Preview || !TryId(SectionId, out var sectionId)) return false;
        Error = null;
        _busy = true;
        try
        {
            ImportResult result;
            try
            {
                result = await importer.ConfirmAsync(session.Actor, sectionId, Rows);
            }
            catch (NotAuthorizedException)
            {
                return Fail(NotAllowedMessage);
            }
            if (result.Error is { } error) return Fail(Describe(error));

            Result = result;
            Step = ImportStep.Done;
            return true;
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>Done: forgets everything, the one-time passwords first, and goes back to step 1 for the next list.</summary>
    public void StartOver()
    {
        Result = null;
        Preview = null;
        Rows = [];
        FileName = null;
        FileProblem = null;
        Error = null;
        SectionId = "";
        Step = ImportStep.Choose;
    }

    // ---- words ------------------------------------------------------------------------------------------------------

    public static string Describe(ImportRowError error) => error switch
    {
        ImportRowError.MissingNumber => "No student number.",
        ImportRowError.MissingName => "No name: a new account needs one.",
        ImportRowError.InvalidUsername => "Not a valid student number: use only letters, digits, dot, dash and underscore.",
        ImportRowError.DuplicateInFile => "The same number is on an earlier row; that row is used.",
        ImportRowError.ExistingNotAStudent => "This number belongs to an account that is not a student.",
        ImportRowError.ExistingDeactivated => "This student's account is deactivated. Reactivate it first.",
        _ => "This row can't be imported.",
    };

    public static string Describe(ImportError error) => error switch
    {
        ImportError.SectionNotFound => "That section no longer exists. Choose another one.",
        ImportError.TermArchived => "That section's term is archived, so its class list can't change.",
        ImportError.NothingToImport => "No row can be imported. Fix the rows marked in red in the file, then choose it again.",
        _ => "The import was refused.",
    };

    public static string OutcomeText(ImportRowOutcome outcome) => outcome switch
    {
        ImportRowOutcome.CreateAndEnrol => "New account",
        ImportRowOutcome.EnrolExisting => "Enrol",
        ImportRowOutcome.AlreadyEnrolled => "Already in section",
        _ => "Skipped",
    };

    // ---- helpers ----------------------------------------------------------------------------------------------------

    private static string Label(SectionView s) => $"{s.SubjectCode} · {s.Name} ({s.SchoolYearName} · {s.TermName})";

    private bool Fail(string message)
    {
        Error = message;
        return false;
    }

    private static bool TryId(string text, out long id) => long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out id) && id > 0;

    private static string Count(int n, string word) => n == 1 ? $"1 {word}" : $"{n} {word}s";
}
