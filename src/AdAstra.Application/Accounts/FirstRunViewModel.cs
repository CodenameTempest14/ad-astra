namespace AdAstra.Application.Accounts;

// P04-UI-02b: the state and the rules of the first-run screen (D-038: "Create the administrator account", shown when the
// database holds no account). Kept out of the Razor file so it can be tested without a browser. The page only binds fields.

/// <summary>What happened when the person pressed "Create account".</summary>
public enum FirstRunOutcome
{
    /// <summary>The administrator exists (and is signed in unless the follow-up sign-in failed: then <see cref="FirstRunViewModel.Message"/> says so).</summary>
    Created,
    /// <summary>Something is wrong with the input; <see cref="FirstRunViewModel.Message"/> says what. Nothing was created.</summary>
    Invalid,
    /// <summary>An account already exists: this screen must never make a second administrator (the service refuses too).</summary>
    NotAllowed,
    /// <summary>A creation is already running; this press was ignored.</summary>
    Busy,
}

public sealed class FirstRunViewModel(AuthenticationService auth, ICurrentSession session)
{
    public const string MissingMessage = "Enter a username, a display name and a password.";
    public const string MismatchMessage = "The two passwords are not the same. Type the password again in both fields.";
    public const string InvalidUsernameMessage = "A username can use letters A–Z, digits, dots, underscores and hyphens only (no spaces), up to 100 characters.";
    public const string NotAllowedMessage = "An account already exists, so this screen cannot create another administrator. Sign in instead.";
    public const string NotSignedInMessage = "The account was created, but signing in failed. Go to the sign-in page and use it.";

    private bool _busy;

    public string Username { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Password { get; set; } = "";
    public string ConfirmPassword { get; set; } = "";

    /// <summary>The message above the form, or null when there is none.</summary>
    public string? Message { get; private set; }

    public bool ShowError => Message is not null;
    public bool Busy => _busy;

    /// <summary>True while the database holds no account at all.</summary>
    public Task<bool> IsNeededAsync() => auth.NeedsFirstAdministratorAsync();

    public async Task<FirstRunOutcome> SubmitAsync()
    {
        if (_busy) return FirstRunOutcome.Busy;   // set before the first await, so a double press is caught
        _busy = true;
        try
        {
            if (!await IsNeededAsync())
            {
                ClearPasswords();
                Message = NotAllowedMessage;
                return FirstRunOutcome.NotAllowed;
            }

            if (string.IsNullOrWhiteSpace(Username) || string.IsNullOrWhiteSpace(DisplayName) || string.IsNullOrEmpty(Password))
            {
                Message = MissingMessage;
                return FirstRunOutcome.Invalid;
            }

            if (Password != ConfirmPassword)
            {
                ClearPasswords();
                Message = MismatchMessage;
                return FirstRunOutcome.Invalid;
            }

            var password = Password;
            ClearPasswords();   // a password is never kept longer than the one call, whatever the result

            var result = await auth.CreateFirstAdministratorAsync(Username, DisplayName, password);
            if (!result.Succeeded)
            {
                Message = Describe(result);
                return result.Error == AccountError.NotAllowed ? FirstRunOutcome.NotAllowed : FirstRunOutcome.Invalid;
            }

            var signIn = await auth.SignInAsync(Username, password);
            if (signIn.Succeeded)
            {
                Message = null;
                session.SignIn(signIn.User!);
            }
            else
            {
                Message = NotSignedInMessage;
            }
            return FirstRunOutcome.Created;
        }
        finally
        {
            _busy = false;
        }
    }

    private void ClearPasswords()
    {
        Password = "";
        ConfirmPassword = "";
    }

    /// <summary>The words for a refused creation. Never contains the password; weak passwords list the rules still unmet (D-041).</summary>
    private static string Describe(AccountResult result) => result.Error switch
    {
        AccountError.InvalidUsername => InvalidUsernameMessage,
        AccountError.DisplayNameRequired => MissingMessage,
        AccountError.WeakPassword => "Choose a stronger password. It still needs: "
            + string.Join(", ", result.PasswordProblems.Select(Describe)) + ".",
        AccountError.NotAllowed => NotAllowedMessage,
        _ => "The account could not be created. Check the fields and try again.",
    };

    private static string Describe(PasswordProblem problem) => problem switch
    {
        PasswordProblem.TooShort => $"at least {PasswordPolicy.LowestMinimumLength} characters",
        PasswordProblem.NoUppercase => "an uppercase letter",
        PasswordProblem.NoLowercase => "a lowercase letter",
        PasswordProblem.NoDigit => "a digit",
        PasswordProblem.NoSpecialCharacter => "a special character (anything that is not a letter or a digit)",
        _ => "a stronger password",
    };
}
