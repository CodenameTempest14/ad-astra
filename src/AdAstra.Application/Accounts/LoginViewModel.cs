namespace AdAstra.Application.Accounts;

// P04-UI-02: the state and the rules of the sign-in screen (template shared-login), kept out of the Razor file so they can be
// tested without a browser. The page only binds fields and shows what this class says.

/// <summary>What happened when the person pressed "Sign in".</summary>
public enum LoginOutcome
{
    SignedIn,
    /// <summary>Signed in, but an administrator reset the password: the screen must make them choose a new one first.</summary>
    SignedInMustChangePassword,
    /// <summary>One answer for every reason: unknown username, wrong password, deactivated, locked (D-042).</summary>
    Failed,
    /// <summary>A field was empty. The service was not asked and nothing was counted.</summary>
    MissingInput,
    /// <summary>A sign-in is already running; this press was ignored.</summary>
    Busy,
}

public sealed class LoginViewModel(AuthenticationService auth, ICurrentSession session)
{
    /// <summary>D-042: the same words whatever went wrong, so nobody can learn which usernames exist.</summary>
    public const string FailureMessage = "Wrong username or password. Check them and try again.";
    public const string MissingMessage = "Enter your username and your password.";
    /// <summary>The "locked" state of the template: after this many failures in a row the page adds the hint (it never says "locked").</summary>
    public const int HintAfterFailures = 3;

    private bool _busy;

    public string Username { get; set; } = "";
    public string Password { get; set; } = "";

    /// <summary>The message above the form, or null when there is none.</summary>
    public string? Message { get; private set; }

    public bool ShowError => Message is not null;
    public bool Busy => _busy;
    public int ConsecutiveFailures { get; private set; }
    public bool ShowAskTeacherHint => ConsecutiveFailures >= HintAfterFailures;

    public async Task<LoginOutcome> SubmitAsync()
    {
        if (_busy) return LoginOutcome.Busy;   // set before the first await, so a double press is caught

        if (string.IsNullOrWhiteSpace(Username) || string.IsNullOrEmpty(Password))
        {
            Message = MissingMessage;
            return LoginOutcome.MissingInput;
        }

        _busy = true;
        try
        {
            var result = await auth.SignInAsync(Username, Password);
            Password = "";   // a password is never kept longer than the one call, whatever the result

            if (!result.Succeeded)
            {
                ConsecutiveFailures++;
                Message = FailureMessage;
                return LoginOutcome.Failed;
            }

            ConsecutiveFailures = 0;
            Message = null;
            session.SignIn(result.User!);
            return result.User!.MustChangePassword ? LoginOutcome.SignedInMustChangePassword : LoginOutcome.SignedIn;
        }
        finally
        {
            _busy = false;
        }
    }
}
