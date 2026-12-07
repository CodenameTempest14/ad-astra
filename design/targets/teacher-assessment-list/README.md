# Target: teacher-assessment-list

Page template `teacher-assessment-list` (P05-UI-03), the teacher's own assessments on `/assessments`, drawn from the Approved Tabler
datatable (filterable table with status badges, search and row actions) and the authored `empty` wireframe, inside the teacher shell
(sidebar row **Assessments** active). The `*.png` files are made by `npm run capture-targets -- teacher-assessment-list`; `last-pass.json`
records the latest `npm run pass`. The HTML files were written by `node scripts/dump-specimen.mjs teacher-assessment-list <states>` (s73)
from the rendered specimen (`Pages/Specimens/TeacherAssessmentListDefault.razor`), then looked at against the template; edit the HTML.

| State | Shows |
|---|---|
| `default` | six assessments, newest edit first: every status (Draft, Published, Closed), every mode, one to five languages, a draft with no questions ("None yet") |
| `empty` | a new teacher: no filter bar, the "No assessments yet" empty state with its New assessment action (the wireframe's words) |
| `filtered` | search "quiz" and status Draft: "2 of 6 assessments" and Clear filters |
| `delete` | the delete dialog for a draft over the list: its title, "Draft · Assignment · 3 questions", what goes and what stays |

Approved by the agent under auto-pilot (s73); the owner reviews (see `approved.json`).

## What differs from the template (decisions, s73)

- **Columns:** Title (mode under it), Languages, Status, Questions, Points, Updated, then the row actions. **Attempts is left out** until
  the student workspace (P07) brings submissions: a column of zeros would be a made-up figure.
- **No sort buttons and no paging:** a teacher's own list is short and comes newest edit first (the service's order).
- The search and the status filter sit in their own card above the table, like the approved `account-filter-bar`, not in the table card's
  header; the empty state has no filter bar (nothing to filter).
- Row actions: **Open** for every row; a "More actions" menu with **Delete…** for drafts only (published and closed assessments are kept for
  their students' work; the service refuses them anyway). Published/closed rows keep an invisible placeholder so the Open buttons line up.
- Fixed rem column widths with `table-layout: fixed`, the actions column taking the rest (s56/s72 lessons).
- Times are shown in the PC's time zone; the specimen uses UTC so the pass is the same on every PC.
