# System settings (Application layer)

F-ADM-12 / P04-F05 / P04-UI-07. `SystemSettingsService` reads and saves the administrator's settings (today: school name, 100 characters at most, and
the shortest password, 8 to 64) in the `SystemSettings` key/value table, behind `Permission.ManageSystemSettings` (a refusal is audited), one audit
row per real change. `PublicAsync` is the only unguarded read: name and length, for pages shown before sign-in. `SystemSettingsViewModel` is the
screen's state (typed text that is not a number, plain-word messages, changed/saved), tested without a browser. The password rules themselves
(`PasswordPolicy`, `AuthenticationService.MinimumLengthAsync`) live in `Accounts` and read the same stored key. **Default assessment
rules (P05-F12, s85):** per mode (Practice, Assignment, Exam) the submissions allowed, the penalty per extra submission and when feedback shows,
saved with the same `UpdateAsync` (all or nothing, one audit row), stored under `AssessmentDefaultsKeys` (`AssessmentDefaults.<Mode>.<Field>`),
checked by `AssessmentDefaults.Check` (the rules an assessment itself has). `AssessmentDefaultsAsync` is a second open read (the teacher's editor
uses it; nothing secret); an unset or invalid stored value reads as the built-in suggestion (`ModeDefaults.For`). The screen shows them as the
"Assessment defaults" group (`DefaultsRow` per mode). Not built yet (owner choice, s57): school logo, retention rules.
