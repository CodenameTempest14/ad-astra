# Settings components

The System settings form (P04-UI-07, F-ADM-12, template `admin-system-settings`, Tabler settings layout): `SystemSettingsForm.razor` draws a
list of setting groups on the left (School, Passwords) and a card per group on the right with one Save for the whole form. It holds no rules:
the state lives in `SystemSettingsViewModel` (Application/SystemSettings, tested) and `SystemSettingsService` decides what is allowed. The page
`Pages/SystemSettings.razor` wires it to the view model; `Pages/Specimens/AdminSystemSettingsDefault.razor` feeds it fixed made-up data for the
UI-GATE targets. Fixed widths only (12 rem list, 48 rem column, 8 rem number box), per the s56 lesson.
