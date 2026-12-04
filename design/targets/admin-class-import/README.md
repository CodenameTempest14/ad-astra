# Target: admin-class-import

Page template `admin-class-import` (P04-UI-06), the administrator's class-list import wizard, drawn from the Approved Tabler wizard inside the
`shared-toolchain-status` shell frame as an administrator (no sidebar row is active: the page is reached from Academic structure → Sections). The `*.png`
files are made by `npm run capture-targets -- admin-class-import`; `last-pass.json` records the latest `npm run pass`. The HTML was written by a one-off
dump of the specimen (s56, not kept) and then compared with the template by eye; edit the HTML.

| State | Shows |
|---|---|
| `default` | step 1: section list and file field, nothing chosen |
| `file-problem` | step 1: a section and a file chosen, the reader's "The file is too big." refusal |
| `preview` | step 2: counts, six rows (new account, enrol, already in section, two skipped with their reasons in red), Back and Import |
| `done` | step 3: the summary and two one-time passwords, Print and Done |

Approved by the agent under auto-pilot (s56); the owner reviews (see `approved.json`).

## What differs from the template (decisions, s56)

- No illustration and no logo above the card (the shell already has the logo); the card is 44 rem wide (the template's is 30 rem) so the preview table fits.
- The template's progress bar and button row under the card are kept; the step name is the `hr-text` divider ("Step 2 of 3").
- The preview and password lists scroll inside a 15 rem box so the step's buttons stay inside a 768 px window.
