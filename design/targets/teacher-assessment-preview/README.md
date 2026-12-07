# Target: teacher-assessment-preview

Page template `teacher-assessment-preview` (P05-UI-06, F-TCH-14), the assessment as a student would see it on
`/assessments/{id}/preview`, drawn from the Approved Ad Astra wireframe (`design/templates/wireframes/teacher-assessment-preview.html`:
the student workspace under a preview banner), inside the teacher shell (sidebar row **Assessments** active).
The `*.png` files are made by `npm run capture-targets -- teacher-assessment-preview`; `last-pass.json` records the latest `npm run pass`.
The HTML files were written by `node scripts/dump-specimen.mjs teacher-assessment-preview <states>` (s76) from the rendered specimen
(`Pages/Specimens/TeacherAssessmentPreviewDefault.razor`), then looked at against the template; edit the HTML.

| State | Shows |
|---|---|
| `default` | question 1 of 3 (Python): the banner, the top bar with title, instructions, mode, position and Previous (off) / Next, the statement (StatementRenderer's safe HTML), the starter code in Monaco (read-only), Run and Submit (off), two visible tests with their samples and rules, "2 hidden tests" |
| `last` | question 3 of 3 (Java): a long title cut with "…", a statement with a list, one visible test whose long input is cut at 28 characters, no hidden tests; Next is off |
| `empty` | an assessment with no questions: the banner, the top bar without position or buttons, the empty state with Exit preview |

Approved by the agent under auto-pilot (s76); the owner reviews (see `approved.json`).

## What differs from the template (decisions, s76)

- **No timer.** The template's "90:00" needs the time limit, which isn't stored until F07 (scheduling).
- **Run is off**, like Submit. Running code on the visible tests is the student workspace's job (P07, D-011); the banner says so in one
  sentence ("Run and Submit are off, and nothing here is saved or scored") instead of the template's "Nothing you run here…".
- **Previous / Next** in the top bar to move between questions (the template shows only "Question 1 of 3").
- **The instructions** sit under the title in the top bar, on one line, cut with "…" (the full text on hover).
- **The visible tests show their samples** (up to three input lines, "→" and the first output line) and their comparison rule, as a
  student is allowed to see them; the template's "Passed" badge is "Not run" everywhere, since nothing runs here.
- **Monaco is read-only** (nothing is saved in a preview, and nothing runs).
- **Fixed widths:** 20 rem statement, 27 rem editor, 18 rem tests (66 rem in all, as the question editor), 27 rem high.
