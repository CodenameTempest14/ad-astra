# Target: teacher-backup-restore

Page template `teacher-backup-restore` (P04-UI-04), the administrator's backup screen, drawn from the Approved Tabler settings page (cards with actions), inside the `shared-toolchain-status` shell frame as an administrator (sidebar row **Backup and restore** active). The `*.png` files are made by `npm run capture-targets -- teacher-backup-restore`; `last-pass.json` records the latest `npm run pass`. The HTML files were written by a one-off generator (s50, not kept); edit the HTML.

| State | Shows |
|---|---|
| `default` | "Back up now" card and the history of four made-up files (a backup from this morning, a safety copy, two older backups) |
| `empty` | no backups yet: empty state |
| `backed-up` | green note "Backup saved as ..." and the new file at the top of the list |
| `failed` | red alert with what / why / fix (not enough free space) |
| `restore` | "Restore this backup?" over the page: file named, warning, empty word box, red Restore disabled |
| `restore-typed` | the word RESTORE typed: red Restore enabled |
| `restore-refused` | a refusal (damaged file) inside the dialog, Restore still disabled |

Approved by the agent under auto-pilot (s50); the owner reviews (see `approved.json`).

## What differs from the template (decisions, s50)

- **No left settings nav**: the Tabler settings page has one; Ad Astra has only this page so far. Revisit with P04-UI-07 (system settings).
- **Two cards, not a form**: "Back up now" (one button) and the history table (one "Restore…" per row). Restoring is a dialog with a typed word, never a single click.
- **Safety copies are listed too** (type "Safety copy"): they are what lets an administrator undo a restore, so they have to be visible.
- **No sort, paging or delete**: the list is short; deleting backups is not built (and would be a destructive feature that needs approval).
- **The folder path is not shown**: the ACL write-up for the backup folder belongs to P04-F04.
