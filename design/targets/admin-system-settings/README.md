# Target: admin-system-settings

Page template `admin-system-settings` (P04-UI-07), the administrator's System settings screen, drawn from the Approved Tabler settings layout (a list of setting groups on the left, a card per group on the right) inside the `shared-toolchain-status` shell frame as an administrator (sidebar row **Settings** active). The `*.png` files are made by `npm run capture-targets -- admin-system-settings`; `last-pass.json` records the latest `npm run pass`. The HTML files were taken from the rendered specimen (`Pages/Specimens/AdminSystemSettingsDefault.razor`) with the logo path and the typed input values written in, then looked at against the template; edit the HTML.

| State | Shows |
|---|---|
| `default` | saved values: empty school name (placeholder), shortest password 8; Save and Discard disabled |
| `edited` | a name typed and the length changed to 12: Save and Discard enabled |
| `saved` | the success note "Settings saved."; Save disabled again |
| `errors` | a 101-character name and a length of 7, each explained beside its field |

Approved by the agent under auto-pilot (s57); the owner reviews (see `approved.json`).

## What differs from the template (decisions, s57)

- **Two groups only** (School, Passwords): logo, retention and default assessment policies are not built yet (owner choice, s57).
- The list links jump to the cards; no row is marked active (nothing switches).
- One **Save / Discard** pair for the whole form, not one button per card.
- Fixed widths (12 rem list, 48 rem column, 8 rem number box); the password hint is one string (s56 lessons).
- The sidebar frame of `teacher-account-management`, `teacher-backup-restore`, `change-password-dialog`, `admin-academic-structure` and `admin-class-import` got the new **Settings** row (re-captured and re-passed, s57).
