# System settings (Application layer)

F-ADM-12 / P04-F05 / P04-UI-07. `SystemSettingsService` reads and saves the administrator's settings (today: school name, 100 characters at most, and
the shortest password, 8 to 64) in the `SystemSettings` key/value table, behind `Permission.ManageSystemSettings` (a refusal is audited), one audit
row per real change. `PublicAsync` is the only unguarded read: name and length, for pages shown before sign-in. `SystemSettingsViewModel` is the
screen's state (typed text that is not a number, plain-word messages, changed/saved), tested without a browser. The password rules themselves
(`PasswordPolicy`, `AuthenticationService.MinimumLengthAsync`) live in `Accounts` and read the same stored key. Not built yet (owner choice, s57):
school logo, retention rules, default assessment policies.
