# Phase 05 — Teacher Assessment Builder — Opening Report — 2026-12-07

- **Objective:** teachers create, configure, preview and publish assessments (MASTER-PLAN §13 Phase 5).
- **Entry criteria check:** Phase 4 signed off — **met**: tag `phase-04-complete` exists locally and on `origin` (on `f16c926`), PR #9 is in `origin/main` (`git branch -r --contains f16c926` → `origin/main`), P04-CLOSE-06 ticked, owner sign-off 2026-12-07.
- **Repo-derived state table** (from `node tools/phase-report.mjs` and the repo, 2026-12-07, s63):

| Checklist section | Done | State |
|---|---|---|
| Opening (6) | 5 after this report | OPEN-06 waits for the owner's approval of five templates |
| Work items (P05-01..06) | 0 / 6 | not started |
| UI pages (P05-UI-01..06, UI-07 added) | 0 / 7 | not started |
| Acceptance (P05-20..22) | 0 / 3 | not started |
| Approved features (F01..F12) | 0 / 12 | not started |
| Closing (6) | 0 / 6 | not started |

  What already exists in the repo for this phase:
  - `AdAstra.Domain`: `Accounts.cs`, `AcademicStructure.cs`, `SystemRecords.cs`. No assessment entities.
  - `Authorization.cs`: the Teacher role has only `ChangeOwnPassword` and `ViewOwnClasses`; a comment says assessment permissions arrive with this phase.
  - `AdAstra.Application/Execution`: `ConcurrencyLimitedExecutor`, `ExecutionContract` (`ICodeExecutor`, `ComparisonPolicy`, `OutputComparer`, `ScoreCalculator`). No DI registration of the executor yet (carry from s21).
  - `MonacoEditor.razor` bundled offline, shown on `/dev/editor` only.
  - `MyClassesService` (D-040): the service half; its screen belongs to `teacher-dashboard`.
  - No UI-GATE target exists for any P5 element.
- **Approved plan:** [PHASE_PLAN.md](PHASE_PLAN.md) (owner, plan mode, s63). Owner decision: D-044 (freeze at publish; attempt limit with flat % penalty). Question bank screen added as P05-UI-07.
- **UI inventory for this phase:** pages `teacher-dashboard`, `teacher-assessment-list`, `teacher-assessment-editor`, `teacher-question-editor`, `teacher-question-bank`, `teacher-assessment-preview`; components `tabs`, `segmented-control`, `number-input`; sections `question-list-sidebar`, `test-case-table`, `comparison-policy-panel`, `assessment-settings-panel`, plus `assessment-details-form`, `problem-statement-editor`, `starter-code-editor`, `publish-assessment-dialog`. Registry: all Approved except the last four sections and the preview page (not in the registry yet). Page order for UI-GATE: components UI-01, then dashboard, list, assessment editor, question editor, question bank, preview.
- **Context brief:** `documentation/context/phase-05-brief.md`.
- **Best-practice re-check (P05-OPEN-04):** done from the web on 2026-12-07 (s63), before any code.
  - **Markdown statements (West Wind, "Markdown and Cross-Site Scripting"; CommonMark forum):** treat Markdown from users as raw HTML; Markdig's `DisableHtml()` turns raw HTML off, and a sanitizer with a strict allow-list on the output is the second layer. → the statement is rendered with raw HTML disabled and the output sanitized; no `MarkupString` on unchecked text. The search gave no Blazor-specific or HtmlSanitizer source, so the library choice (Markdig, an HTML sanitizer) is **not yet verified** and is decided when P05-02 is built, with a test that a `<script>` in a statement is not rendered.
  - **Judge comparison (Eolymp checker docs; testlib-derived checkers; DOMjudge):** judges offer line-by-line comparison that ignores trailing whitespace and final blank lines, token comparison that ignores all whitespace, numeric comparison with a tolerance, and sometimes a "presentation error" verdict for whitespace-only differences. → our three policies (exact, ignore trailing whitespace, numeric tolerance) match common practice; the teacher sees the policy clearly (MASTER-PLAN §9.3). No change to the plan. Third-party summaries only; no official Codeforces text was found.
  - Not re-checked: Monaco offline (already bundled and working in P2/P3).
- **Risks and assumptions:**
  - Hidden tests on a single PC are not a strong boundary (MASTER-PLAN §9.4); no claim of protection until D-035 (P6).
  - P5 is large (39 items, now 40 with UI-07, 7 screens): about 12 sessions.
  - Freeze-at-publish needs copy columns on `AssessmentQuestions`; the migration must keep earlier data (test with rows).
  - Markdown sanitizer library is unverified (see above).
- **Owner decisions needed before starting:** (1) approve the five templates still missing (P05-OPEN-06): `assessment-details-form`, `problem-statement-editor`, `starter-code-editor`, `publish-assessment-dialog`, `teacher-assessment-preview`; (2) confirm P05-UI-07 was added.
- **Owner approval to start:** plan approved 2026-12-07 (plan mode, s63); templates pending.
