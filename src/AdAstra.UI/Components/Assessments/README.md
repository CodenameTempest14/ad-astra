# Assessment components

Parts of the `teacher-assessment-list` screen (P05-UI-03). Each shows what it is given; the rules live in
`AdAstra.Application.Assessments` (`AssessmentService` decides, `AssessmentListViewModel` filters and runs the dialog,
`AssessmentListText` holds the words, all tested without a browser).

- `AssessmentListView.razor` — the page body: a note, then the filter bar and the table, or an empty state ("No assessments yet"
  with the New assessment action; "No assessments match" while filters hide every row). Used by `Pages/Assessments.razor` (real data)
  and the `teacher-assessment-list` specimen (fixed data).
- `AssessmentFilterBar.razor` — search by title, a status filter and the count, laid out like the approved `account-filter-bar`.
- `AssessmentListTable.razor` — one row per assessment: title and mode, languages, status badge, questions, points, last edit, then
  Open and (drafts only) a "More actions" menu with Delete. Fixed rem columns with `table-layout: fixed`, the actions column taking the
  rest (s56/s72 lessons). No Attempts column until P07 brings submissions.
- `DeleteAssessmentDialog.razor` — asks before a draft is deleted, names it, says the questions stay in the bank; a refusal shows inside.
