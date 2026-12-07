using AdAstra.Application.Accounts;
using AdAstra.Domain;

namespace AdAstra.Application.Assessments;

/// <summary>
/// P05-UI-07: the state of the question bank, kept out of the Razor file so it is tested without a browser. The SERVICE is the
/// authority (permission; own and shared questions only; clone needs a readable question; delete needs your own question that
/// no assessment uses); this class filters what the service returned, runs clone and the delete dialog, and turns a refusal
/// into words. One instance per visit (registered transient).
/// </summary>
public sealed class QuestionBankViewModel(QuestionService service, ICurrentSession session)
{
    /// <summary>How many tag check boxes the filter column offers (a ticked tag is always offered on top).</summary>
    public const int MaxTagOptions = 8;

    private readonly HashSet<string> _tags = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Every question the teacher may read (their own and other teachers' shared ones), newest edit first.</summary>
    public IReadOnlyList<QuestionSummary> All { get; private set; } = [];

    /// <summary>Where the teacher looks: all, their own, or shared with them. Not a filter: "Clear filters" keeps it.</summary>
    public QuestionScope Scope { get; set; } = QuestionScope.MineAndShared;

    /// <summary>Part of a title, any letter case. Empty = no search.</summary>
    public string Search { get; set; } = "";

    /// <summary>A toolchain id ("python"); null = every language.</summary>
    public string? Language { get; set; }

    /// <summary>Null = every difficulty.</summary>
    public QuestionDifficulty? Difficulty { get; set; }

    /// <summary>The ticked tags; a question must carry every one (any letter case).</summary>
    public IReadOnlySet<string> SelectedTags => _tags;

    public bool HasFilters => Search.Trim().Length > 0 || Language is not null || Difficulty is not null || _tags.Count > 0;

    /// <summary>The cards on screen. A teacher's bank is hundreds of questions, not millions, so it is filtered here instead of
    /// asking the service again on every key press (as the assessment list, s73).</summary>
    public IReadOnlyList<QuestionSummary> Shown
    {
        get
        {
            var search = Search.Trim();
            return InScope(Scope).Where(q => (search.Length == 0 || q.Title.Contains(search, StringComparison.OrdinalIgnoreCase))
                                           && (Language is null || q.Language == Language)
                                           && (Difficulty is null || q.Difficulty == Difficulty)
                                           && _tags.All(t => q.Tags.Contains(t, StringComparer.OrdinalIgnoreCase))).ToList();
        }
    }

    /// <summary>The tags in the current scope, most used first (then by name), at most <see cref="MaxTagOptions"/>, plus any ticked
    /// tag that didn't make the cut (so it can be unticked). A tag typed in different cases is one tag, shown in its most used
    /// spelling.</summary>
    public IReadOnlyList<string> TagOptions
    {
        get
        {
            var options = InScope(Scope)
                .SelectMany(q => q.Tags)
                .GroupBy(t => t, StringComparer.OrdinalIgnoreCase)
                .Select(g => (Name: g.GroupBy(t => t, StringComparer.Ordinal).OrderByDescending(s => s.Count()).ThenBy(s => s.Key, StringComparer.Ordinal).First().Key,
                              Count: g.Count()))
                .OrderByDescending(t => t.Count).ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
                .Take(MaxTagOptions)
                .Select(t => t.Name)
                .ToList();
            foreach (var tag in _tags.Order(StringComparer.OrdinalIgnoreCase))
            {
                if (!options.Contains(tag, StringComparer.OrdinalIgnoreCase)) options.Add(tag);
            }
            return options;
        }
    }

    public string CountText => QuestionBankText.Count(Shown.Count, ScopeCount(Scope));

    public int ScopeCount(QuestionScope scope) => InScope(scope).Count();

    /// <summary>True once <see cref="LoadAsync"/> has run (the page shows a spinner before).</summary>
    public bool Loaded { get; private set; }

    /// <summary>True when the service refused (a student account, or nobody signed in). The page shows a notice instead.</summary>
    public bool AccessDenied { get; private set; }

    /// <summary>A page-level note above the cards ("Copy made…", "… was deleted.", or why not). Null = none.</summary>
    public string? Message { get; private set; }
    public bool MessageIsError { get; private set; }

    public bool Busy { get; private set; }

    public async Task LoadAsync()
    {
        try
        {
            All = await service.ListAsync(session.Actor, new QuestionFilter());
            AccessDenied = false;
        }
        catch (NotAuthorizedException)
        {
            All = [];
            AccessDenied = true;
            SetMessage(QuestionBankText.NotAllowed, isError: true);
        }
        Loaded = true;
    }

    public void ToggleTag(string tag)
    {
        if (!_tags.Remove(tag)) _tags.Add(tag);
    }

    public void ClearFilters()
    {
        Search = "";
        Language = null;
        Difficulty = null;
        _tags.Clear();
    }

    // ---- clone ------------------------------------------------------------------------------------------------

    /// <summary>Makes the teacher's private copy (with its tests) of a question they may read. Success: the list is read again
    /// (the copy is the newest, so it comes first) and a note names it. A question that is gone or no longer shared: the list
    /// is read again and the note says why.</summary>
    public async Task<bool> CloneAsync(long id)
    {
        if (Busy || AccessDenied) return false;
        Busy = true;
        try
        {
            QuestionResult result;
            try
            {
                result = await service.CloneAsync(session.Actor, id);
            }
            catch (NotAuthorizedException)
            {
                SetMessage(QuestionBankText.NotAllowed, isError: true);
                return false;
            }

            await LoadAsync();
            if (result.Succeeded)
            {
                var copy = All.FirstOrDefault(q => q.Id == result.Id);
                SetMessage(QuestionBankText.Cloned(copy?.Title ?? ""), isError: false);
                return true;
            }
            SetMessage(QuestionBankText.Describe(result.Error!.Value), isError: true);
            return false;
        }
        finally
        {
            Busy = false;
        }
    }

    // ---- delete -----------------------------------------------------------------------------------------------

    /// <summary>The question the delete dialog is about; null = the dialog is closed.</summary>
    public QuestionSummary? DeleteTarget { get; private set; }

    /// <summary>Why the delete was refused, shown inside the dialog. Null = none.</summary>
    public string? DeleteError { get; private set; }

    /// <summary>Opens the dialog for one of the teacher's own questions. Another teacher's, or an unknown id, opens nothing
    /// (the screen never offers it; the service would refuse it anyway).</summary>
    public void OpenDelete(long id)
    {
        var row = All.FirstOrDefault(q => q.Id == id);
        if (row is null || !row.IsMine) return;
        DeleteTarget = row;
        DeleteError = null;
    }

    /// <summary>Closes the dialog by any route (Cancel, X, Escape) and forgets its error.</summary>
    public void CloseDelete()
    {
        DeleteTarget = null;
        DeleteError = null;
    }

    /// <summary>Deletes the question the dialog is about. Success: the dialog closes, the list is read again and a note says so.
    /// Already gone: the same, with the reason as an error note. In use (or any other refusal): the reason stays in the dialog.</summary>
    public async Task<bool> ConfirmDeleteAsync()
    {
        if (Busy || DeleteTarget is null) return false;
        var row = DeleteTarget;
        Busy = true;
        try
        {
            QuestionResult result;
            try
            {
                result = await service.DeleteAsync(session.Actor, row.Id);
            }
            catch (NotAuthorizedException)
            {
                DeleteError = QuestionBankText.NotAllowed;
                return false;
            }

            if (result.Succeeded)
            {
                CloseDelete();
                await LoadAsync();
                SetMessage(QuestionBankText.Deleted(row.Title), isError: false);
                return true;
            }

            if (result.Error == QuestionError.NotFound)
            {
                CloseDelete();
                await LoadAsync();
                SetMessage(QuestionBankText.Describe(QuestionError.NotFound), isError: true);
            }
            else
            {
                DeleteError = QuestionBankText.Describe(result.Error!.Value);
            }
            return false;
        }
        finally
        {
            Busy = false;
        }
    }

    private IEnumerable<QuestionSummary> InScope(QuestionScope scope) => scope switch
    {
        QuestionScope.Mine => All.Where(q => q.IsMine),
        QuestionScope.Shared => All.Where(q => !q.IsMine),
        _ => All,
    };

    private void SetMessage(string message, bool isError)
    {
        Message = message;
        MessageIsError = isError;
    }
}
