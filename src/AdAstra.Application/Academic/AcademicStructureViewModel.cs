using System.Globalization;
using AdAstra.Application.Accounts;
using AdAstra.Domain;

namespace AdAstra.Application.Academic;

// P04-UI-05: the state and rules of the academic-structure screen (template admin-academic-structure), kept out of the Razor
// files so they can be tested without a browser. The page only binds fields and shows what this class says. The SERVICE is the
// authority (every call can still be refused whatever the screen shows); this class adds what only a screen needs: dialogs,
// text dates, "choose a term" prompts, plain-word refusals and the two people lists of a section.

public enum AcademicTab
{
    Terms,
    Subjects,
    Sections,
}

/// <summary>Which dialog is open. Only one at a time.</summary>
public enum AcademicDialog
{
    None,
    SchoolYear,
    Term,
    Subject,
    Section,
    /// <summary>The teachers and students of one section.</summary>
    People,
    ConfirmDelete,
}

/// <summary>What a delete dialog is about.</summary>
public enum AcademicItem
{
    SchoolYear,
    Term,
    Subject,
    Section,
}

/// <summary>One option of a drop-down: the id as text and the words to show.</summary>
public sealed record AcademicChoice(string Value, string Text);

public sealed class AcademicStructureViewModel(AcademicStructureService academic, AccountAdministrationService accounts, ICurrentSession session)
{
    public const string NotAllowedMessage = "You are not allowed to change the academic structure.";

    /// <summary>The format an HTML date input reads and writes.</summary>
    public const string DateFormat = "yyyy-MM-dd";

    private bool _busy;

    // ---- the lists --------------------------------------------------------------------------------

    public AcademicStructureView Structure { get; private set; } = new([], [], []);

    public AcademicTab Tab { get; private set; } = AcademicTab.Terms;

    /// <summary>True when the service refused the read (not an administrator, or nobody signed in). The page shows a notice instead.</summary>
    public bool AccessDenied { get; private set; }

    /// <summary>A page-level note above the tabs (a result, or a refusal that closed its dialog). Null = none.</summary>
    public string? Message { get; private set; }
    public bool MessageIsError { get; private set; }

    public bool Busy => _busy;

    public void ShowTab(AcademicTab tab) => Tab = tab;

    public async Task LoadAsync()
    {
        try
        {
            Structure = await academic.GetAsync(session.Actor);
            AccessDenied = false;
        }
        catch (NotAuthorizedException)
        {
            Structure = new([], [], []);
            AccessDenied = true;
            SetMessage(NotAllowedMessage, isError: true);
        }
    }

    /// <summary>The terms a new section can go into: active ones only (an archived term is read-only), newest school year first.</summary>
    public IReadOnlyList<AcademicChoice> TermChoices => Structure.SchoolYears
        .SelectMany(y => y.Terms.Where(t => t.Status == TermStatus.Active).Select(t => new AcademicChoice(t.Id.ToString(CultureInfo.InvariantCulture), $"{y.Name} · {t.Name}")))
        .ToList();

    public IReadOnlyList<AcademicChoice> YearChoices => Structure.SchoolYears
        .Select(y => new AcademicChoice(y.Id.ToString(CultureInfo.InvariantCulture), y.Name))
        .ToList();

    public IReadOnlyList<AcademicChoice> SubjectChoices => Structure.Subjects
        .Select(s => new AcademicChoice(s.Id.ToString(CultureInfo.InvariantCulture), $"{s.Code} · {s.Name}"))
        .ToList();

    // ---- the form dialogs ---------------------------------------------------------------------------

    public AcademicDialog Dialog { get; private set; }

    /// <summary>The row being edited; null = a new one.</summary>
    public long? EditingId { get; private set; }

    public string FormName { get; set; } = "";
    public string FormCode { get; set; } = "";
    public string FormStarts { get; set; } = "";
    public string FormEnds { get; set; } = "";
    public string FormYearId { get; set; } = "";
    public string FormTermId { get; set; } = "";
    public string FormSubjectId { get; set; } = "";

    /// <summary>The error inside the open dialog, or null.</summary>
    public string? FormError { get; private set; }

    public void OpenNewYear() => Open(AcademicDialog.SchoolYear, null);

