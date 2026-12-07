using AdAstra.Domain;

namespace AdAstra.Application.Accounts;

// P04-UI-03: the state and rules of the account-management screen (template teacher-account-management), kept out of
// the Razor files so they can be tested without a browser. The page only binds fields and shows what this class says.
// The SERVICE is the authority (every call below can still be refused whatever the screen shows); this class adds the
// things only a screen needs: dialogs, plain-word errors, "not yourself" protections, and keeping a temporary password
// only until the administrator has read it.

/// <summary>Which dialog is open. Only one at a time.</summary>
public enum AccountDialog
{
    None,
    Create,
    Edit,
    ConfirmReset,
    ConfirmDeactivate,
    ConfirmReactivate,
    /// <summary>Shown once after a create or a reset; closing it forgets the password.</summary>
    TemporaryPassword,
}

/// <summary>The three role sets D-007 allows, as the one choice the dialog offers.</summary>
public enum RoleChoice
{
    Student,
    Teacher,
    TeacherAndAdministrator,
}

public sealed class AccountManagementViewModel(AccountAdministrationService admin, ICurrentSession session)
{
    public const string NotAllowedMessage = "You are not allowed to manage accounts.";
    public const string OwnRolesMessage = "You can't change the roles of the account you are signed in with. Ask another administrator.";
    public const string OwnDeactivateMessage = "You can't deactivate the account you are signed in with. Ask another administrator.";

    private bool _busy;

    // ---- the list ---------------------------------------------------------------------------------

    public IReadOnlyList<AccountSummary> Accounts { get; private set; } = [];
    public string Search { get; set; } = "";
    public Role? RoleFilter { get; set; }
    public UserStatus? StatusFilter { get; set; }

    /// <summary>True when the service refused the list (not an administrator, or nobody signed in). The page shows a notice instead.</summary>
    public bool AccessDenied { get; private set; }

    /// <summary>A page-level note above the list (a refusal, or "X was deactivated"). Null = none.</summary>
    public string? Message { get; private set; }
    public bool MessageIsError { get; private set; }

    public int ActiveCount => Accounts.Count(a => a.Status == UserStatus.Active);
    public int DeactivatedCount => Accounts.Count(a => a.Status == UserStatus.Deactivated);
    public int LockedCount => Accounts.Count(a => a.IsLocked);

    /// <summary>The signed-in account, so the list can mark "you" and the screen can protect it.</summary>
    public long? CurrentUserId => session.User?.UserId;

    public async Task LoadAsync()
    {
        try
        {
            Accounts = await admin.ListAsync(session.Actor, new AccountFilter(Search, RoleFilter, StatusFilter));
            AccessDenied = false;
        }
        catch (NotAuthorizedException)
        {
            Accounts = [];
            AccessDenied = true;
            SetMessage(NotAllowedMessage, isError: true);
        }
    }

    // ---- dialogs and their form -------------------------------------------------------------------

    public AccountDialog Dialog { get; private set; }

    /// <summary>The row a dialog is about (edit, reset, deactivate, reactivate); null for Create.</summary>
    public AccountSummary? Target { get; private set; }

    public string FormUsername { get; set; } = "";
    public string FormDisplayName { get; set; } = "";
    public RoleChoice FormRole { get; set; } = RoleChoice.Student;

    /// <summary>The error inside the open dialog, or null.</summary>
    public string? FormError { get; private set; }

    public string? IssuedPassword { get; private set; }
    public string? IssuedFor { get; private set; }
    public bool IssuedIsReset { get; private set; }

    public bool Busy => _busy;

    public void OpenCreate()
    {
        ClearForm();
        Target = null;
        Dialog = AccountDialog.Create;
    }

    public void OpenEdit(long userId)
    {
        if (!Find(userId, out var row)) return;
        ClearForm();
        Target = row;
        FormDisplayName = row.DisplayName;
        FormRole = ChoiceOf(row.Roles);
        Dialog = AccountDialog.Edit;
    }

    public void OpenReset(long userId) => OpenConfirm(userId, AccountDialog.ConfirmReset);

    public void OpenDeactivate(long userId) => OpenConfirm(userId, AccountDialog.ConfirmDeactivate);

    public void OpenReactivate(long userId) => OpenConfirm(userId, AccountDialog.ConfirmReactivate);

    /// <summary>Closes whatever is open by any route (Cancel, X, Escape, "Done") and forgets the form and any temporary password.</summary>
    public void CloseDialog()
    {
        Dialog = AccountDialog.None;
        Target = null;
        ClearForm();
        ForgetPassword();
    }

    public void DismissIssuedPassword() => CloseDialog();

    public async Task<bool> SubmitCreateAsync()
    {
        if (_busy) return false;
        _busy = true;
        try
        {
            AccountProvisionResult result;
            try
            {
                result = await admin.CreateAsync(session.Actor, FormUsername, FormDisplayName, RolesOf(FormRole));
            }
            catch (NotAuthorizedException)
            {
                FormError = NotAllowedMessage;
                return false;
            }

            if (!result.Result.Succeeded)
            {
                FormError = Describe(result.Result.Error!.Value);
                return false;
            }

            await LoadAsync();
            ShowPassword(result, FormUsername.Trim(), isReset: false);
            FormUsername = "";
            FormDisplayName = "";
            FormRole = RoleChoice.Student;
            return true;
        }
        finally
        {
            _busy = false;
        }
    }

