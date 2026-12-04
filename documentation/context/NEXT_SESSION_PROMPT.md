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
[P04 · Accounts and Persistence · 19/40 done · 0 blocked · templates 79/79 · unverified 0]

### Phase Progress (end of the previous session)
| Phase | Done / Total | Progress | % |
|---|---|---|---|
| P0 Kickoff, Requirements, and Working System | 45 / 45 | ██████████ | 100% |
| P1 Brand, Design System, and Template Acquisition | 35 / 35 | ██████████ | 100% |
| P2 Foundation and App Shell | 50 / 50 | ██████████ | 100% |
| P3 Execution Engine | 31 / 31 | ██████████ | 100% |
| P4 Accounts and Persistence | 19 / 40 | █████░░░░░ | 48% |
| P5 Teacher Assessment Builder | 0 / 38 | ░░░░░░░░░░ | 0% |
| P6 Classroom Network and Host Service | 0 / 45 | ░░░░░░░░░░ | 0% |
| P7 Student Workspace and Exam Workflow | 0 / 46 | ░░░░░░░░░░ | 0% |
| P8 Reporting, Diagnostics, Hardening, and Recovery | 0 / 41 | ░░░░░░░░░░ | 0% |
| P9 Packaging and Classroom Deployment | 0 / 25 | ░░░░░░░░░░ | 0% |
| **Whole project** | 180 / 396 | █████░░░░░ | **45%** |

### Recommended model for this session
**Sonnet 5.5** for the first-run screen / start-up gate or P04-UI-03 (account management). Opus 5.5 only if the gate changes how the app starts in a way that needs a design rethink. **First reply: ask auto-pilot or step-by-step (HARD RULE 5) and who builds the phase.**

### Next concrete step
**s45 done: P04-UI-02** (`shared-login`: `LoginViewModel`, `LoginPanel`, route `/login`; 3 targets agent-approved, Playwright No Mismatch 0 px; 596/596 tests; `npm run app-login` signs in through the real window and the window takes the account theme). [s45 Close Report](../phase-reports/phase-04-accounts/sessions/2026-12-04_s45_CLOSE.md). **First ask the owner the two open questions (Close Report):**
1. Nothing sends a signed-out person to `/login` and the shell still shows the placeholder "Sample Teacher" (`AppShell.razor`): add a start-up gate and wire `SidebarUser` / Sign out to `ICurrentSession`? (changes how the app starts: needs a yes)
2. A fresh install has no account and no screen creates the first administrator (D-038, template state `first-run`): add a checklist item "P04-UI-02b first-run screen" before the gate?
Then, in order, test-first: the first-run screen + gate (if yes), P04-UI-03 `teacher-account-management` (+ create/edit and reset-password dialogs; the forced `change-password-dialog` needs `AppModal`'s focus trap; the login already reports `SignedInMustChangePassword`), P04-UI-04 `teacher-backup-restore` (calls `IBackupService`). Account create / reset-password / list service methods come with P04-UI-03 / P04-F01 (all through `Guard`); when reset-password and import exist, add them to `SecretLeakTests.RunEveryAccountOperation`.
P04-F04 (F-ADM-10): scheduled daily backup (missed one at next start), backup-folder ACL write-up in SECURITY.md, decide whether a `BackupRecords` table is needed.
Carry: P05/P07 register **one shared** `ConcurrencyLimitedExecutor` (D-036) and run toolchain detection at start-up when the executor is wired in (s21). Every new migration gets the `AccountsMigrationTests` treatment (previous-era database with rows; no `DROP TABLE`/`ef_temp_` in the script). The P06 host must stop serving before a restore. UI carry-overs (s10–s12): `/toolchains` has no sidebar row (URL only; an admin row fits in P4); the error page's database title carries the full file path; every `ErrorPage` `Fix` starts in lower case; `AppModal` has no full focus trap (dialogs arrive in P4: fix it then; the new `change-password-dialog` forced variant needs it); `Icon.razor` lists only the icons used so far. UI-GATE targets for the P4 elements are drawn when each screen is built (P04-UI-01..). Lessons: never run `pass` after a failed build (chain commands); in smoke checks wait for elements; never run `dotnet test` while the stress tool runs; `capture-templates -- shared-login` re-downloads the live Tabler/shadcn candidates: restore them with `git checkout`; a schema mutation check must edit the generated migration, not the model; after restoring a mutated file touch it and rebuild. New: `AppButton` merges a caller's `class` (s45). `check-readmes` lists the git-ignored `TestResults` after a test run (delete it) and the `.qodo/*` folders (not ours). A mutation helper must restore the file even when the mutant does not build.

### Waiting on the owner
- **Review of the s45 work:** decisions 1–8 in the [s45 Close Report](../phase-reports/phase-04-accounts/sessions/2026-12-04_s45_CLOSE.md); the agent-approved targets `design/targets/shared-login/*.png`; the two questions (start-up gate; first-run screen).
- Reviews s37, s38, s41–s44 were all confirmed by the owner (s45).
- **Push:** s45 close commit is local; ask the owner before pushing to `codenametempest14` (the owner approved the s44 push at the start of s45).
- Phase 3 reviews (s09–s36) were closed by the Phase 3 sign-off (s36). Still open from earlier phases:
  - **Look at the real window once:** icon, title, taskbar (P02-02 and P02-20). Run `src/AdAstra.Desktop/bin/Debug/net10.0-windows10.0.17763.0/AdAstra.exe` (after `dotnet build AdAstra.slnx`).
  - Decide whether to re-open the caveats inside ticked items (see Known issues).
  - Ask before deleting the P1 spike `tests/ui-visual/spike/`.
  - 10 held features (V1.1/Later) are revisited after the coding portion; multiple choice is deferred. The Python single-process option (s21) still needs an explicit yes before it is built.
