using System.Globalization;
using AdAstra.Application.Academic;
using AdAstra.Application.Accounts;
using AdAstra.Application.SystemSettings;
using AdAstra.Domain;

namespace AdAstra.Application.Assessments;

/// <summary>One line of the publish dialog: what was checked, whether it passed, and an optional line under it.</summary>
public sealed record PublishCheck(bool Passed, string Text, string? Detail = null);

/// <summary>
/// P05-UI-04: the state of the assessment editor (<c>/assessments/new</c> and <c>/assessments/{id}</c>), kept out of the Razor file
/// so it is tested without a browser. The SERVICES are the authority (permission, owner only, field rules, draft only, what
/// publishing needs); this class holds the form, puts each refusal beside its field and offers nothing a published assessment
/// can't do. Fields are saved with <see cref="SaveAsync"/>; adding, re-pointing and removing a question are their own service
/// calls and happen at once. One instance per visit (registered transient).
/// </summary>
public sealed class AssessmentEditorViewModel(AssessmentService service, QuestionService questions, MyClassesService classes, SystemSettingsService settings, ICurrentSession session, TimeProvider clock)
{
    public const string NotAllowedMessage = "You are not allowed to edit assessments.";
    public const decimal DefaultPoints = 10m;

    private sealed record Fields(string Title, string Instructions, AssessmentMode Mode, decimal? MaxSubmissions, decimal? PenaltyPercent, FeedbackRelease FeedbackRelease, decimal? MaxRunsPerQuestion);

    private static readonly Fields NewFields = new("", "", AssessmentMode.Assignment, null, 0m, FeedbackRelease.Immediately, null);

    /// <summary>What each mode suggests (P05-F12: set by an administrator in System settings, built-in values otherwise). Read on load.</summary>
    private AssessmentDefaults defaults = AssessmentDefaults.BuiltIn;

    private Fields saved = NewFields;
    private readonly Dictionary<AssessmentField, string> errors = [];

    /// <summary>Null until the draft is saved for the first time.</summary>
    public long? Id { get; private set; }
    public bool IsNew => Id is null;

    /// <summary>True once <see cref="LoadAsync"/> has run (the page shows a spinner before).</summary>
    public bool Loaded { get; private set; }

    /// <summary>The service refused (a student, or nobody signed in): the page shows a notice instead of the form.</summary>
    public bool AccessDenied { get; private set; }

    /// <summary>No such assessment, or another teacher's (the service gives the same answer for both).</summary>
    public bool NotFound { get; private set; }

    public AssessmentStatus Status { get; private set; } = AssessmentStatus.Draft;

    /// <summary>Published or closed: shown, never changed (D-044).</summary>
    public bool IsReadOnly => Status != AssessmentStatus.Draft;

    public DateTime? PublishedUtc { get; private set; }

    // ---- the form --------------------------------------------------------------------------------------------

    public string Title { get; set; } = NewFields.Title;
    public string Instructions { get; set; } = NewFields.Instructions;
    public AssessmentMode Mode { get; set; } = NewFields.Mode;

    /// <summary>Empty = unlimited.</summary>
    public decimal? MaxSubmissions { get => maxSubmissions; set { maxSubmissions = value; ModeNote = null; } }
    private decimal? maxSubmissions = NewFields.MaxSubmissions;

    /// <summary>F-TCH-11b: runs a student may make on each question. Empty = unlimited.</summary>
    public decimal? MaxRunsPerQuestion { get; set; } = NewFields.MaxRunsPerQuestion;

    /// <summary>Empty is read as 0.</summary>
    public decimal? PenaltyPercent { get => penaltyPercent; set { penaltyPercent = value; ModeNote = null; } }
    private decimal? penaltyPercent = NewFields.PenaltyPercent;

    public FeedbackRelease FeedbackRelease { get => feedbackRelease; set { feedbackRelease = value; ModeNote = null; } }
    private FeedbackRelease feedbackRelease = NewFields.FeedbackRelease;

    /// <summary>One sentence naming the rules the last mode pick filled in, or null.</summary>
    public string? ModeNote { get; private set; }