    public async Task<bool> SubmitEditAsync()
    {
        if (_busy || Target is null) return false;
        var row = Target;
        var roles = RolesOf(FormRole);
        var rolesChanged = !row.Roles.ToHashSet().SetEquals(roles);
        if (rolesChanged && row.Id == CurrentUserId)
        {
            FormError = OwnRolesMessage;
            return false;
        }

        _busy = true;
        try
        {
            try
            {
                if (FormDisplayName.Trim() != row.DisplayName)
                {
                    var renamed = await admin.UpdateDisplayNameAsync(session.Actor, row.Id, FormDisplayName);
                    if (!renamed.Succeeded) return await Failed(renamed.Error!.Value);
                }
                if (rolesChanged)
                {
                    var changed = await admin.ChangeRolesAsync(session.Actor, row.Id, roles);
                    if (!changed.Succeeded) return await Failed(changed.Error!.Value);
                }
            }
            catch (NotAuthorizedException)
            {
                FormError = NotAllowedMessage;
                return false;
            }

            await Succeeded($"{FormDisplayName.Trim()} was updated.");
            return true;
        }
        finally
        {
            _busy = false;
        }
    }

    public async Task<bool> ConfirmResetAsync()
    {
        if (_busy || Target is null) return false;
        var row = Target;
        _busy = true;
        try
        {
            AccountProvisionResult result;
            try
            {
                result = await admin.ResetPasswordAsync(session.Actor, row.Id);
            }
            catch (NotAuthorizedException)
            {
                FormError = NotAllowedMessage;
                return false;
            }

            if (!result.Result.Succeeded) return await Failed(result.Result.Error!.Value);

            await LoadAsync();
            ShowPassword(result, row.Username, isReset: true);
            return true;
        }
        finally
        {
            _busy = false;
        }
    }

    public async Task<bool> ConfirmDeactivateAsync()
    {
        if (_busy || Target is null) return false;
        var row = Target;
        if (row.Id == CurrentUserId)
        {
            FormError = OwnDeactivateMessage;
            return false;
        }

        return await RunAsync(() => admin.DeactivateAsync(session.Actor, row.Id), $"{row.DisplayName} was deactivated.");
    }

    public async Task<bool> ConfirmReactivateAsync()
    {
        if (_busy || Target is null) return false;
        var row = Target;
        return await RunAsync(() => admin.ReactivateAsync(session.Actor, row.Id), $"{row.DisplayName} was reactivated.");
    }

    /// <summary>The plain-word reason for a refusal, shown in the dialog (never on the sign-in page: D-042).</summary>
    public static string Describe(AccountError error) => error switch
    {
        AccountError.InvalidUsername => "Usernames use only letters, digits, dot, dash and underscore (up to 100 characters).",
        AccountError.DisplayNameRequired => "Enter the person's name.",
        AccountError.UsernameTaken => "That username is already used by another account.",
        AccountError.InvalidRoles => "Choose a role for this account.",
        AccountError.LastAdministrator => "This is the last active administrator. Make another account an administrator first.",
        AccountError.UnknownAccount => "That account no longer exists. The list has been refreshed.",
        AccountError.NotAllowed => "That can't be done for a deactivated account.",
        AccountError.WeakPassword => "The password does not meet the rules.",
        AccountError.WrongCurrentPassword => "The current password is wrong.",
        AccountError.SameAsCurrent => "The new password must differ from the current one.",
        _ => "That could not be done.",
    };

    // ---- helpers ----------------------------------------------------------------------------------

    private async Task<bool> RunAsync(Func<Task<AccountResult>> action, string successMessage)
    {
        _busy = true;
        try
        {
            AccountResult result;
            try
            {
                result = await action();
            }
            catch (NotAuthorizedException)
            {
                FormError = NotAllowedMessage;
                return false;
            }

            if (!result.Succeeded) return await Failed(result.Error!.Value);

            await Succeeded(successMessage);
            return true;
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>A refusal: the dialog stays open with the reason. If the account is gone, the dialog closes and the list refreshes instead.</summary>
    private async Task<bool> Failed(AccountError error)
    {
        if (error == AccountError.UnknownAccount)
        {
            CloseDialog();
            await LoadAsync();
            SetMessage(Describe(error), isError: true);
        }
        else
        {
            FormError = Describe(error);
        }
        return false;
    }

    private async Task Succeeded(string message)
    {
        CloseDialog();
        await LoadAsync();
        SetMessage(message, isError: false);
    }

    private void OpenConfirm(long userId, AccountDialog dialog)
    {
        if (!Find(userId, out var row)) return;
        ClearForm();
        Target = row;
        Dialog = dialog;
    }

    private bool Find(long userId, out AccountSummary row)
    {
        row = Accounts.FirstOrDefault(a => a.Id == userId)!;
        return row is not null;
    }

    private void ShowPassword(AccountProvisionResult result, string username, bool isReset)
    {
        IssuedPassword = result.TemporaryPassword;
        IssuedFor = username;
        IssuedIsReset = isReset;
        FormError = null;
        Dialog = AccountDialog.TemporaryPassword;
    }

    private void ForgetPassword()
    {
        IssuedPassword = null;
        IssuedFor = null;
        IssuedIsReset = false;
    }

    private void ClearForm()
    {
        FormUsername = "";
        FormDisplayName = "";
        FormRole = RoleChoice.Student;
        FormError = null;
    }

    private void SetMessage(string message, bool isError)
    {
        Message = message;
        MessageIsError = isError;
    }

    private static IReadOnlyCollection<Role> RolesOf(RoleChoice choice) => choice switch
    {
        RoleChoice.Student => [Role.Student],
        RoleChoice.Teacher => [Role.Teacher],
        _ => [Role.Teacher, Role.Administrator],
    };

    private static RoleChoice ChoiceOf(IReadOnlySet<Role> roles) =>
        roles.Contains(Role.Administrator) ? RoleChoice.TeacherAndAdministrator
        : roles.Contains(Role.Teacher) ? RoleChoice.Teacher
        : RoleChoice.Student;
}
