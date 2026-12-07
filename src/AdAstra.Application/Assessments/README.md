# src/AdAstra.Application/Assessments

The teacher's assessment builder, service layer (Phase 5).

- `QuestionService.cs` — the question bank (F-TCH-03/04, P05-02): create, edit, reopen, list with filters, clone, delete. Every method starts with `Guard.RequireAsync`; only the owner edits or deletes; another teacher reads and clones a question only when it is shared and never sees its reference solution; audit rows carry the title only.
- `QuestionResults.cs` — the input, result, view and filter records and `QuestionRules` (size limits, the five language ids).
- `StatementRenderer.cs` — Markdown statement to safe HTML: raw HTML shown as text, only http/https/mailto links, no images (Markdig).
