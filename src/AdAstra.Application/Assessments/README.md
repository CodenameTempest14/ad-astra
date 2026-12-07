# src/AdAstra.Application/Assessments

The teacher's assessment builder, service layer (Phase 5).

- `QuestionService.cs` — the question bank (F-TCH-03/04, P05-02): create, edit, reopen, list with filters, clone, delete. Every method starts with `Guard.RequireAsync`; only the owner edits or deletes; another teacher reads and clones a question only when it is shared and never sees its reference solution; audit rows carry the title only.
- `QuestionResults.cs` — the input, result, view and filter records and `QuestionRules` (size limits, the five language ids).
- `StatementRenderer.cs` — Markdown statement to safe HTML: raw HTML shown as text, only http/https/mailto links, no images (Markdig).
- `TestCaseService.cs` — the test cases of a question (F-TCH-07, P05-03): list, add, edit, delete, student view. Owner-only writes; a non-owner reads visible tests only; any change clears "ready"; audit rows carry no test content.
- `TestCaseResults.cs` — the input, result and view records, `TestCaseRules` (limits) and `TestCaseVisibility.ForStudent`, the one filter that keeps hidden tests away from a student (visible tests in a type with no hidden flag, hidden ones as a count). It takes bank tests and frozen (published) tests through the same private filter.
- `AssessmentService.cs` — a teacher's assessments, Draft to Published (P05-04, D-044): list, read, create, edit, delete a draft, add/remove questions (own bank questions only) with points, publish. Publish checks every question is ready and has tests, then in one transaction freezes a copy of each question and its tests and sets Published; after that every change answers NotDraft and the assessment is read from its frozen copy only.
- `AssessmentListViewModel.cs` / `AssessmentListText.cs` — the teacher's assessment list screen (P05-UI-03): the view model filters the
  service's list (title search, status) and runs the delete-a-draft dialog (refusals become notes); the words are one string each and use
  the invariant culture. `AssessmentSummary.Languages` (s73) gives each assessment's languages: live bank for a draft, frozen copy once published.
- `AssessmentEditorViewModel.cs` / `AssessmentEditorText.cs` — the assessment editor screen (P05-UI-04): create, save, reopen, edit and
- `QuestionEditorViewModel.cs` / `QuestionEditorText.cs` — the question editor screen (P05-UI-05): create, save, reopen, edit and discard a question; each refusal beside its field and the first tab with a message opens; another teacher's shared question read-only (the services leave out its reference solution and hidden tests); the test dialog (add, edit, delete, refusals beside their fields, typed question fields kept); the reference-solution check and the expected-output generator, off while there are unsaved changes (they run what is saved). The words are one string per sentence.
  publish. The view model holds the form (saved with Save draft; each refusal beside its field, and the first tab with a message opens),
  the question list (add from the teacher's own bank, points, remove: each its own service call at once, typed fields kept) and the publish
  dialog (the service's checks worked out on screen, plus unsaved changes; the service's own refusal shown in the dialog). Published =
  read-only. The words are one string each and use the invariant culture.
- `AssessmentPreview.cs` — `AssessmentPreview` / `PreviewQuestion`: the assessment as a student would see it (P05-05, F-TCH-14); built by `AssessmentService.PreviewAsync` through `TestCaseVisibility.ForStudent`, so hidden tests are only a count.
- `AssessmentResults.cs` — the input, result, view and summary records and `AssessmentRules` (limits).
- `ReferenceSolutionService.cs` — the reference-solution check and the expected-output generator (F-TCH-05/06, P05-F04/F05). Runs the owner's reference solution on every test through the one shared `ICodeExecutor` (`ConcurrencyLimitedExecutor`, D-036): the first test alone (a build failure is reported once), the rest at most 4 at a time. The check sets "ready" only when every test passed under its own comparison rule; a failure takes it away; an application error decides nothing. The generator fills empty (or all) expected outputs, all or nothing, and clears "ready". Both re-read the question and tests inside the write transaction and save nothing if they changed while the runs went on.
- `ReferenceSolutionResults.cs` — `ReferenceCheckResult` (per-test verdicts, compile output, a one-sentence summary), `GenerateResult`, `ReferenceSolutionError` and `ReferenceSolutionRules`.
