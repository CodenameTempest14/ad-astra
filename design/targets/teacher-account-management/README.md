# Target: teacher-account-management

Page template `teacher-account-management` (P04-UI-03), the administrator's account list, drawn from the Approved wireframes `account-filter-bar`, `account-list-table`, `account-create-edit-dialog` and `password-reset-dialog` (both steps), inside the `shared-toolchain-status` shell frame as an administrator (sidebar row **Accounts** active). The `*.png` files are made by `npm run capture-targets -- teacher-account-management`; `last-pass.json` records the latest `npm run pass`. The HTML files were written by a one-off generator (s48); edit the HTML, not the generator.

| State | Shows |
|---|---|
| `default` | list of six placeholder accounts: administrator ("you"), teacher, a locked, a "must change password", a deactivated and an ordinary student |
| `filtered` | search "sample" + role Student: "2 accounts match", Clear filters |
| `create` | New account dialog after a refusal (username taken) |
| `edit` | Edit account (username read-only) |
| `reset` | Reset password? confirm (locked student) |
| `temporary-password` | the temporary password shown once (after a reset) |
| `deactivate` | Deactivate this account? confirm |

Approved by the agent under auto-pilot (s48); the owner reviews (see `approved.json`).

## What differs from the wireframes (decisions, s48)

- **No Section column or filter, no "Import class list"**: sections and class import arrive with P04-UI-05 and P04-UI-06.
- **No sort buttons or pagination**: the list is short for one school; the service returns everyone, sorted by name.
- **Status filter has Active and Deactivated only**: "Locked" is a condition of an active account, not a status the service filters on.
- **Locked rows show "Reset password" inline instead of "Unlock"** (a reset also lifts the lock; there is no separate unlock) and **replace Edit** with it; Edit moves into the row menu, so six columns fit the 1078 px content area at 1366 px. Inner cells use .5rem side padding (`components.css`, `.table-accounts`).
- **Avatars** follow the approved `avatar` component (round, initials from `AvatarInitials`), not the square ones in the wireframe.
- **Create has no password box**: Ad Astra makes the temporary password and shows it once afterwards (owner decision, s47). **Role is one choice** (Student / Teacher / Teacher and Administrator, D-007), as radios, not three checkboxes. **Deactivate is a menu action with its own confirm**, not an "Account is active" switch in Edit.
- **The open row menu is not drawn** (the dropdown opens by click; its items come from `AccountRowActions`, tested, and were checked in the real window).
