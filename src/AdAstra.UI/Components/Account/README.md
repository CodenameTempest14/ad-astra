# Account

`LoginPanel.razor`: the sign-in page's content (template `shared-login`): app icon, card with title, the one failure message, the "ask your teacher" hint after repeated failures, username, `PasswordField` and a submit button inside a real `<form>` (Enter signs in). Presentational only: `Pages/Login.razor` owns the `LoginViewModel` (in `AdAstra.Application/Accounts`, tested without a browser) and passes its state in.

`FirstRunPanel.razor`: state `first-run` of `shared-login` (D-038, P04-UI-02b): "Create the administrator account" with display name, username, password (strength bar), the five password rules as a checklist that ticks while typing (from `PasswordPolicy`), confirm password and one button. Presentational only: `Pages/FirstRun.razor` owns the `FirstRunViewModel`.

`ChangePasswordDialog.razor`: template `change-password-dialog`, variant "Required at first sign-in" (P04-UI-03): the dialog that cannot be closed (no X, Escape does nothing; `AppModal Closable="false"`) shown by `ShellLayout` while the signed-in account still has a temporary password. New password with strength bar and the five D-041 rules as a checklist, confirm password, "Sign out" and "Save password" (disabled until every rule is met). Presentational only: `ShellLayout` owns the `ChangePasswordViewModel`.
