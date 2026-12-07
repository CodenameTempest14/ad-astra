# Phase 5 — Teacher Assessment Builder

**Objective:** Teachers create, configure, preview and publish assessments.
**Entry criteria:** Phase 4 signed off.
**Plan reference:** MASTER-PLAN.md §9.3, §9.4, §13 Phase 5.

## Opening
- [x] P05-OPEN-01 Phase 4 signed off; tag exists — `git tag -l phase-04-complete`; `git branch -r --contains f16c926` → origin/main (s63)
- [x] P05-OPEN-02 Phase Opening Report written — phase-reports/phase-05-teacher-builder/PHASE_OPENING.md (s63)
- [x] P05-OPEN-03 Phase brief written — documentation/context/phase-05-brief.md (s63)
- [x] P05-OPEN-04 Best-practice sources re-checked — Markdown safety and judge comparison checked on the web 2026-12-07; recorded in the Opening Report (s63); sanitizer library still to verify at P05-02
- [x] P05-OPEN-05 Repo-derived state table in the Opening Report — state table in the Opening Report (s63)
- [x] P05-OPEN-06 Missing templates captured or wireframed and Approved. (question-list-sidebar, test-case-table, comparison-policy-panel, assessment-settings-panel are already Approved in Phase 1, see design/TEMPLATE_REGISTRY.md.) Still needed, deferred by P01-CLOSE-01: `assessment-details-form`, `problem-statement-editor`, `starter-code-editor`, `publish-assessment-dialog` (built from form-controls, Monaco, modal-dialog). `teacher-assessment-preview` is covered by P05-UI-06. — evidence (s64): five authored wireframes (`design/templates/wireframes/`), captured OK 5/5, each image looked at; approved by the agent under auto-pilot (`approvedBy` in the manifest; owner reviews at session end); `npm run registry` → 84 elements. `teacher-assessment-preview` template is Approved; its Playwright pass stays P05-UI-06.

