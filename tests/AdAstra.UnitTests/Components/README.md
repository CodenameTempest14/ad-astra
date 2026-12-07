# Components tests

Fast tests for the UI components (P04-UI-01): `PasswordStrength`, `AvatarInitials`, and HTML-render checks for `PasswordField` and `AppAvatar` (details a screenshot compare cannot see).

P04-UI-02: `LoginRenderTests` (the button keeps its Tabler classes when a caller adds one; the sign-in card never says "locked" or "no such user", D-042; the password is a password input in a real form).
P04-UI-02b: `FirstRunRenderTests` (the rule checklist follows the typed password and comes from `PasswordPolicy`; both password fields masked and `new-password`; the message is an alert; a typed password is never written as text).
