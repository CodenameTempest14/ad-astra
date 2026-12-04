# Continue Ad Astra (prompt generated 2026-12-04)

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
[P04 · Accounts and Persistence · 23/42 done · 0 blocked · templates 79/79 · unverified 0]

### Phase Progress (end of the previous session)
| Phase | Done / Total | Progress | % |
|---|---|---|---|
| P0 Kickoff, Requirements, and Working System | 45 / 45 | ██████████ | 100% |
| P1 Brand, Design System, and Template Acquisition | 35 / 35 | ██████████ | 100% |
| P2 Foundation and App Shell | 50 / 50 | ██████████ | 100% |
| P3 Execution Engine | 31 / 31 | ██████████ | 100% |
| P4 Accounts and Persistence | 23 / 42 | ██████░░░░ | 55% |
| P5 Teacher Assessment Builder | 0 / 38 | ░░░░░░░░░░ | 0% |
| P6 Classroom Network and Host Service | 0 / 45 | ░░░░░░░░░░ | 0% |
| P7 Student Workspace and Exam Workflow | 0 / 46 | ░░░░░░░░░░ | 0% |
| P8 Reporting, Diagnostics, Hardening, and Recovery | 0 / 41 | ░░░░░░░░░░ | 0% |
| P9 Packaging and Classroom Deployment | 0 / 25 | ░░░░░░░░░░ | 0% |
| **Whole project** | 184 / 398 | █████░░░░░ | **46%** |

### Recommended model for this session
**Sonnet 5.5** for the accounts-badge contrast fix and a UI-03-style screen (P04-UI-05 `admin-academic-structure`). Opus 5.5 only if UI-05 needs a new data-model design (terms, sections, cascade rules). **First reply: ask auto-pilot or step-by-step (HARD RULE 5) and who builds the phase.**

### Next concrete step
**s50 done (P04-UI-04 ticked):** `/backup` (administrators): `BackupRestoreViewModel` (28 fast tests, typed word `RESTORE` before a restore), `BackupListTable` + `RestoreConfirmDialog`, sidebar row "Backup and restore", targets `design/targets/teacher-backup-restore/` (7 states, agent-approved: owner reviews), Playwright pass **No Mismatch 28/28**, `app-backup` OK in the real window (23 checks: create, change, damaged file refused, lock, real restore, undo through the safety copy), 805/805 tests. The real window found a bug (a plain-text file got the generic "restore did not finish" message; fixed test-first in `SqliteBackupService`). [s50 Close Report](../phase-reports/phase-04-accounts/sessions/2026-12-04_s50_CLOSE.md).
Next, in order: **ask the owner decision 10 of the s50 report** (the accounts list badges fail contrast: Teacher, Administrator, Active, Locked; fixing them changes the approved UI-03 targets), then **P04-UI-05 `admin-academic-structure`** (F-ADM-04; check the template is Approved and what service exists), then P04-UI-06, P04-UI-07. P04-F01 is noted but not ticked (owner decides, s49 report).
P04-F04 (F-ADM-10) still open: scheduled daily backup (missed one at next start), backup-folder ACL write-up in SECURITY.md, decide whether a `BackupRecords` table is needed.
Carry: P05/P07 register **one shared** `ConcurrencyLimitedExecutor` (D-036) and run toolchain detection at start-up when the executor is wired in (s21). Every new migration gets the `AccountsMigrationTests` treatment (previous-era database with rows; no `DROP TABLE`/`ef_temp_` in the script). The P06 host must stop serving before a restore. UI carry-overs (s10–s12): the error page's database title carries the full file path; every `ErrorPage` `Fix` starts in lower case; `Icon.razor` lists only the icons used so far. The first-run page says "at least 8 characters" as fixed text (revisit with P04-UI-07 system settings). `/dev/components` and `/dev/editor` are open without a session (gate leaves `/dev/*` and `/visual/*` alone): close them in the shipped build (P8/P9). UI-GATE targets for the P4 elements are drawn when each screen is built. Lessons: never run `pass` after a failed build (chain commands, `set -o pipefail`); in smoke checks wait for elements; never run `dotnet test` while the stress tool runs; `capture-templates -- shared-login` re-downloads the live Tabler/shadcn candidates: restore them with `git checkout`; a schema mutation check must edit the generated migration, not the model; after restoring a mutated file touch it and rebuild; **a mutation helper must back up to a quoted path without spaces (e.g. `/tmp`), check the backup is not empty, and prove the restore with `cmp`** (s46 slip); since the gate, every real-window script needs a seeded account and a sign-in (`scripts/lib/app-account.mjs`); `AppButton` merges a caller's `class` (s45). `check-readmes` lists the git-ignored `TestResults` after a test run (delete it) and the `.qodo/*` folders (not ours).

### Waiting on the owner
- **Review of the s50 work:** decisions 1–10 in the [s50 Close Report](../phase-reports/phase-04-accounts/sessions/2026-12-04_s50_CLOSE.md); the agent-approved targets `design/targets/teacher-backup-restore/*`; questions: fix the accounts-list badge contrast (decision 10)? keep the typed-word confirmation? **Review of the s49 work:** decisions 1–8 in the [s49 Close Report](../phase-reports/phase-04-accounts/sessions/2026-12-04_s49_CLOSE.md); the agent-approved targets `design/targets/change-password-dialog/*` and the corrected `password-field` target; questions: tick P04-F01? keep the "account menu" variant for later? **Review of the s48 work:** decisions 1–8 in the [s48 Close Report](../phase-reports/phase-04-accounts/sessions/2026-12-04_s48_CLOSE.md); the agent-approved targets `design/targets/teacher-account-management/*`; questions: a real Unlock (new service method) or keep "Reset password"? result message as an alert or toasts? **Review of the s47 work:** decisions 1–8 in the [s47 Close Report](../phase-reports/phase-04-accounts/sessions/2026-12-04_s47_CLOSE.md); the "not yourself" rules stay in the view model for now (owner, s47; revisit in P06). **Review of the s46 work:** decisions 1–9 in the [s46 Close Report](../phase-reports/phase-04-accounts/sessions/2026-12-04_s46_CLOSE.md); the agent-approved targets `design/targets/shared-login/first-run*.png`; two questions (the first-run error state scrolls slightly at 768 px; close `/dev/*` in the shipped build?).
- Reviews s37, s38, s41–s45 were all confirmed by the owner (s45, s46).
- **Push:** the s46 commit, the s47 commits and the s48, s49 and s50 commits are local; the owner said "don't push yet" (s47). Ask before pushing to `codenametempest14` (s45 close commit is already on origin).
- Phase 3 reviews (s09–s36) were closed by the Phase 3 sign-off (s36). Still open from earlier phases:
  - **Look at the real window once:** icon, title, taskbar (P02-02 and P02-20). Run `src/AdAstra.Desktop/bin/Debug/net10.0-windows10.0.17763.0/AdAstra.exe` (after `dotnet build AdAstra.slnx`); it now opens the first-run screen on an empty database.
  - Decide whether to re-open the caveats inside ticked items (see Known issues).
  - Ask before deleting the P1 spike `tests/ui-visual/spike/`.
  - 10 held features (V1.1/Later) are revisited after the coding portion; multiple choice is deferred. The Python single-process option (s21) still needs an explicit yes before it is built.
