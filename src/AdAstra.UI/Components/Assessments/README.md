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
- `AssessmentEditorActions.razor` — the editor's page-header actions: Back, Discard changes, Save draft, Publish… (Back only once published).
- `PublishAssessmentDialog.razor` — "Publish assessment?" or "Cannot publish yet": one line per check (check or cross, words carry it),
  the frozen-copy note, and the service's own refusal in a danger alert while the dialog stays open.
