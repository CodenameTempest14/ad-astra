using AdAstra.Application.Accounts;
using AdAstra.Domain;

namespace AdAstra.Application.Assessments;

/// <summary>
/// P05-UI-03: the state of the teacher's assessment list, kept out of the Razor file so it is tested without a browser.
/// The SERVICE is the authority (permission, own assessments only, only a draft can be deleted); this class filters what the
/// service returned, runs the delete dialog and turns a refusal into a notice. One instance per visit (registered transient).
/// </summary>
public sealed class AssessmentListViewModel(AssessmentService service, ICurrentSession session, TimeProvider clock)
{
    public const string NotAllowedMessage = "You are not allowed to see assessments.";

    /// <summary>Every assessment the service returned, newest edit first.</summary>
    public IReadOnlyList<AssessmentSummary> All { get; private set; } = [];

    /// <summary>Part of a title, any letter case. Empty = no search.</summary>
    public string Search { get; set; } = "";

    /// <summary>Null = every status.</summary>
    public AssessmentStatus? StatusFilter { get; set; }

    public bool HasFilters => Search.Trim().Length > 0 || StatusFilter is not null;

    /// <summary>The rows the table shows: <see cref="All"/> after the search and the status filter. The list is one teacher's
    /// own (dozens, not thousands), so it is filtered here instead of asking the service again on every key press.</summary>
    public IReadOnlyList<AssessmentSummary> Shown
    {
        get
        {
            var search = Search.Trim();
            return All.Where(a => (search.Length == 0 || a.Title.Contains(search, StringComparison.OrdinalIgnoreCase))
                               && (StatusFilter is null || a.Status == StatusFilter)).ToList();
        }
    }

    public string CountText => AssessmentListText.Count(Shown.Count, All.Count);

    /// <summary>True once <see cref="LoadAsync"/> has run (the page shows a spinner before).</summary>
    public bool Loaded { get; private set; }

    /// <summary>True when the service refused (a student account, or nobody signed in). The page shows a notice instead.</summary>
    public bool AccessDenied { get; private set; }

    /// <summary>A page-level note above the list ("X was deleted.", or why not). Null = none.</summary>
    public string? Message { get; private set; }
    public bool MessageIsError { get; private set; }

    /// <summary>The PC's own time zone: times are stored in UTC and shown in local time.</summary>
    public TimeZoneInfo Zone => clock.LocalTimeZone;

    public async Task LoadAsync()
    {
        try
        {
            All = await service.ListAsync(session.Actor);
            AccessDenied = false;
        }
        catch (NotAuthorizedException)
        {
            All = [];
            AccessDenied = true;
            SetMessage(NotAllowedMessage, isError: true);
        }
        Loaded = true;
    }

    public void ClearFilters()
    {
        Search = "";
        StatusFilter = null;
    }

    // ---- delete a draft ---------------------------------------------------------------------------------------

    /// <summary>The draft the delete dialog is about; null = the dialog is closed.</summary>
    public AssessmentSummary? DeleteTarget { get; private set; }

    /// <summary>Why the delete was refused, shown inside the dialog. Null = none.</summary>
    public string? DeleteError { get; private set; }

    public bool Busy { get; private set; }

    /// <summary>Opens the dialog for a draft in the list. A published or closed one, or an unknown id, opens nothing
    /// (the screen never offers it; the service would refuse it anyway).</summary>
    public void OpenDelete(long id)
    {
        var row = All.FirstOrDefault(a => a.Id == id);
        if (row is null || row.Status != AssessmentStatus.Draft) return;
        DeleteTarget = row;
        DeleteError = null;
    }

    /// <summary>Closes the dialog by any route (Cancel, X, Escape) and forgets its error.</summary>
    public void CloseDelete()
    {
        DeleteTarget = null;
        DeleteError = null;
    }

    /// <summary>Deletes the draft the dialog is about. Success: the dialog closes, the list is read again and a note says so.
    /// A draft that is already gone: the same, with the reason as an error note. Any other refusal stays in the dialog.</summary>
    public async Task<bool> ConfirmDeleteAsync()
    {
        if (Busy || DeleteTarget is null) return false;
        var row = DeleteTarget;
        Busy = true;
        try
        {
            AssessmentResult result;
            try
            {
                result = await service.DeleteAsync(session.Actor, row.Id);
            }
            catch (NotAuthorizedException)
            {
                DeleteError = NotAllowedMessage;
                return false;
            }

            if (result.Succeeded)
            {
                CloseDelete();
                await LoadAsync();
                SetMessage(AssessmentListText.Deleted(row.Title), isError: false);
                return true;
            }

            if (result.Error == AssessmentError.NotFound)
            {
                CloseDelete();
                await LoadAsync();
                SetMessage(AssessmentListText.Describe(AssessmentError.NotFound), isError: true);
            }
            else
            {
                DeleteError = AssessmentListText.Describe(result.Error!.Value);
            }
            return false;
        }
        finally
        {
            Busy = false;
        }
    }

    private void SetMessage(string message, bool isError)
    {
        Message = message;
        MessageIsError = isError;
    }
}
