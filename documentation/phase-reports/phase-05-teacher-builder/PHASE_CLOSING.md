# Phase 05 — Teacher Assessment Builder — Closing Report — 2026-12-09 (written s87; **signed off by the owner 2026-12-09**, s87; merged into `main` by PR #11 as `364a17a`, tag `phase-05-complete`)

[P05 · Teacher Assessment Builder · 40/41 done · 0 blocked · templates 84/84 · unverified 0]

Written for: the owner, who reviews and signs off the phase, and Shem, who reviews the pull request.

- **What was built (s63–s87):** a teacher can build, configure, preview and publish coding assessments.
  - **Data:** migrations `Assessments` (s65: questions, test cases, assessments, their questions, frozen copies, class windows, accommodations) and `AssessmentRunLimit` (s81).
  - **Question bank** (F-TCH-03/04): personal and shared questions with a Markdown statement, starter code, a reference solution, tags, difficulty and language; visible and hidden tests, each with its comparison rule and weight; clone and delete (`QuestionService`, `TestCaseService`, `StatementRenderer`).
  - **Reference solution check and expected-output generator** (F-TCH-05/06, `ReferenceSolutionService`, through the P3 engine).
  - **Assessments** (`AssessmentService`, D-044): drafts, own bank questions with points, publish (every question ready and tested, then a frozen copy), the student-view preview (F-TCH-14), modes that only *suggest* rules (F-TCH-08, owner s80), submission limit + percentage penalty and feedback release (F-TCH-11/13, rules in `SubmissionRules` / `FeedbackRules`), run limit per question (F-TCH-11b, owner s81), classes with windows and time limits (F-TCH-09), per-student accommodations (F-TCH-10, `AccommodationRules`), default rules per mode in System settings (F-ADM-12).
  - **Screens** (each one passed the UI-GATE in 4 themes): `tabs` / `segmented-control` / `number-input`, `teacher-dashboard` (F-TCH-01), `teacher-assessment-list`, `teacher-assessment-editor` (4 tabs: Details, Submission rules, Classes and schedule, Accommodations), `teacher-question-editor` (Monaco two-way, P05-06), `teacher-assessment-preview`, `teacher-question-bank`, and the assessment-defaults group of `admin-system-settings`.
