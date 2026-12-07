using AdAstra.Application.SystemSettings;

namespace AdAstra.Application.Accounts;

// P04-UI-03: the state and rules of the forced change-password dialog (template change-password-dialog, "Required at first sign-in"),
// kept out of the Razor file so they can be tested without a browser. The dialog only binds the two fields and shows what this says.

public enum ChangePasswordOutcome
{
    Saved,
    /// <summary>The confirmation differs from the new password. The service was not asked.</summary>
    Mismatch,
    /// <summary>The service said no (weak, same as the temporary one, not signed in, not allowed). <see cref="ChangePasswordViewModel.Message"/> says why.</summary>
    Refused,
    /// <summary>A save is already running; this press was ignored.</summary>
    Busy,
}

public sealed class ChangePasswordViewModel(AuthenticationService auth, ICurrentSession session, SystemSettingsService? settings = null)
{
    public const string MismatchMessage = "The two passwords are different.";
    public const string SameAsTemporaryMessage = "Choose a password that is different from the temporary one.";
    public const string WeakMessage = "That password does not meet the rules yet.";
    public const string NotAllowedMessage = "The password could not be changed. Sign out and sign in again.";

    private bool _busy;

    public string NewPassword { get; set; } = "";
    public string Confirmation { get; set; } = "";
    public string? Message { get; private set; }
    public bool Busy => _busy;

    /// <summary>The shortest password the school allows (System settings, P04-UI-07). 8 until <see cref="LoadAsync"/> has asked.
    /// The service enforces it either way; this only keeps the dialog's list and Save button telling the truth.</summary>
    public int MinimumLength { get; private set; } = PasswordPolicy.LowestMinimumLength;

    public async Task LoadAsync()
    {
        if (settings is not null) MinimumLength = (await settings.PublicAsync()).PasswordMinimumLength;
    }

    /// <summary>The D-041 rules in a fixed order, each met or not (the dialog shows a check or an empty circle).</summary>
    public IReadOnlyList<(PasswordProblem Rule, bool Met)> Rules
    {
        get
        {
            var unmet = PasswordPolicy.Check(NewPassword, MinimumLength);
            return Enum.GetValues<PasswordProblem>().Select(rule => (rule, !unmet.Contains(rule))).ToList();
        }
    }

    /// <summary>Wireframe: Save stays disabled until every rule is met. The confirmation is checked when Save is pressed.</summary>
    public bool CanSave => !_busy && Rules.All(r => r.Met);

    public async Task<ChangePasswordOutcome> SaveAsync()
    {
        if (_busy) return ChangePasswordOutcome.Busy;   // set before the first await, so a double press is caught

        if (NewPassword != Confirmation)
        {
            Message = MismatchMessage;
            return ChangePasswordOutcome.Mismatch;
        }

        _busy = true;
        try
        {
            AccountResult result;
            try
            {
                result = await auth.ChooseNewPasswordAsync(session.Actor, NewPassword);
            }
            catch (NotAuthorizedException)
            {
                result = AccountResult.Refused(AccountError.NotAllowed);   // nobody signed in
            }
            NewPassword = "";   // a password is never kept longer than the one call, whatever the result
            Confirmation = "";

            if (!result.Succeeded)
            {
                Message = result.Error switch
                {
                    AccountError.WeakPassword => WeakMessage,
                    AccountError.SameAsCurrent => SameAsTemporaryMessage,
                    _ => NotAllowedMessage,
                };
                return ChangePasswordOutcome.Refused;
            }

            Message = null;
            session.MarkPasswordChanged();
            return ChangePasswordOutcome.Saved;
        }
        finally
        {
            _busy = false;
        }
    }
}