    public void OpenEditYear(long id)
    {
        var year = Structure.SchoolYears.FirstOrDefault(y => y.Id == id);
        if (year is null) return;
        Open(AcademicDialog.SchoolYear, id);
        FormName = year.Name;
        FormStarts = Text(year.StartsOn);
        FormEnds = Text(year.EndsOn);
    }

    public void OpenNewTerm(long? schoolYearId = null)
    {
        Open(AcademicDialog.Term, null);
        if (schoolYearId is { } year) FormYearId = year.ToString(CultureInfo.InvariantCulture);
    }

    public void OpenEditTerm(long id)
    {
        var term = Structure.SchoolYears.SelectMany(y => y.Terms).FirstOrDefault(t => t.Id == id);
        if (term is null) return;
        Open(AcademicDialog.Term, id);
        FormName = term.Name;
        FormStarts = Text(term.StartsOn);
        FormEnds = Text(term.EndsOn);
    }

    public void OpenNewSubject() => Open(AcademicDialog.Subject, null);

    public void OpenEditSubject(long id)
    {
        var subject = Structure.Subjects.FirstOrDefault(s => s.Id == id);
        if (subject is null) return;
        Open(AcademicDialog.Subject, id);
        FormCode = subject.Code;
        FormName = subject.Name;
    }

    public void OpenNewSection() => Open(AcademicDialog.Section, null);

    public void OpenRenameSection(long id)
    {
        var section = Structure.Sections.FirstOrDefault(s => s.Id == id);
        if (section is null) return;
        Open(AcademicDialog.Section, id);
        FormName = section.Name;
    }

    /// <summary>Closes whatever is open by any route (Cancel, X, Escape, Done) and forgets the form.</summary>
    public void CloseDialog()
    {
        Dialog = AcademicDialog.None;
        EditingId = null;
        PeopleSectionId = null;
        Roster = [];
        TeacherChoices = [];
        StudentChoices = [];
        PickedTeacher = "";
        PickedStudent = "";
        DeleteName = "";
        DeleteDetail = "";
        _deleteItem = null;
        ClearForm();
    }