- **Acceptance criteria:** every work item, UI page, acceptance item and feature line is ticked with its evidence in the [phase checklist](../../phases/phase-05-teacher-builder.md): OPEN-01…06, 01…06, UI-01…07, 20…22, F01…F13, CLOSE-01. CLOSE-02…05 are met by this report and the s87 session (ticked with it). **CLOSE-06 is the owner's sign-off, not done.** F02 / F03 were ticked retrospectively in s84: their acceptance tests exist, but that they came *first* is not provable for F03 (owner confirmed s86).
- **Full Playwright regression pass (CLOSE-01): DONE (s86).** All **35 elements with targets, every state, 4 themes, through the real app: 35 of 35 "No Mismatch"** ([log](2026-12-09_s86_REGRESSION_PASS.log)). One false alarm on the first run (`admin-academic-structure/people`: the mouse pointer rested over the real window and painted a hover colour), clean when re-run alone. In s87 `teacher-dashboard` gained a third state (`student`) and was passed again: **12/12 Match** (`design/captures/phase-02/2026-12-09_s87/teacher-dashboard/PASS_REPORT.md`). Also run in s87: `app-smoke` (plain, so the local-time checks run) **54 PASS**; `app-contrast` **240 theme x state combinations, 0 failures**.
- **Test suite (CLOSE-02):** `dotnet build AdAstra.slnx` 0 warnings; `dotnet test --solution AdAstra.slnx` (s87, after the code-review fixes): **1846 run, 1846 passed, 0 failed, 0 skipped** (unit 24 s, integration 1 min 55 s; [full output](2026-12-09_s87_DOTNET_TEST.log)). Phase 4 closed at 1194: P5 added 652 tests. The P3 load test that can fail in full runs passed this time. Many P5 rules were also checked by mutation (a deliberate break that must turn a test red, restore proven), recorded per session.
- **Reviews (CLOSE-03):** on the whole phase diff `f16c926..HEAD` (s86), not only the last merge.
  - `/security-review` (with the hidden-test paths): **one real hole, fixed in s86**: Markdown autolinks (`<javascript:...>`) became live links in statements shown through `MarkupString` (another teacher's shared question, the preview, later students). `StatementRenderer` now filters `AutolinkInline` like `LinkInline`; 5 test cases red against the old code. **Filtered:** a clone of a shared question copies its reference solution and hidden tests: owner decision s66 #3, now stated in `QuestionService`'s summary (s87).
  - `/code-review medium` (s86): 8 findings. Fixed in s87, each test first (red for the reviewed reason, then green; 4 mutations red):

  | # | Finding | Outcome |
  |---|---|---|
  | 1 | A student who signs in lands on `/` and meets the red "not allowed" notice | **Fixed s87:** neutral `StudentPlaceholder` (owner approved s86); the service still refuses; new `student` state passed; real-window sign-in check in app-smoke |
  | 2 | Dashboard shows an archived-term class's window as Running for ever | **Fixed s87:** windows filtered to active terms like the classes |
  | 3 | Schedule save refused (NotFound) after the administrator moves a given class to another teacher | **Fixed s87:** the row may come back unchanged; changing it is refused beside the class ("You no longer teach this class…") |
  | 4 | A stored time with seconds blocks every schedule save of an archived class (the editor shows minutes) | **Fixed s87:** "unchanged" compares to the minute and the kept row keeps its exact stored times; the same for a leaver's accommodation |
  | 5 | Settings: name / length mistakes returned before the defaults are checked (two rounds of messages) | Carried to P08 (no wrong data; the screen already limits the length) |
  | 6 | Settings: "5.0" for a saved 5 counts as unsaved | Carried to P08 (cosmetic) |
  | 7 | Question editor: `Tests.First` after a refresh that failed (question deleted meanwhile) throws; tolerance cast overflow | Carried to P08 (needs a delete in another window within milliseconds; the overflow cannot happen, the service limits tolerances) |
  | 8 | Clone copies the solution (same as the security finding) | Filtered: owner decision s66 #3 |
- **Documentation updated:** `DATABASE.md` (the P5 tables and their service rules, s65–s87), `SECURITY.md` (new §11: teacher-written statements and the autolink rule, hidden tests, clones), `DECISIONS.md` (D-044), `FEATURES.md` (F-TCH-11b added s81), the phase checklist, the module READMEs (`Assessments`, `Dashboard`, `Components/*`), the target READMEs and every session's Close Report.
- **Templates:** every P5 UI element is Approved and passed (registry 84/84). The targets are **agent-approved** under auto-pilot (`approvedBy` in `design/targets/approved.json`); the owner confirmed every session's decisions, the targets included, up to s86 (last ones at the start of s87); only the new `teacher-dashboard` `student` state (s87) waits.
- **Known limitations and technical debt:**
  - **Nothing in P5 has a student caller yet.** `TestCaseVisibility.ForStudent`, `SubmissionRules`, `FeedbackRules`, `AccommodationRules.Effective` and the run limit are pure rules or service results that P07 must call (see Carried).
  - A student-only account still sees the teacher sidebar rows (since P4; students get their own app in P07, D-008). The pages refuse them in the services.
  - The question editor's Check solution and Fill expected outputs were never run in the real window (visual-test mode finds no toolchains); they are proven by view-model tests and a real-Python service test.
  - The P3 load test (`Output_floods_end_at_the_cap…`) can fail in a full run and passes alone (pre-existing since s58).
  - No Content-Security-Policy in `index.html` (a second layer behind `StatementRenderer`; needs its own check of Monaco and Blazor).
  - Code-review nits 5–7 above.
- **Carried into the next phases:** **P07 must** call `AccommodationRules.Effective` per student, count runs per student per question and refuse the one over the limit, call `SubmissionRules` (limit and penalty), `FeedbackRules.MayShow` and `TestCaseVisibility.ForStudent`, and replace the student placeholder on `/`. **P08:** nits 5–7; a CSP; the long-standing load-test flake. **P06:** the host builds an `Actor` per request, so the same Guard and refusal table apply.
- **Which parts were actually run, and what is uncertain:** **Run:** build (0 warnings), the full `dotnet test`, the 35-element regression (s86) and the dashboard re-pass (s87), app-smoke and app-contrast (s87), the security and code reviews (s86), the four fixes' tests red first and their mutations. **Uncertain:** (1) code-review bugs 3 and 4 were reproduced only in tests (no real-window run with a moved class or a time with seconds: the screen cannot make such a time); (2) the real-window student check was not seen failing against the old code (its view-model test was); (3) Markdig autolink forms beyond the ones tested; (4) the decisions of s86/s87 taken by the agent under auto-pilot until the owner confirms them.
- **Owner walkthrough:** not done before the sign-off (the owner signed off on the reports). Suggested: sign in as a teacher, build a question with a hidden test, check its solution, put it in an assessment, give it to a class with a window, add an accommodation, preview, publish; then sign in as a student and see the placeholder.
- **Decisions still open for the owner's review:** none. The s87 decisions 1–6 (in the [s87 Close Report](sessions/2026-12-09_s87_CLOSE.md)), including the `teacher-dashboard` `student` state and nits 5–7 carried to P08, were confirmed by the owner on 2026-12-09 with the sign-off.
- **Owner sign-off:** **approved by the owner, 2026-12-09 (s87)**, with the s87 decisions 1–6 confirmed. Branch `codenametempest14` pushed at `9cd91a2` on the owner's yes.
- **Git tag:** `phase-05-complete` on `364a17a` (merge of PR #11 into `main`, 2026-12-09; part 1 was PR #10, `c561203`). CLOSE-06 ticked. Description: [PR_DESCRIPTION.md](PR_DESCRIPTION.md).

## Phase report
```
Phase                          done prog todo BLOCKED ruled total    %
Phase 0 Kickoff, Requirements,   45    0    0       0     0    45 100%
Phase 1 Brand, Design System,    35    0    0       0     0    35 100%
Phase 2 Foundation and App She   50    0    0       0     0    50 100%
Phase 3 Execution Engine         31    0    0       0     1    32 100%
Phase 4 Accounts and Persisten   42    0    0       0     2    44 100%
Phase 5 Teacher Assessment Bui   40    0    1       0     0    41  98%
Phase 6 Classroom Network and     0    0   45       0     0    45   0%
Phase 7 Student Workspace and     0    0   46       0     0    46   0%
Phase 8 Reporting, Diagnostics    0    0   42       0     0    42   0%
Phase 9 Packaging and Classroo    0    0   25       0     0    25   0%

Status line:
[P05 · Teacher Assessment Builder · 40/41 done · 0 blocked · templates 84/84 · unverified 0]
```