    /// <summary>The teacher picked a mode: suggest its defaults for the rules they have not changed by hand (drafts only).</summary>
    public void ChooseMode(AssessmentMode mode)
    {
        ModeNote = null;
        if (IsReadOnly || mode == Mode) return;

        var old = defaults.For(Mode);
        var next = defaults.For(mode);
        Mode = mode;

        // A rule the teacher has changed by hand no longer equals the old suggestion, so it is left alone.
        var changed = new List<string>();
        if (maxSubmissions == old.MaxSubmissions && next.MaxSubmissions != old.MaxSubmissions)
        {
            maxSubmissions = next.MaxSubmissions;
            changed.Add(AssessmentEditorText.SubmissionsPhrase(next.MaxSubmissions));
        }
        if ((penaltyPercent ?? 0m) == old.PenaltyPercent && next.PenaltyPercent != old.PenaltyPercent)
        {
            penaltyPercent = next.PenaltyPercent;
            changed.Add(AssessmentEditorText.PenaltyPhrase(next.PenaltyPercent));
        }
        if (feedbackRelease == old.FeedbackRelease && next.FeedbackRelease != old.FeedbackRelease)
        {
            feedbackRelease = next.FeedbackRelease;
            changed.Add(AssessmentEditorText.FeedbackPhrase(next.FeedbackRelease));
        }
        if (changed.Count > 0)
            ModeNote = $"Suggested for {AssessmentEditorText.Mode(mode)}: {string.Join(", ", changed)}. Change any rule on the Submission rules tab.";
    }

    public void ClearModeNote() => ModeNote = null;

    private Fields Current => new(Title, Instructions, Mode, MaxSubmissions, PenaltyPercent, FeedbackRelease, MaxRunsPerQuestion);

    /// <summary>The form differs from what was last loaded or saved.</summary>
    public bool IsChanged => Current != saved;

    public bool Busy { get; private set; }

    /// <summary>A page-level note ("Changes saved.", or why not). Null = none.</summary>
    public string? Message { get; private set; }
    public bool MessageIsError { get; private set; }

    /// <summary>The PC's own time zone: times are stored in UTC and shown in local time.</summary>
    public TimeZoneInfo Zone => clock.LocalTimeZone;

    /// <summary>The service's message for a field after the last save, or null.</summary>
    public string? Error(AssessmentField field) => errors.GetValueOrDefault(field);
    public bool HasErrors => errors.Count > 0;

    /// <summary>The form's tabs (the screen shows one at a time; see <see cref="Tab"/>).</summary>
    public const string DetailsTab = "details";
    public const string RulesTab = "rules";

    /// <summary>The tab on screen. After a refused save it is the first tab with a message, so the teacher sees what to fix.</summary>
    public string Tab { get; set; } = DetailsTab;

    /// <summary>True when a field on the Submission rules tab has a message (the tab is marked).</summary>
    public bool RulesHaveErrors => errors.Keys.Any(f => f is AssessmentField.MaxSubmissions or AssessmentField.MaxRuns or AssessmentField.Penalty or AssessmentField.FeedbackRelease);

    private bool DetailsHaveErrors => errors.Keys.Any(f => f is AssessmentField.Title or AssessmentField.Instructions or AssessmentField.Mode);

    // ---- the questions ---------------------------------------------------------------------------------------

    public IReadOnlyList<AssessmentQuestionView> Questions { get; private set; } = [];
    public decimal TotalPoints { get; private set; }

    /// <summary>The teacher's OWN bank questions not yet in this draft (a shared question is cloned first, s68). Empty when read-only.</summary>
    public IReadOnlyList<QuestionSummary> Bank { get; private set; } = [];

    public long? AddQuestionId { get; set; }
    public decimal? AddPoints { get; set; } = DefaultPoints;

    /// <summary>Why the last question change was refused, shown in the questions card. Null = none.</summary>
    public string? QuestionError { get; private set; }

