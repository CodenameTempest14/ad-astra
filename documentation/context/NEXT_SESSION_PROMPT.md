# Continue Ad Astra (prompt generated 2026-12-03)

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
[P04 · Accounts and Persistence · 6/40 done · 0 blocked · templates 72/72 · unverified 0]

### Phase Progress (end of the previous session)
| Phase | Done / Total | Progress | % |
|---|---|---|---|
| P0 Kickoff, Requirements, and Working System | 45 / 45 | ██████████ | 100% |
| P1 Brand, Design System, and Template Acquisition | 35 / 35 | ██████████ | 100% |
| P2 Foundation and App Shell | 50 / 50 | ██████████ | 100% |
| P3 Execution Engine | 31 / 31 | ██████████ | 100% |
| P4 Accounts and Persistence | 6 / 40 | ██░░░░░░░░ | 15% |
| P5 Teacher Assessment Builder | 0 / 38 | ░░░░░░░░░░ | 0% |
| P6 Classroom Network and Host Service | 0 / 45 | ░░░░░░░░░░ | 0% |
| P7 Student Workspace and Exam Workflow | 0 / 46 | ░░░░░░░░░░ | 0% |
| P8 Reporting, Diagnostics, Hardening, and Recovery | 0 / 41 | ░░░░░░░░░░ | 0% |
| P9 Packaging and Classroom Deployment | 0 / 25 | ░░░░░░░░░░ | 0% |
| **Whole project** | 167 / 396 | ████░░░░░░ | **42%** |

### Recommended model for this session
**Opus 5.5** for P04-OPEN-07 (UI-GATE targets composed from the approved templates: visual judgment) and the first migration (P04-05/01/02). Sonnet 5.5 is enough later, once the service pattern is set. **First reply: ask auto-pilot or step-by-step (HARD RULE 5).**

### Next concrete step
**s37 done (Phase 4 opened: plan approved, D-037..D-040, OPEN-01..06 ticked, `DATABASE.md`; [s37 Close Report](../phase-reports/phase-04-accounts/sessions/2026-12-03_s37_CLOSE.md)).** Next, in order:
1. If not answered at the s37 close: ask the owner the **two Opening Report questions**: (a) minimum password length (NIST rev 4 says 15 for password-only; default used: 8, configurable, gap in SECURITY.md); (b) locked-account message on the login page (OWASP: generic; default used: generic, "locked" shown to the teacher on the account list).
2. **P04-OPEN-07**: UI-GATE targets for `login-form-panel`, `account-list-table`, `account-filter-bar`, `account-create-edit-dialog`, `password-reset-dialog`, `change-password-dialog`, `confirm-destructive-dialog`, plus the `shared-login` states (default, error, locked, first-run per D-038). Build them from the approved templates (`shared-login`, `data-table`, `form-controls`, `modal-dialog`); approve as the agent under auto-pilot in `design/targets/approved.json`.
3. Then, test-first: **P04-05** data-access pattern (entities move to `AdAstra.Domain`, `IAppDbContext`/factory in Application), **P04-01** migration (checked on a copy of an `Initial`-era database: no table drop/recreate), **P04-02** PBKDF2 hasher (D-037: known vector, wrong password, rehash on weaker settings; measure sign-in time).
Carry: P05/P07 register **one shared** `ConcurrencyLimitedExecutor` (D-036) and run toolchain detection at start-up when the executor is wired in (s21). UI carry-overs (s10–s12): `/toolchains` has no sidebar row (URL only; an admin row fits in P4); the error page's database title carries the full file path; every `ErrorPage` `Fix` starts in lower case; `AppModal` has no full focus trap (dialogs arrive in P4: fix it then); `Icon.razor` lists only the icons used so far. Lessons from P2/P3 still apply: never run `pass` after a failed build (chain commands); in smoke checks wait for elements; never run `dotnet test` while the stress tool runs.

### Waiting on the owner
- **Two Opening Report questions** (password length; lock message), see Next concrete step 1.
- **Review of the s37 work:** decisions 1–6 in the [s37 Close Report](../phase-reports/phase-04-accounts/sessions/2026-12-03_s37_CLOSE.md) (esp. 2: UI-05..07 added; 3: P04-09 theme on the account; 4: backup retention 14), D-037..D-040 as written, `DATABASE.md`.
- **Push of `9377afb`, `d96fcbc` + the s37 close commit** to `codenametempest14` (ask).
- Phase 3 reviews (s09–s36) were closed by the Phase 3 sign-off (s36). Still open from earlier phases:
  - **Look at the real window once:** icon, title, taskbar (P02-02 and P02-20). Run `src/AdAstra.Desktop/bin/Debug/net10.0-windows10.0.17763.0/AdAstra.exe` (after `dotnet build AdAstra.slnx`).
  - Decide whether to re-open the caveats inside ticked items (see Known issues).
  - Ask before deleting the P1 spike `tests/ui-visual/spike/`.
  - 10 held features (V1.1/Later) are revisited after the coding portion; multiple choice is deferred. The Python single-process option (s21) still needs an explicit yes before it is built.
