# Settings components

The System settings form (P04-UI-07, F-ADM-12, template `admin-system-settings`, Tabler settings layout): `SystemSettingsForm.razor` draws a
list of setting groups on the left (School, Passwords) and a card per group on the right with one Save for the whole form. It holds no rules:
the state lives in `SystemSettingsViewModel` (Application/SystemSettings, tested) and `SystemSettingsService` decides what is allowed. The page
`Pages/SystemSettings.razor` wires it to the view model; `Pages/Specimens/AdminSystemSettingsDefault.razor` feeds it fixed made-up data for the
UI-GATE targets. Fixed widths only (12 rem list, 48 rem column, 8 rem number box), per the s56 lesson.

P06-UI-03 (s111): a third group, **Classroom network** (template `host-network-settings`): read-only cards for this PC's address, port, connection code and lab PCs signed in, and for the Windows Firewall rule (badge, sentence, the add-rule command, *Check again*). It has no Save bar. The data comes from `HostNetworkSettingsViewModel` (Application/Network) through the `Network` parameter; `Pages/Specimens/HostNetworkSettingsDefault.razor` feeds it fixed data for the targets.
