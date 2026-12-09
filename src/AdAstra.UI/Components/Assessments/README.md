# Assessment components

Parts of the `teacher-assessment-list` screen (P05-UI-03) and the `teacher-assessment-editor` screen (P05-UI-04). Each shows what it
is given; the rules live in `AdAstra.Application.Assessments` (`AssessmentService` decides; `AssessmentListViewModel` and
`AssessmentEditorViewModel` hold each screen's state; `AssessmentListText` and `AssessmentEditorText` hold the words; all tested
without a browser).

- `AssessmentListView.razor` — the page body: a note, then the filter bar and the table, or an empty state ("No assessments yet"
  with the New assessment action; "No assessments match" while filters hide every row). Used by `Pages/Assessments.razor` (real data)
  and the `teacher-assessment-list` specimen (fixed data).
- `AssessmentFilterBar.razor` — search by title, a status filter and the count, laid out like the approved `account-filter-bar`.
- `AssessmentListTable.razor` — one row per assessment: title and mode, languages, status badge, questions, points, last edit, then
  Open and (drafts only) a "More actions" menu with Delete. Fixed rem columns with `table-layout: fixed`, the actions column taking the
  rest (s56/s72 lessons). No Attempts column until P07 brings submissions.
- `DeleteAssessmentDialog.razor` — asks before a draft is deleted, names it, says the questions stay in the bank; a refusal shows inside.
- `AssessmentEditorView.razor` — the editor's page body (P05-UI-04): a note, the published note, then one card with two tabs (Details:
  title, instructions, mode; Submission rules: submissions allowed, penalty, feedback release) and the questions card (list with points
  boxes and remove, "Add from your bank" in the footer; read-only once published). A tab with a message carries an alert icon. Fixed rem
  widths (37 + 28 rem). Used by `Pages/AssessmentEditor.razor` (real data) and the `teacher-assessment-editor` specimen (fixed data).
- `AssessmentScheduleTab.razor` — the editor's third tab, Classes and schedule (P05-F07, s80; `assessment-settings-panel` wireframe): one block per class the teacher may give the assessment to (check box with the class's name), and for a ticked class Opens / Closes (the browser's date-time field, local time) and Time limit (min); its own Discard and Save schedule, because a published assessment's schedule still changes. An archived-term class is shown locked; a closed assessment shows everything off. Messages sit beside their class.
- `AssessmentEditorActions.razor` — the editor's page-header actions: Back, Discard changes, Save draft, Preview, Publish… (Back and Preview once published). Preview (s76) is off while there are unsaved changes: the preview shows what is saved.
- `AssessmentPreviewView.razor` — the preview's body (P05-UI-06): the preview banner with Exit preview, a top bar (title, instructions on one line, mode, "Question N of M", Previous / Next), then three fixed-width cards (20 / 27 / 18 rem): the statement (the service's safe HTML), the starter code in a read-only Monaco with Run and Submit off, and the tests (visible tests with their samples and rule, hidden tests only as a count). An assessment with no questions shows an empty state. Used by `Pages/AssessmentPreview.razor` (real data) and the `teacher-assessment-preview` specimen (fixed data).
- `PublishAssessmentDialog.razor` — "Publish assessment?" or "Cannot publish yet": one line per check (check or cross, words carry it),
  the frozen-copy note, and the service's own refusal in a danger alert while the dialog stays open.
