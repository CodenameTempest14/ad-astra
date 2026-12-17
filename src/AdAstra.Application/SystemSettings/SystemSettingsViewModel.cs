using System.Globalization;
using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Domain;

namespace AdAstra.Application.SystemSettings;

// P04-UI-07 (F-ADM-12): the state and rules of the System settings screen, kept out of the Razor file so they can be tested without a
// browser. The page only binds the two fields and shows what this class says. The SERVICE is the authority (it checks the permission
// and the ranges on every call); this class adds what only a screen needs: typed text that is not a number, plain-word messages beside
// the field, and the "changed / saved" state. One instance per visit (registered transient).
/// <summary>P05-F12: one mode's row on the "Assessment defaults" card. Text, not numbers: the person may type anything (checked on save).</summary>
public sealed class DefaultsRow(AssessmentMode mode)
{
    public AssessmentMode Mode { get; } = mode;

    /// <summary>Empty = unlimited.</summary>
    public string Submissions { get; set; } = "";

    /// <summary>Empty is read as 0.</summary>
    public string Penalty { get; set; } = "0";

    public FeedbackRelease FeedbackRelease { get; set; } = FeedbackRelease.Immediately;

    public string? SubmissionsError { get; set; }
    public string? PenaltyError { get; set; }
    public string? FeedbackError { get; set; }
}

public sealed class SystemSettingsViewModel(SystemSettingsService settings, ICurrentSession session)
{
    public const string NotAllowedMessage = "You are not allowed to change system settings.";
    public const string SavedMessage = "Settings saved.";

    /// <summary>The setting groups (the list on the left shows one at a time, Tabler settings layout): school and passwords, and P05-F12's defaults.</summary>
    public const string GeneralGroup = "general";
    public const string DefaultsGroup = "defaults";

    /// <summary>P06-UI-03: the teacher PC's place on the classroom network (read-only: it has no Save bar).</summary>
    public const string NetworkGroup = "network";

    /// <summary>The group on screen. After a refused save it is the first group with a message, so the person sees what to fix.</summary>
    public string Group { get; set; } = GeneralGroup;

    private SystemSettingsValues _saved = new("", PasswordPolicy.LowestMinimumLength);
    private bool _busy;

    /// <summary>True when the service refused the read (not an administrator, or nobody signed in). The page shows a notice instead.</summary>
    public bool AccessDenied { get; private set; }

    public string SchoolName { get; set; } = "";

    /// <summary>Text, not a number: the person may type anything. It is checked on save.</summary>
    public string MinimumLength { get; set; } = "8";

    public string? NameError { get; private set; }

    public string? LengthError { get; private set; }

    /// <summary>"Settings saved." after a save, or the refusal notice. Null = none.</summary>
    public string? Message { get; private set; }

    public bool Busy => _busy;

    /// <summary>P05-F12: what each mode suggests in the assessment editor, one row per mode.</summary>
    public IReadOnlyList<DefaultsRow> Defaults { get; } = AssessmentDefaults.Modes.Select(m => new DefaultsRow(m)).ToList();

    public bool HasDefaultsErrors => Defaults.Any(r => r.SubmissionsError is not null || r.PenaltyError is not null || r.FeedbackError is not null);

    private AssessmentDefaults _savedDefaults = AssessmentDefaults.BuiltIn;

    private static string SubmissionsText(decimal? max) => max?.ToString("0", CultureInfo.InvariantCulture) ?? "";
    private static string PenaltyText(decimal penalty) => penalty.ToString("0.##", CultureInfo.InvariantCulture);

    private bool DefaultsChanged => Defaults.Any(r =>
    {
        var saved = _savedDefaults.For(r.Mode);
        return r.Submissions.Trim() != SubmissionsText(saved.MaxSubmissions)
            || (r.Penalty.Trim() == "" ? "0" : r.Penalty.Trim()) != PenaltyText(saved.PenaltyPercent)
            || r.FeedbackRelease != saved.FeedbackRelease;
    });

