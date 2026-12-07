## Phase 5 (part 1): Teacher Assessment Builder, sessions s63–s76

Merges `codenametempest14` into `main`. **This is a checkpoint in the middle of the phase, not the end of it.** Phase 5 stands at 23 of 40 checklist items. The owner confirmed the decisions of every session in this range (s63–s76) on 2026-12-07. This pull request is the review step before the merge. It follows COLLABORATION.md, which allows "a phase (or a piece of it)".

### What this part delivers
- **Data:** the migration `Assessments` adds 7 tables: questions, test cases, assessments, their questions and their frozen test cases.
- **Services:**
  - `QuestionService` (create, edit, clone, delete; Markdown statements cleaned through Markdig).
  - `TestCaseService` (visible and hidden tests).
  - `AssessmentService` (draft → published, with a frozen copy of the questions and tests, D-044).
  - `ReferenceSolutionService` (checks the reference solution against the tests and generates expected outputs).
  - `TeacherDashboardService`.
- **Hidden tests:** they never reach a student view. There is one filter, `TestCaseVisibility.ForStudent`, and the preview goes through the same filter.
- **Execution engine:** wired into the app once, as one shared `ICodeExecutor` (D-036).
- **Screens, each with a Playwright target and no Mismatch in 4 themes:**
  - teacher dashboard (`/`)
  - assessment list (`/assessments`)
  - assessment editor (`/assessments/new`, `/assessments/{id}`)
  - question editor (`/question-bank/new`, `/question-bank/{id}`), with Monaco editing in both directions
  - assessment preview (`/assessments/{id}/preview`)
- **Components:** `AppTabs`, `SegmentedControl`, `NumberInput`.
- **Templates:** five new wireframe templates. The registry has 84 of 84.

### Evidence
- The build is clean (warnings count as errors). In the last full run (s76), **1635 of 1635 tests passed**.
- Each screen passed its own Playwright comparison with no Mismatch when it was built (dashboard 8/8, list 16/16, editor 24/24, question editor 32/32, preview 12/12). Components passed 4/4 per element.
- `app-smoke` real-window checks cover creating, saving, editing and previewing an assessment. They also check that code typed into Monaco reaches the database and that hidden test text appears nowhere in the preview.
- In `app-contrast`, the last run checked 196 combinations with 0 failures.
- Mutation checks: for each session, deliberately broken code was seen to turn the tests red. The counts are in each Close Report.

### Where to start reading
1. The Close Reports of sessions s63–s76 (`documentation/phase-reports/phase-05-teacher-builder/sessions/`). Each lists what was built, the decisions taken and what was run.
2. `documentation/phases/phase-05-teacher-builder.md`: the checklist, with evidence for each ticked item.
3. `src/AdAstra.Application/Assessments/`: the assessment, question and test-case services, and `TestCaseVisibility` (in `TestCaseResults.cs`). This is where hidden tests are kept from students.

### Known limits (read these before approving)
- **The phase is not finished.** Still to do:
  - the question bank page (P05-UI-07); `/question-bank` is still a stand-in page
  - modes, scheduling, accommodations, attempt limits and penalty, feedback release (P05-F06–F10)
  - P05-21, P05-22, and all of the phase closing items
- **Not run for this pull request:**
  - the full Playwright regression across every element (P05-CLOSE-01)
  - `/code-review` and `/security-review` on the whole diff (P05-CLOSE-03)
  These come at the phase close.
- Student code is still **not sandboxed** (`documentation/SECURITY.md` section 1).
- The preview's Run button is disabled until the P07 run service exists.
- **For Shem:** a database created by an earlier build of this branch, before s68, may still have the old decimal CHECKs. Delete your development database if you ran this branch before s68.
- Most UI targets were approved by the agent under auto-pilot (`approvedBy` in `design/targets/approved.json`). The owner confirmed them in review.
- The diff is large (about 870 files). Most of it is design captures and targets (`design/captures`, `design/targets`). The code is in `src/` and `tests/`.

### After the review
The merge needs the owner's yes, naming `main`. No phase tag is created: `phase-05-complete` comes only when the whole phase is signed off.

🤖 Generated with [Claude Code](https://claude.com/claude-code)
