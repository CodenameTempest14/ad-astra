# Account

`LoginPanel.razor`: the sign-in page's content (template `shared-login`): app icon, card with title, the one failure message, the "ask your teacher" hint after repeated failures, username, `PasswordField` and a submit button inside a real `<form>` (Enter signs in). Presentational only: `Pages/Login.razor` owns the `LoginViewModel` (in `AdAstra.Application/Accounts`, tested without a browser) and passes its state in.