    /// <summary>Saves the open year, term, subject or section dialog. True = saved (the dialog closed).</summary>
    public async Task<bool> SubmitFormAsync()
    {
        if (_busy) return false;
        _busy = true;
        try
        {
            FormError = null;
            var editing = EditingId;
            var name = FormName.Trim();
            switch (Dialog)
            {
                case AcademicDialog.SchoolYear:
                {
                    if (!TryDates(out var starts, out var ends)) return false;
                    return await RunFormAsync(
                        () => editing is { } id ? academic.UpdateSchoolYearAsync(session.Actor, id, FormName, starts, ends) : academic.CreateSchoolYearAsync(session.Actor, FormName, starts, ends),
                        $"School year {name} was {(editing is null ? "added" : "saved")}.");
                }
                case AcademicDialog.Term:
                {
                    long yearId = 0;
                    if (editing is null && !TryId(FormYearId, out yearId)) return Fail("Choose a school year.");
                    if (!TryDates(out var starts, out var ends)) return false;
                    return await RunFormAsync(
                        () => editing is { } id ? academic.UpdateTermAsync(session.Actor, id, FormName, starts, ends) : academic.CreateTermAsync(session.Actor, yearId, FormName, starts, ends),
                        $"Term {name} was {(editing is null ? "added" : "saved")}.");
                }
                case AcademicDialog.Subject:
                {
                    var code = FormCode.Trim();
                    return await RunFormAsync(
                        () => editing is { } id ? academic.UpdateSubjectAsync(session.Actor, id, FormCode, FormName) : academic.CreateSubjectAsync(session.Actor, FormCode, FormName),
                        $"Subject {code} was {(editing is null ? "added" : "saved")}.");
                }
                case AcademicDialog.Section:
                {
                    long termId = 0, subjectId = 0;
                    if (editing is null)
                    {
                        if (!TryId(FormTermId, out termId)) return Fail("Choose a term.");
                        if (!TryId(FormSubjectId, out subjectId)) return Fail("Choose a subject.");
                    }
                    return await RunFormAsync(
                        () => editing is { } id ? academic.RenameSectionAsync(session.Actor, id, FormName) : academic.CreateSectionAsync(session.Actor, termId, subjectId, FormName),
                        $"Section {name} was {(editing is null ? "added" : "saved")}.");
                }
                default:
                    return false;
            }
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>Archive an active term, or make an archived one active again. No dialog: it is one click and undoable.</summary>
    public async Task<bool> ToggleTermStatusAsync(long termId)
    {
        if (_busy) return false;
        var term = Structure.SchoolYears.SelectMany(y => y.Terms).FirstOrDefault(t => t.Id == termId);
        if (term is null) return false;
        _busy = true;
        try
        {
            var archive = term.Status == TermStatus.Active;
            AcademicResult result;
            try
            {
                result = await academic.SetTermStatusAsync(session.Actor, termId, archive ? TermStatus.Archived : TermStatus.Active);
            }
            catch (NotAuthorizedException)
            {
                SetMessage(NotAllowedMessage, isError: true);
                return false;
            }

            await LoadAsync();
            if (!result.Succeeded)
            {
                SetMessage(Describe(result.Error!.Value), isError: true);
                return false;
            }
            SetMessage(archive ? $"Term {term.Name} was archived. Its sections are read-only." : $"Term {term.Name} is active again.", isError: false);
            return true;
        }
        finally
        {
            _busy = false;
        }
    }

    // ---- deleting -----------------------------------------------------------------------------------

    private AcademicItem? _deleteItem;

    public string DeleteName { get; private set; } = "";

    /// <summary>What deleting would also do, in words (for a section: the people taken out of it).</summary>
    public string DeleteDetail { get; private set; } = "";

    public AcademicItem? DeleteItem => _deleteItem;

    public void OpenDelete(AcademicItem item, long id)
    {
        string? name = null, detail = null;
        switch (item)
        {
            case AcademicItem.SchoolYear:
                name = Structure.SchoolYears.FirstOrDefault(y => y.Id == id)?.Name;
                detail = "Only a school year with no terms can be deleted.";
                break;
            case AcademicItem.Term:
                name = Structure.SchoolYears.SelectMany(y => y.Terms).FirstOrDefault(t => t.Id == id)?.Name;
                detail = "Only a term with no sections can be deleted. To keep its history, archive it instead.";
                break;
            case AcademicItem.Subject:
            {
                var subject = Structure.Subjects.FirstOrDefault(s => s.Id == id);
                name = subject is null ? null : $"{subject.Code} {subject.Name}";
                detail = "Only a subject that no section uses can be deleted.";
                break;
            }
            case AcademicItem.Section:
            {
                var section = Structure.Sections.FirstOrDefault(s => s.Id == id);
                name = section?.Name;
                if (section is not null)
                    detail = $"Its {Count(section.Teachers.Count, "teacher")} and {Count(section.StudentCount, "student")} are taken out of it. Their accounts are not deleted.";
                break;
            }
        }
        if (name is null) return;

        CloseDialog();
        Dialog = AcademicDialog.ConfirmDelete;
        EditingId = id;
        _deleteItem = item;
        DeleteName = name;
        DeleteDetail = detail ?? "";
    }

    public async Task<bool> ConfirmDeleteAsync()
    {
        if (_busy || _deleteItem is not { } item || EditingId is not { } id) return false;
        _busy = true;
        try
        {
            AcademicResult result;
            try
            {
                result = item switch
                {
                    AcademicItem.SchoolYear => await academic.DeleteSchoolYearAsync(session.Actor, id),
                    AcademicItem.Term => await academic.DeleteTermAsync(session.Actor, id),
                    AcademicItem.Subject => await academic.DeleteSubjectAsync(session.Actor, id),
                    _ => await academic.DeleteSectionAsync(session.Actor, id),
                };
            }
            catch (NotAuthorizedException)
            {
                FormError = NotAllowedMessage;
                return false;
            }

            if (result.Error == AcademicError.NotFound)
            {
                CloseDialog();
                await LoadAsync();
                SetMessage(Describe(AcademicError.NotFound), isError: true);
                return false;
            }
            if (!result.Succeeded)
            {
                FormError = Describe(result.Error!.Value, item);
                return false;
            }

            var deleted = $"{KindWord(item)} {DeleteName} was deleted.";
            CloseDialog();
            await LoadAsync();
            SetMessage(deleted, isError: false);
            return true;
        }
        finally
        {
            _busy = false;
        }
    }

    // ---- the people of a section --------------------------------------------------------------------

    public long? PeopleSectionId { get; private set; }

    /// <summary>The section the people dialog is about, always as freshly read.</summary>
    public SectionView? PeopleSection => PeopleSectionId is { } id ? Structure.Sections.FirstOrDefault(s => s.Id == id) : null;

    /// <summary>An archived term is read-only: the lists are shown, every change would be refused.</summary>
    public bool PeopleReadOnly => PeopleSection?.TermStatus == TermStatus.Archived;

    public IReadOnlyList<PersonView> Roster { get; private set; } = [];

    /// <summary>Active teachers not yet assigned to this section.</summary>
    public IReadOnlyList<AccountSummary> TeacherChoices { get; private set; } = [];

    /// <summary>Active students not yet enrolled in this section.</summary>
    public IReadOnlyList<AccountSummary> StudentChoices { get; private set; } = [];

    public string PickedTeacher { get; set; } = "";
    public string PickedStudent { get; set; } = "";

    public async Task OpenPeopleAsync(long sectionId)
    {
        if (Structure.Sections.All(s => s.Id != sectionId)) return;
        CloseDialog();
        Dialog = AcademicDialog.People;
        PeopleSectionId = sectionId;
        await RefreshPeopleAsync();
    }

    public Task<bool> AssignTeacherAsync() =>
        PeopleChangeAsync(PickedTeacher, "Choose a teacher.", (section, user) => academic.AssignTeacherAsync(session.Actor, section, user), () => PickedTeacher = "");

    public Task<bool> RemoveTeacherAsync(long userId) =>
        PeopleChangeAsync(userId.ToString(CultureInfo.InvariantCulture), "", (section, user) => academic.RemoveTeacherAsync(session.Actor, section, user), null);

    public Task<bool> EnrolAsync() =>
        PeopleChangeAsync(PickedStudent, "Choose a student.", (section, user) => academic.EnrolAsync(session.Actor, section, user), () => PickedStudent = "");

    public Task<bool> UnenrolAsync(long userId) =>
        PeopleChangeAsync(userId.ToString(CultureInfo.InvariantCulture), "", (section, user) => academic.UnenrolAsync(session.Actor, section, user), null);

    private async Task<bool> PeopleChangeAsync(string pickedUser, string chooseMessage, Func<long, long, Task<AcademicResult>> change, Action? clearPick)
    {
        if (_busy || PeopleSectionId is not { } sectionId) return false;
        FormError = null;
        if (!TryId(pickedUser, out var userId)) return Fail(chooseMessage);
        _busy = true;
        try
        {
            AcademicResult result;
            try
            {
                result = await change(sectionId, userId);
            }
            catch (NotAuthorizedException)
            {
                FormError = NotAllowedMessage;
                return false;
            }

            if (!result.Succeeded)
            {
                FormError = Describe(result.Error!.Value);
                if (result.Error == AcademicError.NotFound) await RefreshPeopleAsync();
                return false;
            }

            clearPick?.Invoke();
            await RefreshPeopleAsync();
            return true;
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task RefreshPeopleAsync()
    {
        await LoadAsync();
        var section = PeopleSection;
        if (PeopleSectionId is not { } sectionId || section is null)
        {
            // the section is gone (deleted elsewhere): leave the dialog and say so
            CloseDialog();
            if (!AccessDenied) SetMessage(Describe(AcademicError.NotFound), isError: true);
            return;
        }

        try
        {
            Roster = await academic.GetRosterAsync(session.Actor, sectionId);
            var teachers = await accounts.ListAsync(session.Actor, new AccountFilter(Role: Role.Teacher, Status: UserStatus.Active));
            var students = await accounts.ListAsync(session.Actor, new AccountFilter(Role: Role.Student, Status: UserStatus.Active));
            var assigned = section.Teachers.Select(t => t.UserId).ToHashSet();
            var enrolled = Roster.Select(p => p.UserId).ToHashSet();
            TeacherChoices = teachers.Where(a => !assigned.Contains(a.Id)).ToList();
            StudentChoices = students.Where(a => !enrolled.Contains(a.Id)).ToList();
        }
        catch (NotAuthorizedException)
        {
            FormError = NotAllowedMessage;
        }
        catch (KeyNotFoundException)
        {
            CloseDialog();
            SetMessage(Describe(AcademicError.NotFound), isError: true);
        }
    }

    // ---- wording ------------------------------------------------------------------------------------

    /// <summary>The plain-word reason for a refusal. <paramref name="deleting"/> makes "still in use" say what to do for that kind of item.</summary>
    public static string Describe(AcademicError error, AcademicItem? deleting = null) => error switch
    {
        AcademicError.NameRequired => "Enter a name (and a code for a subject).",
        AcademicError.InvalidDates => "The end date must be after the start date.",
        AcademicError.DuplicateName => "That name or code is already used. Choose a different one.",
        AcademicError.NotFound => "That item no longer exists. The lists have been refreshed.",
        AcademicError.NotEmpty => deleting switch
        {
            AcademicItem.SchoolYear => "This school year still has terms. Delete its terms first.",
            AcademicItem.Term => "This term still has sections. Delete its sections first, or archive the term instead.",
            AcademicItem.Subject => "This subject is used by sections. Delete those sections first.",
            AcademicItem.Section => "An assessment is given to this section, so it can't be deleted. Its teacher can take the assessment off this class first.",
            _ => "It is still in use, so it can't be deleted.",
        },
        AcademicError.TermOutsideSchoolYear => "The term's dates must fall inside its school year.",
        AcademicError.TermArchived => "This term is archived, so its sections can't be changed. Make the term active again first.",
        AcademicError.NotAnActiveTeacher => "Only an active teacher can be assigned to a section.",
        AcademicError.NotAnActiveStudent => "Only an active student can be enrolled in a section.",
        _ => "That could not be done.",
    };

    public static string KindWord(AcademicItem item) => item switch
    {
        AcademicItem.SchoolYear => "School year",
        AcademicItem.Term => "Term",
        AcademicItem.Subject => "Subject",
        _ => "Section",
    };

    // ---- helpers ------------------------------------------------------------------------------------

    private async Task<bool> RunFormAsync(Func<Task<AcademicResult>> call, string successMessage)
    {
        AcademicResult result;
        try
        {
            result = await call();
        }
        catch (NotAuthorizedException)
        {
            return Fail(NotAllowedMessage);
        }

        if (result.Error == AcademicError.NotFound)
        {
            CloseDialog();
            await LoadAsync();
            SetMessage(Describe(AcademicError.NotFound), isError: true);
            return false;
        }
        if (!result.Succeeded) return Fail(Describe(result.Error!.Value));

        CloseDialog();
        await LoadAsync();
        SetMessage(successMessage, isError: false);
        return true;
    }

    private bool Fail(string message)
    {
        FormError = message;
        return false;
    }

    private bool TryDates(out DateOnly starts, out DateOnly ends)
    {
        ends = default;
        if (!DateOnly.TryParseExact(FormStarts.Trim(), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out starts))
        {
            FormError = "Enter the start date.";
            return false;
        }
        if (!DateOnly.TryParseExact(FormEnds.Trim(), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out ends))
        {
            FormError = "Enter the end date.";
            return false;
        }
        return true;
    }

    private static bool TryId(string text, out long id) => long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out id) && id > 0;

    private static string Text(DateOnly date) => date.ToString(DateFormat, CultureInfo.InvariantCulture);

    private static string Count(int n, string noun) => $"{n} {noun}{(n == 1 ? "" : "s")}";

    private void Open(AcademicDialog dialog, long? editingId)
    {
        CloseDialog();
        Dialog = dialog;
        EditingId = editingId;
    }

    private void ClearForm()
    {
        FormName = "";
        FormCode = "";
        FormStarts = "";
        FormEnds = "";
        FormYearId = "";
        FormTermId = "";
        FormSubjectId = "";
        FormError = null;
    }

    private void SetMessage(string message, bool isError)
    {
        Message = message;
        MessageIsError = isError;
    }
}
