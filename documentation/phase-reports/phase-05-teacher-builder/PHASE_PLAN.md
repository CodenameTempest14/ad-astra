# Phase 5 plan — Teacher Assessment Builder

_Approved by the owner in plan mode, s63 (2026-12-07). Decisions 1 and 2 are recorded as D-044 (D-012 covers partial credit only; the penalty needed its own entry)._

## Context
P4 is signed off and tagged (`phase-04-complete`). P5 lets a teacher create, configure, preview and publish assessments. Entry criteria are met. Scope comes from `documentation/phases/phase-05-teacher-builder.md` (OPEN, 01–06, UI-01–06, acceptance 20–22, F01–F12, CLOSE) and MASTER-PLAN §9.3/§9.4/§13. Mode: step-by-step, owner only. No new features: everything below is already approved in FEATURES.md (F-TCH-12 randomisation stays held).

## Owner decisions (asked in plan mode)
1. **Freeze at publish:** publishing stores a copy of each question and its tests (settles the open point in DATABASE.md §2.2).
2. **Penalty (settles D-012):** max attempts (or unlimited) plus an optional flat % off per submission after the first, floor 0. No other penalty types in V1.
3. **Question bank:** add UI item `P05-UI-07 teacher-question-bank` (template already Approved) to the checklist.

## Agent design choices (for the owner's review at the end)
1. Permissions added to `Authorization.cs` (Teacher role): `ManageQuestions`, `ManageAssessments`, `PublishAssessment`, `ViewQuestionBank`. Every service method starts with `Guard.Require`.
2. Entities per DATABASE.md §2.2: `Questions`, `TestCases` (input, expected, hidden flag, `ComparisonPolicy`, weight), `Assessments` (mode, status Draft/Published/Closed), `AssessmentQuestions` (order, points, frozen copy columns), `AssessmentSections` (window, time limit), `Accommodations`. `long` ids, `…Utc` times; FK to `Sections` is RESTRICT. Migrations tested with a previous-era database holding rows (the `AccountsMigrationTests` pattern; no `DROP TABLE`/`ef_temp_`).
3. **One student-view projection** in the service layer; the preview (P05-05) and later the real student path both use it, so hidden tests are filtered in one place. Hidden inputs/outputs never go into audit rows, events or logs.
4. Reference-solution check and expected-output generator reuse `ICodeExecutor` (via the shared `ConcurrencyLimitedExecutor`, D-036), `OutputComparer`, `ComparisonPolicy`, `ScoreCalculator`. A question is not "ready" until the reference solution passes every test; publishing requires every question ready.
5. Monaco is already bundled offline (`MonacoEditor.razor`); P05-06 wires it into `starter-code-editor`.
6. P05-F12 (default policies): P5 defines the set (attempt limit, penalty %, feedback release, mode) and adds a group to `SystemSettingsService` and the Settings page.
7. Wording: no claim that hidden tests are protected until D-035 (low-privilege account) is done in P6; SECURITY.md updated accordingly.

## Templates (P05-OPEN-06)
Approved already: `teacher-dashboard`, `teacher-assessment-list`, `teacher-assessment-editor`, `teacher-question-editor`, `teacher-question-bank`, `question-list-sidebar`, `test-case-table`, `comparison-policy-panel`, `assessment-settings-panel`, `tabs`, `segmented-control`, `number-input`.
Still to capture/wireframe and approve (owner approves each, step-by-step): `assessment-details-form`, `problem-statement-editor`, `starter-code-editor`, `publish-assessment-dialog`, `teacher-assessment-preview`. No P5 targets exist yet; each is drawn when its screen is built.

## Order of work (about 12 sessions, one unverified change at a time)
1. Opening: Opening Report, brief, repo-derived state table, sources re-check; add UI-07 and any new items to the checklist; present templates still needed. **Owner approves the five missing templates.**
2. Permissions + entities + migration + migration tests (P05-01).
3. Question service: create/edit/save/reopen, validation messages, bank rules (F-TCH-03/04, P05-02) — acceptance test first.
4. Test cases: visible/hidden enforced in the service, comparison policy, weights (P05-03, F-TCH-07 surface, acceptance 21).
5. Reference-solution check + expected-output generator (F-TCH-05/06).
6. Assessment service: modes, scheduling, sections, accommodations, attempt limits/penalty, feedback release (F-TCH-08..11, 13).
7. Draft → published with freeze-copy, publish validation (P05-04).
8. Student-view projection + preview service (P05-05, F-TCH-14).
9. UI-01 components (`tabs`, `segmented-control`, `number-input`), then UI-02 dashboard, UI-03 list — each through Playwright, no Mismatch before the next.
10. UI-04 assessment editor, UI-05 question editor (Monaco, P05-06), UI-07 question bank, UI-06 preview.
11. P05-F12 default policies in Settings (service + UI-GATE for the new section).
12. Closing: full Playwright regression (4 themes), `dotnet test` log, `/code-review` and `/security-review` on the hidden-test paths, docs, Phase Closing Report, owner sign-off, PR for Shem's review, tag `phase-05-complete`.

## Critical files
- `src/AdAstra.Application/Accounts/Authorization.cs` (new permissions)
- New `src/AdAstra.Application/Assessments/` (services, projection), `src/AdAstra.Domain` entities, `src/AdAstra.Infrastructure` mapping + migration
- Reuse: `src/AdAstra.Application/Execution/` (`ICodeExecutor`, `OutputComparer`, `ComparisonPolicy`, `ScoreCalculator`), `MonacoEditor.razor`, `SystemSettingsService`, `MyClassesService`
- UI pattern to copy: `Pages/AcademicStructure.razor`, `Components/Academic/*`, view-model + specimen page
- Docs: phase-05 checklist, FEATURES.md, DATABASE.md §2.2, DECISIONS (D-012), SECURITY.md

## Verification
- Per slice: test written first and seen red; mutation checks that turn the acceptance tests red; `dotnet build AdAstra.slnx` (warnings are errors); `dotnet test --solution AdAstra.slnx`.
- Hidden-test test: a student-view call never returns hidden input or expected output (acceptance 21).
- Real window: new `app-assessments` script (seeded teacher, create → save → reopen → edit → preview → publish) plus `app-smoke`, `app-contrast`.
- UI-GATE: `npm run pass` per element, every state, 4 themes, no Mismatch; `npm run theme-check`.
- Close: regression 100%, Phase Progress table, continuation prompt.

## Risks / carry
- Hidden tests on a single PC are not a strong boundary (MASTER-PLAN §9.4); no sandbox claims.
- Each sidebar row added means re-passing every page that shows the sidebar (lessons s51/s57).
- Fixed widths only, one-string sentences (lessons s56/s57).
- Stop at a clean point and ask to refresh if a session runs long.
