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
| `schedule` | (s80, F07) the draft's Classes and schedule tab: the time-zone hint, two classes ticked with opens / closes / time limit, one not ticked, Discard and Save schedule |
| `schedule-invalid` | (s80) the same tab after a refused schedule save: the page message, the tab marked, "The closing time must be after the opening time." under BSCS 1-B's Closes |
| `accommodations` | (s83, F08) the draft's Accommodations tab: the hint, the student picker with Add student, Ana Reyes with 30 extra minutes, Ben Santos "No longer in class" with an own window (locked), Discard and Save accommodations |
| `accommodations-invalid` | (s83) the same tab after a refused save, Ben only (so the card ends inside the window under the page message): the tab marked, "The closing time must be after the opening time." under his Own closing |

Approved by the agent under auto-pilot (s74); the owner reviews (see `approved.json`).

## What differs from the template (decisions, s74)

- **Tabs on the left.** Details (title, instructions, mode) and Submission rules (submissions allowed, penalty, feedback release) are two
  tabs of one card (`AppTabs`, s71), not two stacked cards: stacked, the rules card sat below the 1366x768 window the pass compares, so
  it was never checked. After a refused save the first tab with a message opens; a tab with a message carries an alert icon.
- **Questions in the side column** (the template README's own words), with adding from the teacher's own bank in the card footer.
- **The save bar is in the page header**, so Save is always in view without a sticky bar.
- **Only what the service stores is shown.** The wireframe's "Scoring" choice belongs to each question (its scoring mode), not to
  the assessment.
- **Classes and schedule (s80, F07)** is a third tab, laid out like the `assessment-settings-panel` wireframe (label, field, hint;
  actions bottom right): one block per class with a check box, and for a ticked class Opens / Closes (the browser's date-time field,
  in the PC's zone; the targets use UTC) and Time limit (min). It has its own Discard and Save schedule, because a published
  assessment's schedule still changes. The date-time field's calendar button is drawn by the browser (s53 accepted the same glyph).
  Every state now shows three tabs, so all eight were re-dumped in s80; `published` also has the new note wording.
- **Accommodations (s83, F08)** is a fourth tab, the same wireframe: an Add student row at the top (students of the classes the
  assessment is given to, not listed yet), then one block per student with Extra minutes, Own opening and Own closing (date-time,
  PC's zone) and a remove button; a student who left the class is badged "No longer in class" and locked. Own Discard and Save
  accommodations. Every state shows four tabs, so all ten were re-dumped in s83. Deviation: two calendar glyphs (cap 320).
- The publish dialog's "Go to question N" waits for the question editor (P05-UI-05).
- Fixed rem widths (37 rem form, 28 rem questions; table-layout fixed), every sentence one string (s56/s57 lessons).
- Times are shown in the PC's time zone; the specimen uses UTC so the pass is the same on every PC.
- **s76:** the page header gained **Preview** (P05-UI-06; off while there are unsaved changes, absent before the first save). `default`, `rules`, `publish` and `published` were re-dumped from the specimen, looked at and re-captured; `new` and `invalid` are unchanged. Pass No Mismatch 24/24.
