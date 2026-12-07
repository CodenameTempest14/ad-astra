# src/AdAstra.Application/Assessments

The teacher's assessment builder, service layer (Phase 5).

- `QuestionService.cs` — the question bank (F-TCH-03/04, P05-02): create, edit, reopen, list with filters, clone, delete. Every method starts with `Guard.RequireAsync`; only the owner edits or deletes; another teacher reads and clones a question only when it is shared and never sees its reference solution; audit rows carry the title only.
- `QuestionResults.cs` — the input, result, view and filter records and `QuestionRules` (size limits, the five language ids).
- `StatementRenderer.cs` — Markdown statement to safe HTML: raw HTML shown as text, only http/https/mailto links, no images (Markdig).
- `TestCaseService.cs` — the test cases of a question (F-TCH-07, P05-03): list, add, edit, delete, student view. Owner-only writes; a non-owner reads visible tests only; any change clears "ready"; audit rows carry no test content.
- `TestCaseResults.cs` — the input, result and view records, `TestCaseRules` (limits) and `TestCaseVisibility.ForStudent`, the one filter that keeps hidden tests away from a student (visible tests in a type with no hidden flag, hidden ones as a count). It takes bank tests and frozen (published) tests through the same private filter.
- `AssessmentService.cs` — a teacher's assessments, Draft to Published (P05-04, D-044): list, read, create, edit, delete a draft, add/remove questions (own bank questions only) with points, publish. Publish checks every question is ready and has tests, then in one transaction freezes a copy of each question and its tests and sets Published; after that every change answers NotDraft and the assessment is read from its frozen copy only.
- `AssessmentResults.cs` — the input, result, view and summary records and `AssessmentRules` (limits).