## Work items (test-first)
- [x] P05-01 Assessment + Question + TestCase entities and migrations — evidence (s65): migration `20261207054213_Assessments` adds 7 tables (Questions, TestCases, Assessments, AssessmentQuestions, AssessmentTestCases, AssessmentSections, Accommodations); 4 permissions (Teacher role); `AssessmentsMigrationTests` (previous-era database with rows kept, no DROP/rebuild in the script) and `AssessmentPermissionTests`; seen red first; mutations turned the permission test and the script-scan test red; `dotnet test` 1205/1205, build 0 warnings
- [x] P05-02 Create/edit/save/reopen services with validation messages — evidence (s66): `QuestionService` (create, edit, reopen, list with filters, clone, delete; every method starts with `Guard.RequireAsync`; owner-only writes; shared read; one message per bad field; "ready" cleared when language or solution changes); `StatementRenderer` (Markdig 1.6.0: raw HTML as text, http/https/mailto links only, no images); `QuestionServiceTests` (16) + `StatementRendererTests` (19) + 6 rows in the P04-21 refusal table; mutations (owner check, ready reset, shared read, HTML on, link scheme, images, advanced extensions) each turned tests red; `dotnet test` 1258/1258, build 0 warnings
- [x] P05-03 Visible/hidden test-case configuration enforced in services — evidence (s67): `TestCaseService` (list, add, edit, delete, student view; owner-only writes; non-owner reads visible tests only; weight, tolerance and size rules; any change clears "ready"; audit without content) and `TestCaseVisibility.ForStudent` (visible tests in a type with no hidden flag, hidden ones as a count); `TestCaseServiceTests` (12, acceptance 21 first) + 5 rows in the P04-21 refusal table; nine mutations each turned tests red (student filter: 2 red, in both places); `dotnet test` 1285/1285, build 0 warnings. Service only: no screen yet
- [x] P05-04 Draft → published states — evidence (s68): `AssessmentService` (list, read, create, edit, delete a draft, add/remove own bank questions with points, publish; every method starts with `Guard.RequireAsync`; owner only; after publish every change and a second publish answer NotDraft); publish checks each question is ready and has tests, then in ONE transaction freezes each question (`Frozen*`) and its tests (`AssessmentTestCases`) and sets Published (D-044); a published assessment is read from its frozen copy only; `TestCaseVisibility.ForStudent` takes frozen tests through the same filter. `AssessmentServiceTests` (17, the D-044 test first: bank edits after publish never reach the assessment; a planted trigger proves a failed publish leaves the draft untouched) + 9 rows in the P04-21 refusal table; ten mutations each turned tests red. s68 finding fixed: decimal CHECKs compared text (5 % penalty refused, weight 0 let in): now `CAST(… AS REAL)` inside the unreleased Assessments migration, 13 CHECK cases seen red first. `dotnet test` 1342/1342, build 0 warnings. Service only: no screen yet
- [x] P05-05 Student-view preview uses the same filtering as the real student path — evidence (s70): `AssessmentService.PreviewAsync` returns the assessment as a student would see it (statement as safe HTML, starter code, visible tests in full, hidden tests as a count only; no reference solution); tests go through the one student filter `TestCaseVisibility.ForStudent` (draft: live bank, published: frozen copy, D-044); owner only (NotFound otherwise). `AssessmentPreviewTests` 7 (hidden text and the reference solution appear nowhere in the preview; the preview equals the filter's own output; draft follows the bank, published ignores later bank edits; raw HTML shown as text in both paths; foreign/missing = null; order) + 1 row in the P04-21 refusal table; 5 mutations each turned tests red (2 survived at first, frozen statement and starter code, closed with asserts); `dotnet test` 1376/1376, build 0 warnings. Service only: no screen yet (P05-UI-06)
- [ ] P05-06 Monaco integrated for starter code (offline bundle)

## UI pages (one at a time — UI-GATE)
- [ ] P05-UI-01 `tabs`, `segmented-control`, `number-input` components — Playwright pass no Mismatch
- [ ] P05-UI-02 `teacher-dashboard` — Playwright pass no Mismatch
- [ ] P05-UI-03 `teacher-assessment-list` (incl. empty state) — Playwright pass no Mismatch
- [ ] P05-UI-04 `teacher-assessment-editor` (incl. validation errors) — Playwright pass no Mismatch
- [ ] P05-UI-05 `teacher-question-editor` (statement, starter code, test cases, scoring tabs) — Playwright pass no Mismatch
- [ ] P05-UI-06 `teacher-assessment-preview` — template Approved first, then Playwright pass no Mismatch
- [ ] P05-UI-07 `teacher-question-bank` (F-TCH-03: personal and shared, tags, difficulty, language, clone) — template Approved; added s63 by owner decision; Playwright pass no Mismatch

## Acceptance
- [ ] P05-20 Teacher can create, save, reopen, edit and preview an assessment
- [ ] P05-21 Hidden-test visibility enforced by the service layer (test proves it)
- [ ] P05-22 Invalid configurations produce useful messages

## Approved features to build (documentation/specs/FEATURES.md, approved 2026-10-29)
- [ ] P05-F01 F-TCH-01 Teacher dashboard — acceptance test written first
- [ ] P05-F02 F-TCH-03 Question bank — acceptance test written first
- [ ] P05-F03 F-TCH-04 Coding questions (stdin/stdout) with statement (markdown), starter… — acceptance test written first
- [x] P05-F04 F-TCH-05 Reference solution check — acceptance test written first — evidence (s69): `ReferenceSolutionService.CheckAsync` runs the owner's reference solution on every test through the one shared `ICodeExecutor` (`ConcurrencyLimitedExecutor` registered once in `App.xaml.cs`, D-036; toolchain detection started at start-up, s21 carry); ready only when every test passed under its own rule, a failure takes it away, an application error decides nothing, an edit during the runs is never marked ready (re-read inside the write transaction). Acceptance test first (`A_broken_test_case_keeps_the_question_unpublishable_until_it_is_fixed`: publish refused, then allowed after the fix); `ReferenceSolutionServiceTests` 16 + `ReferenceSolutionPythonTests` (real Python engine) + 2 rows in the P04-21 refusal table; 16/16 seen red against a stub first; 14 mutations each turned tests red (one survivor, M12, closed with a new test); real app started on a scratch data folder logged all five toolchains found at start-up; `dotnet test` 1366/1366, build 0 warnings. Service only: no screen yet
- [x] P05-F05 F-TCH-06 Expected-output generator — acceptance test written first — evidence (s69): `ReferenceSolutionService.GenerateExpectedOutputsAsync` fills empty expected outputs (or all, with overwrite) from what the reference solution prints; all or nothing; length cap 100,000; clears "ready" so the check must run; saves nothing if the question changed meanwhile; audit without content. Tests in `ReferenceSolutionServiceTests` (4) and the real-Python test (generate → check passes → wrong solution caught); mutations M6, M7, M10, M11 red. Service only: no screen yet
- [ ] P05-F06 F-TCH-08 Assessment modes — acceptance test written first
- [ ] P05-F07 F-TCH-09 Scheduling — acceptance test written first
- [ ] P05-F08 F-TCH-10 Per-student accommodations — acceptance test written first
- [ ] P05-F09 F-TCH-11 Attempt limits and penalty regime (e — acceptance test written first
- [ ] P05-F10 F-TCH-13 Feedback release control — acceptance test written first
- [x] P05-F11 F-TCH-14 Preview as student — acceptance test written first — evidence (s70): `AssessmentService.PreviewAsync` returns the assessment as a student would see it (statement as safe HTML, starter code, visible tests in full, hidden tests as a count only; no reference solution); tests go through the one student filter `TestCaseVisibility.ForStudent` (draft: live bank, published: frozen copy, D-044); owner only (NotFound otherwise). `AssessmentPreviewTests` 7 (hidden text and the reference solution appear nowhere in the preview; the preview equals the filter's own output; draft follows the bank, published ignores later bank edits; raw HTML shown as text in both paths; foreign/missing = null; order) + 1 row in the P04-21 refusal table; 5 mutations each turned tests red (2 survived at first, frozen statement and starter code, closed with asserts); `dotnet test` 1376/1376, build 0 warnings. Service only: no screen yet (P05-UI-06)
- [ ] P05-F12 F-ADM-12 (carried from P04-F05b) Default assessment policies in system settings — acceptance test written first; P05 first decides which policies exist (attempt limits, penalty regime, feedback release, modes); the settings group is added to the existing `SystemSettingsService` and Settings page (Guard, audit, UI-GATE for any new section)

## Closing
- [ ] P05-CLOSE-01 Full Playwright regression, no Mismatch; baselines approved
- [ ] P05-CLOSE-02 `dotnet test` output in Closing Report
- [ ] P05-CLOSE-03 `/code-review` + `/security-review` (hidden tests) on the phase diff
- [ ] P05-CLOSE-04 Docs updated
- [ ] P05-CLOSE-05 Phase Closing Report + phase-report output + end-of-session question
- [ ] P05-CLOSE-06 Owner sign-off; merge + tag `phase-05-complete`