    /// <summary>Reads each row's text; a row that is not a number gets its message. Null = something to fix.</summary>
    private AssessmentDefaults? ParseDefaults()
    {
        var result = AssessmentDefaults.BuiltIn;
        var ok = true;
        foreach (var row in Defaults)
        {
            decimal? max = null;
            var maxText = row.Submissions.Trim();
            if (maxText != "")
            {
                if (decimal.TryParse(maxText, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) max = n;
                else { row.SubmissionsError = "Enter a whole number from 1 to 100, or leave it empty for unlimited."; ok = false; }
            }
            var penaltyText = row.Penalty.Trim();
            var penalty = 0m;
            if (penaltyText != "" && !decimal.TryParse(penaltyText, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out penalty))
            {
                row.PenaltyError = "Enter a number from 0 to 100.";
                ok = false;
            }
            result = result.With(row.Mode, new ModeDefaults(max, penalty, row.FeedbackRelease));
        }
        return ok ? result : null;
    }

    /// <summary>Puts the first group with a message on screen; always false (the save did not happen).</summary>
    private bool ShowFirstProblem()
    {
        if (NameError is not null || LengthError is not null) Group = GeneralGroup;
        else if (HasDefaultsErrors) Group = DefaultsGroup;
        return false;
    }

    private void ClearDefaultsErrors()
    {
        foreach (var row in Defaults) row.SubmissionsError = row.PenaltyError = row.FeedbackError = null;
    }

    /// <summary>True while a field differs from what is saved.</summary>
    public bool IsChanged => SchoolName.Trim() != _saved.SchoolName || MinimumLength.Trim() != _saved.PasswordMinimumLength.ToString(CultureInfo.InvariantCulture) || DefaultsChanged;

    public async Task LoadAsync()
    {
        try
        {
            _saved = await settings.GetAsync(session.Actor);
            _savedDefaults = await settings.AssessmentDefaultsAsync();
            AccessDenied = false;
            Message = null;
            Discard();
        }
        catch (NotAuthorizedException)
        {
            AccessDenied = true;
            Message = NotAllowedMessage;
        }
    }

    /// <summary>Puts the saved values back in the fields and clears every message beside them.</summary>
    public void Discard()
    {
        SchoolName = _saved.SchoolName;
        MinimumLength = _saved.PasswordMinimumLength.ToString(CultureInfo.InvariantCulture);
        NameError = LengthError = Message = null;
        foreach (var row in Defaults)
        {
            var saved = _savedDefaults.For(row.Mode);
            row.Submissions = SubmissionsText(saved.MaxSubmissions);
            row.Penalty = PenaltyText(saved.PenaltyPercent);
            row.FeedbackRelease = saved.FeedbackRelease;
        }
        ClearDefaultsErrors();
        if (AccessDenied) Message = NotAllowedMessage;
    }

    /// <summary>True = saved. False = something is explained beside a field (or access is refused); nothing was changed.</summary>
    public async Task<bool> SaveAsync()
    {
        if (_busy || AccessDenied) return false;
        NameError = LengthError = Message = null;
        ClearDefaultsErrors();

        // Every field is checked before anything is sent, so all the typing mistakes show at once.
        var lengthOk = int.TryParse(MinimumLength.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var length);
        if (!lengthOk) LengthError = "Enter a whole number from 8 to 64.";
        var defaults = ParseDefaults();
        if (!lengthOk || defaults is null) return ShowFirstProblem();

        _busy = true;
        try
        {
            var result = await settings.UpdateAsync(session.Actor, new SystemSettingsValues(SchoolName, length), defaults);
            switch (result.Error)
            {
                case SystemSettingsError.SchoolNameTooLong:
                    NameError = $"Use {SystemSettingsService.SchoolNameMaxLength} characters or fewer.";
                    return ShowFirstProblem();
                case SystemSettingsError.MinimumLengthOutOfRange:
                    LengthError = length < PasswordPolicy.LowestMinimumLength
                        ? $"The shortest allowed is {PasswordPolicy.LowestMinimumLength} characters."
                        : $"The longest allowed is {SystemSettingsService.HighestMinimumLength} characters.";
                    return ShowFirstProblem();
                case SystemSettingsError.AssessmentDefaultsInvalid:
                    foreach (var problem in result.DefaultsProblems)
                    {
                        var row = Defaults.Single(r => r.Mode == problem.Mode);
                        switch (problem.Field)
                        {
                            case DefaultsField.Submissions: row.SubmissionsError ??= problem.Message; break;
                            case DefaultsField.Penalty: row.PenaltyError ??= problem.Message; break;
                            default: row.FeedbackError ??= problem.Message; break;
                        }
                    }
                    return ShowFirstProblem();
            }

            _saved = await settings.GetAsync(session.Actor);
            _savedDefaults = await settings.AssessmentDefaultsAsync();
            Discard();
            Message = SavedMessage;
            return true;
        }
        catch (NotAuthorizedException)
        {
            AccessDenied = true;
            Message = NotAllowedMessage;
            return false;
        }
        finally
        {
            _busy = false;
        }
    }
}
