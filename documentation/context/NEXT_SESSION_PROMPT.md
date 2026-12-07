# Continue Ad Astra (prompt generated 2026-12-07)

You are continuing **Ad Astra**, a Windows programming-assessment desktop app (teachers build coding assessments, students solve them in C, C++, Java, Python or C#). Repo: https://github.com/CodenameTempest14/ad-astra.git. Your branch: `codenametempest14` (work and push only there; see `git log -1` for the latest commit). Start with `git checkout codenametempest14` and `git pull`.

## HARD RULES (full text in CLAUDE.md and documentation/guides/CLAUDE-CODE-PLAYBOOK.md)
1. Read in this order and nothing more: CLAUDE.md, documentation/context/CURRENT_STATE.md, the current phase checklist in documentation/phases/, the last Session Close Report.
2. Start the session with a Session Start Report that includes the **Phase Progress table** (run `node tools/phase-report.mjs --md`) and says **which Claude model to use and why**.
3. Open every reply with the status line from `node tools/phase-report.mjs`.
4. **UI-GATE:** never continue to the next page until the current page passes its Playwright comparison with no Mismatch. No page/section/component without an Approved template.
5. No new feature is planned or built until the owner approves it in documentation/specs/FEATURES.md.
6. **Push only to your own branch** (owner: `codenametempest14`, Shem Dumpor: `shem-dumpor`) and **ask before every push**. Never push to `main` or the other person's branch.
7. **Ask before every merge to `main`**, naming the target; `main` changes only by a pull request that the other person reviews. In your first reply ask: *"Is this phase being built only by you, or is Shem also working on it?"* (Shem normally only reviews and pushes only when the owner asks).
8. **Working mode (HARD RULE 5):** in your first reply ask the owner: *"Auto-pilot or step-by-step approval for this session?"* Auto-pilot = you approve UI-GATE targets (marked as agent-approved in `approved.json`) and the owner reviews everything at the end; do not overdo it. Step-by-step = you ask for approval each time, then proceed. Either mode: if the session runs long, stop at a clean point and ask whether to refresh.
9. At the end of the session, **in this order**: Session Close Report (with the Phase Progress table), update CURRENT_STATE.md, PROGRESS_LOG.md entry, then run `node tools/continuation-prompt.mjs` and **show the generated prompt and the progress table in your final message**. This is a HARD RULE.

## Where we are
[P05 · Teacher Assessment Builder · 9/40 done · 0 blocked · templates 84/84 · unverified 0]

### Phase Progress (end of the previous session)
| Phase | Done / Total | Progress | % |
|---|---|---|---|
| P0 Kickoff, Requirements, and Working System | 45 / 45 | ██████████ | 100% |
| P1 Brand, Design System, and Template Acquisition | 35 / 35 | ██████████ | 100% |
| P2 Foundation and App Shell | 50 / 50 | ██████████ | 100% |
| P3 Execution Engine | 31 / 31 | ██████████ | 100% |
| P4 Accounts and Persistence | 42 / 42 | ██████████ | 100% |
| P5 Teacher Assessment Builder | 9 / 40 | ██░░░░░░░░ | 23% |
| P6 Classroom Network and Host Service | 0 / 45 | ░░░░░░░░░░ | 0% |
| P7 Student Workspace and Exam Workflow | 0 / 46 | ░░░░░░░░░░ | 0% |
| P8 Reporting, Diagnostics, Hardening, and Recovery | 0 / 42 | ░░░░░░░░░░ | 0% |
| P9 Packaging and Classroom Deployment | 0 / 25 | ░░░░░░░░░░ | 0% |
| **Whole project** | 212 / 401 | █████░░░░░ | **53%** |

### Recommended model for this session
**Opus 5.5** for P05-04 (draft → published with the frozen copy: the one place D-044 can be broken silently; needs a careful transaction). **First reply: ask auto-pilot or step-by-step (HARD RULE 5) and who builds the phase.**

### Next concrete step
**s67 done:** P05-03 ticked (9/40). `TestCaseService` (list/add/edit/delete/student view) and `TestCaseVisibility.ForStudent` (visible tests in a type with no hidden flag, hidden ones as a count); `dotnet test` 1285/1285; nine mutations seen red. Nine decisions, all confirmed by the owner, in the [s67 Close Report](../phase-reports/phase-05-teacher-builder/sessions/2026-12-07_s67_CLOSE.md) (note 1: a student view tells the NUMBER of hidden tests). No screen uses the service yet.

**Next: P05-04** — draft → published (step 5 of `PHASE_PLAN.md`): an assessment service (create/edit draft, add questions), publish freezes each question and its tests into `AssessmentQuestions` / `AssessmentTestCases` (D-044). `TestCaseVisibility` takes `TestCase` rows: the frozen rows need an overload or a shared shape.

Lessons (s60):
- An acceptance test that passes on the first run needs a mutation that turns it red, or it proves nothing.
- A mutation in a helper the test setup also uses breaks every test. Make it narrow, so only the target test goes red.
- With SQLite pooling off, the WAL file is gone after the last connection closes, so "stale `-wal`" code is only reachable after a crash.
- The mutation helper (`mutate.mjs`) must treat `\n` as `\r\n` in CRLF files.
Lessons (s59): a check script that compares a sidebar row to its page title breaks when the title differs (Settings → "System settings"): run `app-smoke` after every new sidebar row. `FakeTimeProvider` fires a timer inside `Advance`; a run that is due at once is started with `Task.Run` so the window is not held up, and tests await `LastRun`.
Lessons (s57): a sentence with an inserted value (`from @Bounds. Every…`) is several text nodes and failed the pass again: build the whole sentence as one string. A new sidebar row means patching and re-passing every page that shows the sidebar (five pages, 27 targets this time: insert after the Backup `</li>`; the pretty-printed targets and the class-import one differ). Taking target HTML from the rendered specimen (dump the DOM of `/visual/<id>/<state>`, write input values in, fix the `_content/` logo path) is quick, but looks at the template are then the only independent check. A real-window script must wait for Blazor's re-render before it reads a field. A mutation helper must prove the restore: `/tmp/mut.sh` pattern (backup, `cmp`, `touch`).
Lessons (s56): give a page FIXED widths (rem / px), never percentage columns (`col-lg-8`, `col-4`) or auto table layout: text at a fractional x is drawn differently by Playwright's Chromium and WebView2 (every state was a Mismatch); render a sentence as ONE string, not `@A @B` (separate text nodes shape differently); never rely on the native file input's look (`::file-selector-button` keeps the old theme after a switch); `InputFile.OpenReadStream(max)` throws when the file's declared size is over `max`, so pass the file's own size and let the reader enforce the limit. Lesson (s51, again s53): when a sidebar row is added, re-pass every earlier administrator page (`teacher-account-management`, `teacher-backup-restore`, `change-password-dialog`, `admin-academic-structure`); `change-password-dialog` had been stale since s50. Patch target HTML at the exact spot (`rindex` from the title), never with a greedy regex.
Carry: P05/P07 register **one shared** `ConcurrencyLimitedExecutor` (D-036) and run toolchain detection at start-up when the executor is wired in (s21). Every new migration gets the `AccountsMigrationTests` treatment (previous-era database with rows; no `DROP TABLE`/`ef_temp_` in the script). The P06 host must stop serving before a restore. UI carry-overs (s10–s12): the error page's database title carries the full file path; every `ErrorPage` `Fix` starts in lower case; `Icon.razor` lists only the icons used so far. The first-run page keeps "at least 8 characters" on purpose (a first run always has an empty database; settled in s57). `/dev/components` and `/dev/editor` are open without a session: close them in the shipped build (P8/P9). UI-GATE targets for the P4 elements are drawn when each screen is built. Lessons: never run `pass` after a failed build (chain commands, `set -o pipefail`); in smoke checks wait for elements; never run `dotnet test` while the stress tool runs; `capture-templates -- shared-login` re-downloads the live Tabler/shadcn candidates: restore them with `git checkout`; a schema mutation check must edit the generated migration, not the model; after restoring a mutated file touch it and rebuild; **a mutation helper must back up to a quoted path without spaces (e.g. `/tmp`), check the backup is not empty, and prove the restore with `cmp`**; since the gate, every real-window script needs a seeded account and a sign-in (`scripts/lib/app-account.mjs`); `AppButton` merges a caller's `class`. `check-readmes` lists the git-ignored `TestResults` after a test run (delete it) and the `.qodo/*` folders (not ours).

### Waiting on the owner
- **s67 decisions 1–9: all confirmed by the owner (2026-12-07).** Listed in the [s67 Close Report](../phase-reports/phase-05-teacher-builder/sessions/2026-12-07_s67_CLOSE.md): one student filter and the hidden *count* shown; non-owner sees visible tests only; limits (100,000 chars, 200 tests, weight ≤ 1,000); tolerance stored 0 unless numeric; any test change clears "ready"; positions (max+1, gaps kept, no re-order method); audit without content; rule description returned; service only.
- **s66 decisions 1–10: all confirmed by the owner (2026-12-07).** Listed in the [s66 Close Report](../phase-reports/phase-05-teacher-builder/sessions/2026-12-07_s66_CLOSE.md): private foreign question = "not found"; read/write permissions; clone copies solution and tests; "ready" cleared on language/solution change; size limits; tag tidy-up; audit = title only; delete refused while used; Markdig 1.6.0 rules; service only.
- **s65 decisions 1–8: all confirmed by the owner (2026-12-07)** (seven tables incl. `AssessmentTestCases`, frozen-copy columns, D-044 penalty fields, extra question fields and `FeedbackRelease` values, text columns fenced by CHECKs, delete rules, uniqueness, optional windows with sanity CHECKs). Listed in the [s65 Close Report](../phase-reports/phase-05-teacher-builder/sessions/2026-12-07_s65_CLOSE.md).
- **s60 decisions: all confirmed by the owner (2026-12-07), `ListBackups()` stays unguarded.** Were: 9 in the [s60 Close Report](../phase-reports/phase-04-accounts/sessions/2026-12-07_s60_CLOSE.md):
  - the Guard reads the account on every check;
  - an unknown id is audited with no actor;
  - a deactivated account's password change is now a Guard refusal;
  - **`ListBackups()` stays unguarded (guard it? needs an `IBackupService` change)**;
  - table + reflection for P04-21;
  - the `Acceptance/` folder;
  - test-only triggers;
  - the untested `-wal` delete;
  - the ticks.
- **Push:** everything up to `d66d1c9` (the s66 commit) is on `origin/codenametempest14`; the s67 commit `c84b92d` is pushed too (owner's yes); only the notes commit confirming s67 decisions may be unpushed: ask before pushing. The tag `phase-04-complete` is on `origin`.
- **s59 decisions 1–15: all confirmed by the owner (2026-12-07).** Decisions 1–12 were confirmed first; retention was then built as "the most optimized alternative" (restic-style 7/4/12), and its decisions 13–15 (counts are constants, periods are UTC, deleted files are not wiped) were confirmed after. Listed in the [s59 Close Report](../phase-reports/phase-04-accounts/sessions/2026-12-07_s59_CLOSE.md).
- **s58 decisions: confirmed by the owner (2026-12-07).** Were: 8 in the [s58 Close Report](../phase-reports/phase-04-accounts/sessions/2026-12-07_s58_CLOSE.md): own permission `ViewOwnClasses`; same refusal for a foreign and a non-existent section; archived terms listed; an administrator sees only the sections they teach; reads not audited; read models reused; teacher-creates-a-class split off as P04-F06b; tick as service only. **Ruled by the owner 2026-12-07: only the administrator creates classes (teacher-creates-a-class is not built).**
- **s55 and s57 decisions: confirmed by the owner (2026-12-07).** (s56 was confirmed in s62.)
- **s57 decisions (agent, auto-pilot) for the owner's review:** 11 in the [s57 Close Report](../phase-reports/phase-04-accounts/sessions/2026-12-04_s57_CLOSE.md): scope (the owner's choice); length range 8–64; a stored value below 8 reads as 8; school name optional, 100 characters, not displayed yet; `PublicAsync` is the one unguarded read; audit names keys, none when unchanged; no forced password change; Settings row and gear icon; jump links, one Save/Discard; targets taken from the rendered specimen; the agent-approved target and the ticks.
- **s56 decisions: confirmed by the owner (2026-12-07).** Were: 10 in the [s56 Close Report](../phase-reports/phase-04-accounts/sessions/2026-12-04_s56_CLOSE.md): no sidebar row (button on the Sections tab); three wizard steps, file read when chosen; only active-term sections offered; preview in file order with red Skipped rows and a counted Import button; Back keeps, Done forgets (passwords first); Print via window.print with print CSS (not run); native file input hidden behind a Tabler input group; the row-error and refusal words; the `pass.mjs` capture check; the agent-approved targets and the ticks of P04-UI-06 and P04-F02.
- **s55 decisions (agent, auto-pilot) for the owner's review:** 7 in the [s55 Close Report](../phase-reports/phase-04-accounts/sessions/2026-12-04_s55_CLOSE.md): formula cells use the stored value (worked out if missing, blank if impossible); UTF-16 files accepted; .xlsx refused if it would unpack past 50 MB; .xlsm and other types refused, .xls with a Save As message; whole numbers as plain digits, dates yyyy-MM-dd; blank rows skipped with Excel row numbers kept; reader and service as singletons.
- **s54 decisions: all 8 confirmed by the owner (2026-12-04).** Listed in the [s54 Close Report](../phase-reports/phase-04-accounts/sessions/2026-12-04_s54_CLOSE.md): error rows skipped while valid rows import; a missing name only matters when an account must be made; first duplicate wins; already-enrolled is not an error; nothing importable saves nothing and writes no audit row; matching by username; both permissions needed; limits 2000 rows / 5 MB, no `.xls`. (The three design choices asked earlier, columns, one-time passwords and enrol-existing, were the owner's own.)
- **s53 decisions (agent, auto-pilot) for the owner's review:** 12 in the [s53 Close Report](../phase-reports/phase-04-accounts/sessions/2026-12-04_s53_CLOSE.md): one page with three tabs; archive is one click; new sections only in active terms; the people dialog stays open and has no search box; delete asks first and names what goes with it; native date fields with an accepted glyph deviation; sidebar order and the new `school` icon; fixed column widths; busy guard untested; three earlier targets re-captured; the agent-approved targets and the ticks of P04-UI-05 and P04-F03.
- **s52 decisions (agent, auto-pilot) for the owner's review:** 9 in the [s52 Close Report](../phase-reports/phase-04-accounts/sessions/2026-12-04_s52_CLOSE.md): a used term is archived, not deleted (term delete with contents stays D-016/F-ADM-17); deleting a section cascades its teacher/enrolment rows (audited with counts); archived term read-only; term dates inside the school year; repeat enrol/assign is a no-op; deactivated people keep their rows; reading needs `ManageAcademicStructure`; uniqueness ignores case; field sizes.
- **s51 decisions confirmed by the owner (s51):** keep the calmer badge colours; "confirm decisions" covered everything. The re-captured targets `design/targets/teacher-account-management/*` remain agent-approved.
- **Confirmed by the owner in s51:** the reviews of s46–s50 (all their decisions as the agent chose them, including P04-F01 ticked). Earlier: s37, s38, s41–s45.
- Phase 3 reviews (s09–s36) were closed by the Phase 3 sign-off (s36). Still open from earlier phases:
  - **Look at the real window once:** icon, title, taskbar (P02-02 and P02-20). Run `src/AdAstra.Desktop/bin/Debug/net10.0-windows10.0.17763.0/AdAstra.exe` (after `dotnet build AdAstra.slnx`); it now opens the first-run screen on an empty database.
  - Decide whether to re-open the caveats inside ticked items (see Known issues).
  - Ask before deleting the P1 spike `tests/ui-visual/spike/`.
  - 10 held features (V1.1/Later) are revisited after the coding portion; multiple choice is deferred. The Python single-process option (s21) still needs an explicit yes before it is built.