    public async Task LoadAsync(long? id)
    {
        Id = id;
        AccessDenied = NotFound = false;
        Message = null;
        MessageIsError = false;
        errors.Clear();
        QuestionError = null;
        PublishOpen = false;
        PublishProblems = [];
        try
        {
            defaults = await settings.AssessmentDefaultsAsync();   // open read: what each mode suggests (P05-F12)
            if (id is null)
            {
                await service.ListAsync(session.Actor);   // the permission check: the service refuses a student here
                Status = AssessmentStatus.Draft;
                PublishedUtc = null;
                Questions = [];
                Bank = [];
                TotalPoints = 0m;
                var start = defaults.For(NewFields.Mode);
                saved = NewFields with { MaxSubmissions = start.MaxSubmissions, PenaltyPercent = start.PenaltyPercent, FeedbackRelease = start.FeedbackRelease };
                SetFields(saved);
            }
            else if (!await RefreshAsync(resetFields: true))
            {
                NotFound = true;
                SetFields(NewFields);
                Questions = [];
                Bank = [];
            }
            if (NotFound) Schedule = [];
            else await RefreshScheduleAsync();   // empty for a new assessment
            await RefreshAccommodationsAsync(keepRows: false);   // a missing assessment reads as none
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

    /// <summary>Creates the draft (first save) or saves its fields. A refusal puts each message beside its field and saves nothing.</summary>
    public async Task<bool> SaveAsync()
    {
        if (!CanEdit || Busy) return false;
        Busy = true;
        try
        {
            var input = new AssessmentInput(Title ?? "", Instructions ?? "", Mode, MaxSubmissions is { } m ? (int)m : null, PenaltyPercent ?? 0m, FeedbackRelease, MaxRunsPerQuestion is { } r ? (int)r : null);
            var creating = IsNew;
            var result = creating ? await service.CreateAsync(session.Actor, input) : await service.UpdateAsync(session.Actor, Id!.Value, input);
            errors.Clear();
            if (result.Succeeded)
            {
                Id = result.Id;
                await RefreshAsync(resetFields: true);
                if (creating)
                {
                    await RefreshScheduleAsync();   // the tabs list the classes and students once the draft exists
                    await RefreshAccommodationsAsync(keepRows: false);
                }
                SetMessage(creating ? AssessmentEditorText.Created : AssessmentEditorText.Saved, isError: false);
                return true;
            }

            if (result.Error == AssessmentError.Invalid)
            {
                foreach (var problem in result.Problems) errors.TryAdd(problem.Field, problem.Message);
                Tab = DetailsHaveErrors ? DetailsTab : RulesHaveErrors ? RulesTab : Tab;
                SetMessage(AssessmentEditorText.FixErrors, isError: true);
            }
            else
            {
                if (result.Error == AssessmentError.NotDraft) await RefreshAsync(resetFields: true);
                SetMessage(AssessmentEditorText.Describe(result.Error!.Value), isError: true);
            }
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

    public async Task<bool> AddQuestionAsync()
    {
        if (!CanEdit || IsNew) return false;
        if (AddQuestionId is not { } questionId)
        {
            QuestionError = AssessmentEditorText.ChooseQuestion;
            return false;
        }
        var ok = await ChangeQuestionsAsync(() => service.AddQuestionAsync(session.Actor, Id!.Value, questionId, AddPoints ?? 0m));
        if (ok)
        {
            AddQuestionId = null;
            AddPoints = DefaultPoints;
        }
        return ok;
    }

    /// <summary>An empty box is sent as 0, which the service refuses with its own message; the box then shows the stored points again.</summary>
    public Task<bool> SetPointsAsync(long rowId, decimal? points) =>
        CanEdit ? ChangeQuestionsAsync(() => service.SetPointsAsync(session.Actor, rowId, points ?? 0m)) : Task.FromResult(false);

    public Task<bool> RemoveQuestionAsync(long rowId) =>
        CanEdit ? ChangeQuestionsAsync(() => service.RemoveQuestionAsync(session.Actor, rowId)) : Task.FromResult(false);

    // ---- publish ---------------------------------------------------------------------------------------------

    public bool PublishOpen { get; private set; }

    /// <summary>What the service refused at publish time (it may see more than this screen: another window, a test edit).</summary>
    public IReadOnlyList<string> PublishProblems { get; private set; } = [];

    /// <summary>The same checks the service makes before it publishes, worked out from what is on the screen, plus unsaved changes
    /// (publishing uses what is saved). The service still decides.</summary>
    public IReadOnlyList<PublishCheck> PublishChecks
    {
        get
        {
            var checks = new List<PublishCheck>();
            if (IsChanged) checks.Add(new(false, AssessmentEditorText.UnsavedChanges, AssessmentEditorText.UnsavedDetail));
            if (Questions.Count == 0)
            {
                checks.Add(new(false, AssessmentEditorText.NoQuestions));
            }
            else if (Questions.All(q => q.TestCount > 0 && q.IsReady))
            {
                checks.Add(new(true, AssessmentEditorText.AllReady(Questions.Count), AssessmentEditorText.AllReadyDetail));
            }
            else
            {
                for (var i = 0; i < Questions.Count; i++)
                {
                    var q = Questions[i];
                    checks.Add(q.TestCount == 0 ? new(false, AssessmentEditorText.NoTests(i + 1, q.Title), AssessmentEditorText.NoTestsDetail)
                        : !q.IsReady ? new(false, AssessmentEditorText.NotReady(i + 1, q.Title), AssessmentEditorText.NotReadyDetail)
                        : new(true, AssessmentEditorText.Ready(i + 1, q.Title)));
                }
            }
            checks.Add(new(true, AssessmentEditorText.Settings(saved.Mode, saved.MaxSubmissions is { } m ? (int)m : null, saved.PenaltyPercent ?? 0m, saved.FeedbackRelease)));
            return checks;
        }
    }

    public bool CanPublish => CanEdit && !IsNew && PublishChecks.All(c => c.Passed);

    /// <summary>Opens the publish dialog for a saved draft; a new or published assessment opens nothing.</summary>
    public void OpenPublish()
    {
        if (!CanEdit || IsNew) return;
        PublishOpen = true;
        PublishProblems = [];
    }

    public void ClosePublish()
    {
        PublishOpen = false;
        PublishProblems = [];
    }

    /// <summary>Publishes. Success: the dialog closes and the page turns read-only. A refusal stays in the dialog with the service's words.</summary>
    public async Task<bool> ConfirmPublishAsync()
    {
        if (!PublishOpen || !CanPublish || Busy) return false;
        Busy = true;
        try
        {
            var result = await service.PublishAsync(session.Actor, Id!.Value);
            await RefreshAsync(resetFields: true);
            if (result.Succeeded)
            {
                ClosePublish();
                SetMessage(AssessmentEditorText.Published(Title), isError: false);
                return true;
            }
            PublishProblems = result.Error == AssessmentError.Invalid
                ? result.Problems.Select(p => p.Message).ToList()
                : [AssessmentEditorText.Describe(result.Error!.Value)];
            return false;
        }
        catch (NotAuthorizedException)
        {
            PublishProblems = [NotAllowedMessage];
            return false;
        }
        finally
        {
            Busy = false;
        }
    }

    // ---- classes and schedule (F-TCH-09) ---------------------------------------------------------------------

    public const string ScheduleTab = "schedule";

    /// <summary>What the browser's date-time field holds (it may add seconds).</summary>
    private static readonly string[] LocalFormats = ["yyyy-MM-ddTHH:mm", "yyyy-MM-ddTHH:mm:ss"];

    private readonly Dictionary<(long SectionId, ScheduleField Field), string> scheduleErrors = [];

    /// <summary>The teacher's own classes in active terms, plus every class the assessment is already given to (an archived one is
    /// <see cref="ScheduleRow.Locked"/>), by subject code then section name. Empty for a new assessment.</summary>
    public IReadOnlyList<ScheduleRow> Schedule { get; private set; } = [];

    /// <summary>A saved draft or a published assessment (a deadline may still move, s79 decision 1); never a closed one.</summary>
    public bool CanEditSchedule => Loaded && !AccessDenied && !NotFound && !IsNew && Status != AssessmentStatus.Closed;

    /// <summary>The tab differs from what was last loaded or saved. Separate from <see cref="IsChanged"/>: the schedule has its own Save.</summary>
    public bool ScheduleChanged => Schedule.Any(r => r.Current != r.Saved);

    public bool ScheduleHasErrors => scheduleErrors.Count > 0;

    /// <summary>The message beside a class (or one of its fields) after the last schedule save, or null.</summary>
    public string? ScheduleError(long sectionId, ScheduleField field) => scheduleErrors.GetValueOrDefault((sectionId, field));

    /// <summary>
    /// Sends every ticked class with its times (converted from the PC's zone to UTC) to the service, which replaces the whole
    /// schedule. An unreadable time is refused here, before the service is asked; the service's refusals go beside their class.
    /// </summary>
    public async Task<bool> SaveScheduleAsync()
    {
        if (!CanEditSchedule || Busy) return false;
        scheduleErrors.Clear();
        var entries = new List<ScheduleEntry>();
        foreach (var row in Schedule.Where(r => r.Given))
        {
            if (!TryToUtc(row.Opens, Zone, out var opens)) scheduleErrors[(row.SectionId, ScheduleField.Opens)] = AssessmentEditorText.UnreadableTime;
            if (!TryToUtc(row.Closes, Zone, out var closes)) scheduleErrors[(row.SectionId, ScheduleField.Closes)] = AssessmentEditorText.UnreadableTime;
            entries.Add(new(row.SectionId, opens, closes, row.TimeLimit is { } t ? (int)Math.Clamp(Math.Round(t), int.MinValue, int.MaxValue) : null));
        }
        if (scheduleErrors.Count > 0)
        {
            RefuseSchedule();
            return false;
        }

        Busy = true;
        try
        {
            var result = await service.SetScheduleAsync(session.Actor, Id!.Value, entries);
            if (result.Succeeded)
            {
                await RefreshScheduleAsync();
                await RefreshAccommodationsAsync(keepRows: true);   // who can be given an accommodation follows the classes
                SetMessage(AssessmentEditorText.ScheduleSaved, isError: false);
                return true;
            }

            if (result.Error == AssessmentError.Invalid)
            {
                foreach (var p in result.Problems)
                {
                    if (p.SectionId is not { } section) continue;
                    scheduleErrors.TryAdd((section, p.Field switch
                    {
                        AssessmentField.Window => ScheduleField.Closes,
                        AssessmentField.TimeLimit => ScheduleField.TimeLimit,
                        _ => ScheduleField.Class,
                    }), p.Message);
                }
                RefuseSchedule();
            }
            else
            {
                // Closed (or deleted) in another window meanwhile: read the status again so the tab stops offering a change.
                if (!await RefreshAsync(resetFields: false)) NotFound = true;
                SetMessage(AssessmentEditorText.Describe(result.Error!.Value), isError: true);
            }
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

    /// <summary>Puts every class back to what was last loaded or saved.</summary>
    public void DiscardSchedule()
    {
        foreach (var row in Schedule) row.Restore();
        scheduleErrors.Clear();
        Message = null;
    }

    /// <summary>Reads the date-time field's local text in <paramref name="zone"/>; empty means no time. False when it can't be read,
    /// or names a time the zone skips (a clock change).</summary>
    public static bool TryToUtc(string? local, TimeZoneInfo zone, out DateTime? utc)
    {
        utc = null;
        if (string.IsNullOrWhiteSpace(local)) return true;
        if (!DateTime.TryParseExact(local.Trim(), LocalFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)) return false;
        parsed = DateTime.SpecifyKind(parsed, DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(parsed)) return false;
        utc = TimeZoneInfo.ConvertTimeToUtc(parsed, zone);
        return true;
    }

    /// <summary>A stored UTC time as the date-time field takes it, in <paramref name="zone"/>; null stays empty.</summary>
    public static string? ToLocalInput(DateTime? utc, TimeZoneInfo zone) => utc is { } t
        ? TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(t, DateTimeKind.Utc), zone).ToString(LocalFormats[0], CultureInfo.InvariantCulture)
        : null;

    /// <summary>Reads the schedule and the teacher's classes again and starts the tab from them.</summary>
    private async Task RefreshScheduleAsync()
    {
        scheduleErrors.Clear();
        if (Id is not { } id)
        {
            Schedule = [];
            return;
        }
        var given = (await service.GetScheduleAsync(session.Actor, id) ?? []).ToDictionary(s => s.SectionId);
        var rows = new List<(string Subject, string Section, ScheduleRow Row)>();
        foreach (var s in given.Values)
        {
            rows.Add((s.SubjectCode, s.SectionName, NewRow(s.SectionId, s.SubjectCode, s.SectionName, s.TermName, s.TermStatus, s)));
        }
        foreach (var c in await classes.GetMyClassesAsync(session.Actor))
        {
            if (c.TermStatus == TermStatus.Active && !given.ContainsKey(c.Id))
                rows.Add((c.SubjectCode, c.Name, NewRow(c.Id, c.SubjectCode, c.Name, c.TermName, c.TermStatus, null)));
        }
        Schedule = rows
            .OrderBy(r => r.Subject, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.Section, StringComparer.OrdinalIgnoreCase)
            .Select(r => r.Row)
            .ToList();
    }

    private ScheduleRow NewRow(long sectionId, string subject, string section, string term, TermStatus status, ScheduleView? given)
    {
        var row = new ScheduleRow
        {
            SectionId = sectionId,
            Name = $"{subject} · {section}",
            TermName = term,
            Locked = status == TermStatus.Archived,
        };
        row.Saved = new(given is not null, ToLocalInput(given?.OpensUtc, Zone), ToLocalInput(given?.ClosesUtc, Zone), given?.TimeLimitMinutes);
        row.Restore();
        return row;
    }

    private void RefuseSchedule()
    {
        Tab = ScheduleTab;
        SetMessage(AssessmentEditorText.ScheduleFixErrors, isError: true);
    }

    // ---- accommodations (F-TCH-10) ---------------------------------------------------------------------------

    public const string AccommodationsTab = "accommodations";

    private readonly List<AccommodationRow> accommodations = [];
    private IReadOnlyList<AccommodationRow> savedAccommodations = [];
    private IReadOnlyList<AccommodationStudent> students = [];
    private readonly Dictionary<(long StudentUserId, AccommodationField Field), string> accommodationErrors = [];

    /// <summary>The students given an accommodation, in the order they were loaded (by name) then added. Empty for a new assessment.</summary>
    public IReadOnlyList<AccommodationRow> Accommodations => accommodations;

    /// <summary>Students in a class the assessment is given to who are not listed yet, by name: the "Add student" choices.</summary>
    public IReadOnlyList<AccommodationStudent> AddableStudents =>
        students.Where(s => accommodations.All(r => r.StudentUserId != s.StudentUserId)).ToList();

    /// <summary>The student picked in the "Add student" list, or null.</summary>
    public long? AddStudentId { get; set; }

    /// <summary>Why the last "Add" did nothing, or null.</summary>
    public string? AccommodationAddError { get; private set; }

    /// <summary>Same rule as the schedule (the service's): a saved draft or a published assessment, never a closed one.</summary>
    public bool CanEditAccommodations => CanEditSchedule;

    /// <summary>A row was added, removed or changed since the last load or save. Separate from the fields' and the schedule's saves.</summary>
    public bool AccommodationsChanged =>
        accommodations.Count != savedAccommodations.Count
        || accommodations.Any(r => r.Saved is null || r.Current != r.Saved);

    public bool AccommodationsHaveErrors => accommodationErrors.Count > 0;

    /// <summary>The message beside a student (or one of their fields) after the last save, or null.</summary>
    public string? AccommodationError(long studentUserId, AccommodationField field) => accommodationErrors.GetValueOrDefault((studentUserId, field));

    /// <summary>Puts the picked student on the list with empty fields (nothing is saved yet). False when none is picked or they are listed.</summary>
    public bool AddAccommodation()
    {
        if (!CanEditAccommodations) return false;
        var student = AddableStudents.FirstOrDefault(s => s.StudentUserId == AddStudentId);
        if (student is null)
        {
            AccommodationAddError = AssessmentEditorText.ChooseStudent;
            return false;
        }
        accommodations.Add(new AccommodationRow { StudentUserId = student.StudentUserId, Name = AssessmentEditorText.StudentLine(student.DisplayName, student.Username) });
        AddStudentId = null;
        AccommodationAddError = null;
        return true;
    }

    /// <summary>Takes a student off the list (saved with the rest). A student who left may be removed too; that is all they allow.</summary>
    public void RemoveAccommodation(long studentUserId)
    {
        if (!CanEditAccommodations) return;
        accommodations.RemoveAll(r => r.StudentUserId == studentUserId);
        foreach (var key in accommodationErrors.Keys.Where(k => k.StudentUserId == studentUserId).ToList()) accommodationErrors.Remove(key);
    }

    /// <summary>
    /// Sends the whole list (times converted from the PC's zone to UTC; empty extra minutes as none) to the service, which
    /// replaces it. An unreadable time is refused here first; the service's refusals go beside their student.
    /// </summary>
    public async Task<bool> SaveAccommodationsAsync()
    {
        if (!CanEditAccommodations || Busy) return false;
        accommodationErrors.Clear();
        var entries = new List<AccommodationEntry>();
        foreach (var row in accommodations)
        {
            if (!TryToUtc(row.Opens, Zone, out var opens)) accommodationErrors[(row.StudentUserId, AccommodationField.Opens)] = AssessmentEditorText.UnreadableTime;
            if (!TryToUtc(row.Closes, Zone, out var closes)) accommodationErrors[(row.StudentUserId, AccommodationField.Closes)] = AssessmentEditorText.UnreadableTime;
            var extra = row.ExtraMinutes is { } m ? (int)Math.Clamp(Math.Round(m), int.MinValue, int.MaxValue) : 0;
            entries.Add(new(row.StudentUserId, extra, opens, closes));
        }
        if (accommodationErrors.Count > 0)
        {
            RefuseAccommodations();
            return false;
        }

        Busy = true;
        try
        {
            var result = await service.SetAccommodationsAsync(session.Actor, Id!.Value, entries);
            if (result.Succeeded)
            {
                await RefreshAccommodationsAsync(keepRows: false);
                SetMessage(AssessmentEditorText.AccommodationsSaved, isError: false);
                return true;
            }

            if (result.Error == AssessmentError.Invalid)
            {
                foreach (var p in result.Problems)
                {
                    if (p.StudentUserId is not { } student) continue;
                    accommodationErrors.TryAdd((student, p.Field switch
                    {
                        AssessmentField.ExtraTime => AccommodationField.ExtraMinutes,
                        AssessmentField.Window => AccommodationField.Closes,
                        _ => AccommodationField.Student,
                    }), p.Message);
                }
                RefuseAccommodations();
            }
            else
            {
                // Closed (or deleted) in another window meanwhile: read the status again so the tab stops offering a change.
                if (!await RefreshAsync(resetFields: false)) NotFound = true;
                SetMessage(AssessmentEditorText.Describe(result.Error!.Value), isError: true);
            }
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

    /// <summary>Puts the list back to what was last loaded or saved: added rows go, removed rows come back, typed values return.</summary>
    public void DiscardAccommodations()
    {
        accommodations.Clear();
        foreach (var row in savedAccommodations)
        {
            row.Restore();
            accommodations.Add(row);
        }
        accommodationErrors.Clear();
        AccommodationAddError = null;
        AddStudentId = null;
        Message = null;
    }

    /// <summary>
    /// Reads the accommodations and the students who may be given one. With <paramref name="keepRows"/> (after a schedule save)
    /// only who is in class changes: the rows and what the teacher typed stay.
    /// </summary>
    private async Task RefreshAccommodationsAsync(bool keepRows)
    {
        if (!keepRows)
        {
            accommodations.Clear();
            savedAccommodations = [];
            accommodationErrors.Clear();
            AccommodationAddError = null;
            AddStudentId = null;
        }
        if (Id is not { } id)
        {
            students = [];
            return;
        }
        var view = await service.GetAccommodationsAsync(session.Actor, id);
        students = view?.Students ?? [];
        var inClass = students.Select(s => s.StudentUserId).ToHashSet();
        if (keepRows)
        {
            foreach (var row in accommodations) row.InClass = inClass.Contains(row.StudentUserId);
            foreach (var row in savedAccommodations) row.InClass = inClass.Contains(row.StudentUserId);
            return;
        }
        foreach (var a in view?.Accommodations ?? [])
        {
            var row = new AccommodationRow
            {
                StudentUserId = a.StudentUserId,
                Name = AssessmentEditorText.StudentLine(a.DisplayName, a.Username),
                InClass = a.InClass,
                Saved = new(a.ExtraMinutes == 0 ? null : a.ExtraMinutes, ToLocalInput(a.OpensUtc, Zone), ToLocalInput(a.ClosesUtc, Zone)),
            };
            row.Restore();
            accommodations.Add(row);
        }
        savedAccommodations = accommodations.ToList();
    }

    private void RefuseAccommodations()
    {
        Tab = AccommodationsTab;
        SetMessage(AssessmentEditorText.AccommodationsFixErrors, isError: true);
    }

    // ---- helpers ---------------------------------------------------------------------------------------------

    private bool CanEdit => Loaded && !AccessDenied && !NotFound && !IsReadOnly;

    /// <summary>Reads the assessment (and, for a draft, the bank) again. False when the service says it doesn't exist for this teacher.</summary>
    private async Task<bool> RefreshAsync(bool resetFields)
    {
        var view = await service.GetAsync(session.Actor, Id!.Value);
        if (view is null) return false;

        Status = view.Status;
        PublishedUtc = view.PublishedUtc;
        Questions = view.Questions;
        TotalPoints = view.TotalPoints;
        var loaded = new Fields(view.Title, view.Instructions, view.Mode, view.MaxSubmissions, view.PenaltyPercent, view.FeedbackRelease, view.MaxRunsPerQuestion);
        if (resetFields) SetFields(loaded);
        saved = loaded;

        if (view.Status == AssessmentStatus.Draft)
        {
            var used = view.Questions.Select(q => q.QuestionId).ToHashSet();
            Bank = (await questions.ListAsync(session.Actor, new QuestionFilter(QuestionScope.Mine)))
                .Where(q => q.IsMine && !used.Contains(q.Id)).OrderBy(q => q.Title, StringComparer.OrdinalIgnoreCase).ToList();
        }
        else
        {
            Bank = [];
        }
        return true;
    }

    private async Task<bool> ChangeQuestionsAsync(Func<Task<AssessmentResult>> change)
    {
        if (Busy) return false;
        Busy = true;
        try
        {
            var result = await change();
            QuestionError = result.Succeeded ? null
                : result.Error == AssessmentError.Invalid ? result.Problems.FirstOrDefault()?.Message ?? AssessmentEditorText.Describe(AssessmentError.Invalid)
                : AssessmentEditorText.Describe(result.Error!.Value);
            // The form keeps what the teacher typed; only the questions, points and bank are read again.
            if (!await RefreshAsync(resetFields: false)) NotFound = true;
            return result.Succeeded;
        }
        catch (NotAuthorizedException)
        {
            QuestionError = NotAllowedMessage;
            return false;
        }
        finally
        {
            Busy = false;
        }
    }

    private void SetFields(Fields f)
    {
        Title = f.Title;
        Instructions = f.Instructions;
        Mode = f.Mode;
        MaxSubmissions = f.MaxSubmissions;
        PenaltyPercent = f.PenaltyPercent;
        FeedbackRelease = f.FeedbackRelease;
        MaxRunsPerQuestion = f.MaxRunsPerQuestion;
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
