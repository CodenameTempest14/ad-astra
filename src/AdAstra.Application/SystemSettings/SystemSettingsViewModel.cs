using System.Globalization;
using AdAstra.Application.Accounts;

namespace AdAstra.Application.SystemSettings;

// P04-UI-07 (F-ADM-12): the state and rules of the System settings screen, kept out of the Razor file so they can be tested without a
// browser. The page only binds the two fields and shows what this class says. The SERVICE is the authority (it checks the permission
// and the ranges on every call); this class adds what only a screen needs: typed text that is not a number, plain-word messages beside
// the field, and the "changed / saved" state. One instance per visit (registered transient).
public sealed class SystemSettingsViewModel(SystemSettingsService settings, ICurrentSession session)
{
    public const string NotAllowedMessage = "You are not allowed to change system settings.";
    public const string SavedMessage = "Settings saved.";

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

    /// <summary>True while a field differs from what is saved.</summary>
    public bool IsChanged => SchoolName.Trim() != _saved.SchoolName || MinimumLength.Trim() != _saved.PasswordMinimumLength.ToString(CultureInfo.InvariantCulture);

    public async Task LoadAsync()
    {
        try
        {
            _saved = await settings.GetAsync(session.Actor);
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
        if (AccessDenied) Message = NotAllowedMessage;
    }

    /// <summary>True = saved. False = something is explained beside a field (or access is refused); nothing was changed.</summary>
    public async Task<bool> SaveAsync()
    {
        if (_busy || AccessDenied) return false;
        NameError = LengthError = Message = null;

        if (!int.TryParse(MinimumLength.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var length))
        {
            LengthError = "Enter a whole number from 8 to 64.";
            return false;
        }

        _busy = true;
        try
        {
            var result = await settings.UpdateAsync(session.Actor, new SystemSettingsValues(SchoolName, length));
            switch (result.Error)
            {
                case SystemSettingsError.SchoolNameTooLong:
                    NameError = $"Use {SystemSettingsService.SchoolNameMaxLength} characters or fewer.";
                    return false;
                case SystemSettingsError.MinimumLengthOutOfRange:
                    LengthError = length < PasswordPolicy.LowestMinimumLength
                        ? $"The shortest allowed is {PasswordPolicy.LowestMinimumLength} characters."
                        : $"The longest allowed is {SystemSettingsService.HighestMinimumLength} characters.";
                    return false;
            }

            _saved = await settings.GetAsync(session.Actor);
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
