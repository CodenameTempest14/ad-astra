# Target: teacher-assessment-editor

Page template `teacher-assessment-editor` (P05-UI-04), creating and editing an assessment on `/assessments/new` and `/assessments/{id}`,
drawn from the Approved Tabler form layout (grouped cards in columns) and the authored `assessment-details-form`,
`assessment-settings-panel` and `publish-assessment-dialog` wireframes, inside the teacher shell (sidebar row **Assessments** active).
The `*.png` files are made by `npm run capture-targets -- teacher-assessment-editor`; `last-pass.json` records the latest `npm run pass`.
The HTML files were written by `node scripts/dump-specimen.mjs teacher-assessment-editor <states>` (s74) from the rendered specimen
(`Pages/Specimens/TeacherAssessmentEditorDefault.razor`), then looked at against the templates; edit the HTML.

| State | Shows |
|---|---|
| `new` | an empty new assessment: Details tab, Save draft, the questions card saying "Save the draft first" |
| `default` | a draft with three questions (the second "Not ready"), points boxes, remove buttons, and "Add from your bank" |
| `invalid` | a new assessment saved with no title and a penalty on one submission: the page message, the title message, both tabs marked |
| `rules` | the draft's Submission rules tab after its penalty was refused: submissions, penalty (with the message), feedback release |
| `publish` | the publish dialog over the draft: "Cannot publish yet", question 2 not ready, the settings line, Publish off |
| `published` | read-only: the published note, the Published badge, fields off, points as numbers, Back only |

Approved by the agent under auto-pilot (s74); the owner reviews (see `approved.json`).

## What differs from the template (decisions, s74)

- **Tabs on the left.** Details (title, instructions, mode) and Submission rules (submissions allowed, penalty, feedback release) are two
  tabs of one card (`AppTabs`, s71), not two stacked cards: stacked, the rules card sat below the 1366x768 window the pass compares, so
  it was never checked. After a refused save the first tab with a message opens; a tab with a message carries an alert icon.
- **Questions in the side column** (the template README's own words), with adding from the teacher's own bank in the card footer.
- **The save bar is in the page header**, so Save is always in view without a sticky bar.
- **Only what the service stores is shown.** Opening/closing times, sections and the time limit come with scheduling (F07); the
  wireframe's "Scoring" choice belongs to each question (its scoring mode), not to the assessment.
- The publish dialog's "Go to question N" waits for the question editor (P05-UI-05).
- Fixed rem widths (37 rem form, 28 rem questions; table-layout fixed), every sentence one string (s56/s57 lessons).
- Times are shown in the PC's time zone; the specimen uses UTC so the pass is the same on every PC.
- **s76:** the page header gained **Preview** (P05-UI-06; off while there are unsaved changes, absent before the first save). `default`, `rules`, `publish` and `published` were re-dumped from the specimen, looked at and re-captured; `new` and `invalid` are unchanged. Pass No Mismatch 24/24.
