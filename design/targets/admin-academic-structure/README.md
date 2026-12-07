# Target: admin-academic-structure

Page template `admin-academic-structure` (P04-UI-05), the administrator's academic-structure screen, drawn from the Approved Tabler tabs + sortable-table pattern, inside the `shared-toolchain-status` shell frame as an administrator (sidebar row **Academic structure** active). The `*.png` files are made by `npm run capture-targets -- admin-academic-structure`; `last-pass.json` records the latest `npm run pass`. The HTML files were written by a one-off generator (s53, not kept); edit the HTML.

| State | Shows |
|---|---|
| `default` | Terms tab: two school years (2026-2027, 2025-2026) with their terms; Active and Archived badges |
| `empty` | no school years yet: empty state, New term disabled |
| `subjects` | Subjects tab: code, name, number of sections |
| `sections` | Sections tab: section, subject, term (an archived one is marked), teachers, students |
| `year-form` | "New school year" dialog with a refusal ("The end date must be after the start date.") |
| `term-form` | "New term" dialog, school year chosen, name and dates empty |
| `section-form` | "New section" dialog: term, subject and name, nothing chosen |
| `people` | teachers and students of one section, with pick-lists to assign / enrol |
| `people-readonly` | the same for a section of an archived term: explanation, lists, no change buttons |
| `delete-refused` | "Delete term?" with the refusal "still has sections" inside the dialog |

Approved by the agent under auto-pilot (s53); the owner reviews (see `approved.json`).

## What differs from the template (decisions, s53)

- **Tabs on the card header, one table per tab**: Terms (grouped by school year), Subjects, Sections. The template is one sortable table; sorting is left out because the lists are short (the order is the service's: newest year first, subjects by code).
- **Fixed column widths** (`table-layout: fixed`) so the Terms tables of different school years line up and the six-column Sections table fits the 1078 px content area (cells wrap).
- **Roster scrolls** (max 11 rem) so the people dialog stays inside a 768 px window.
- **Accepted deviation** (`deviations.json`): the native date field draws its calendar glyph differently in WebView2 (the app) than in the Chromium that made these images, twice per dialog (`year-form`, `term-form`, about 300 px). The cap is 330 px.
- The sidebar frame of `teacher-account-management`, `teacher-backup-restore` and `change-password-dialog` got the new **Academic structure** row (re-captured and re-passed, s53).
- **s56:** the Sections tab header (states `sections`, `section-form`, `people`, `people-readonly`) got a secondary **Import class list** button, the way into `admin-class-import`; patched at that one spot, re-captured and re-passed.
