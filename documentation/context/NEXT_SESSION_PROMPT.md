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
[P04 · Accounts and Persistence · 11/40 done · 0 blocked · templates 79/79 · unverified 0]

### Phase Progress (end of the previous session)
| Phase | Done / Total | Progress | % |
|---|---|---|---|
| P0 Kickoff, Requirements, and Working System | 45 / 45 | ██████████ | 100% |
| P1 Brand, Design System, and Template Acquisition | 35 / 35 | ██████████ | 100% |
| P2 Foundation and App Shell | 50 / 50 | ██████████ | 100% |
| P3 Execution Engine | 31 / 31 | ██████████ | 100% |
| P4 Accounts and Persistence | 11 / 40 | ███░░░░░░░ | 28% |
| P5 Teacher Assessment Builder | 0 / 38 | ░░░░░░░░░░ | 0% |
| P6 Classroom Network and Host Service | 0 / 45 | ░░░░░░░░░░ | 0% |
| P7 Student Workspace and Exam Workflow | 0 / 46 | ░░░░░░░░░░ | 0% |
| P8 Reporting, Diagnostics, Hardening, and Recovery | 0 / 41 | ░░░░░░░░░░ | 0% |
| P9 Packaging and Classroom Deployment | 0 / 25 | ░░░░░░░░░░ | 0% |
| **Whole project** | 172 / 396 | ████░░░░░░ | **43%** |

### Recommended model for this session
**Opus 5.5** for P04-03a/04: it settles the `Actor` / `ICurrentSession` / `Permission` / `Guard` design that every later service and the P06 host reuse (a cross-phase design choice, not only rule-by-rule code). Sonnet 5.5 is enough for the later P04-08 audit and P04-06/07 backup work. **First reply: ask auto-pilot or step-by-step (HARD RULE 5) and who builds the phase.**

### Next concrete step
**s40 done: P04-03 authentication service** (`AuthenticationService`, `AccountRules.cs`: D-041 policy with the `Accounts.PasswordMinimumLength` setting, ASCII usernames, one `SignInResult.Failed` for every reason (D-042), one `Verify` per attempt with a dummy hash, lockout 5 → 15 min, rehash, first administrator Teacher + Administrator, change password). 488/488 tests, 12/12 mutations caught, app-smoke OK. [s40 Close Report](../phase-reports/phase-04-accounts/sessions/2026-12-03_s40_CLOSE.md). Next, in order, test-first:
1. **P04-03a/04** `Actor` (user id + roles, from `SignedInUser`), `Permission`, `Guard.Require(actor, Permission.X)` → `NotAuthorizedException` + a `Refused` audit row; `ICurrentSession` holding the signed-in actor; role combinations Student alone / Teacher / Teacher + Administrator (D-007), anything else refused; the last-active-administrator rule; `ChangePasswordAsync` takes the actor instead of a user id. Tests call services directly as Student/Teacher actors and prove admin actions are refused (PHASE_PLAN point 3).
2. Then P04-08 audit events (sign-in rows exist; add the Serilog scan for secrets), P04-06/07 backup and restore.
Carry: P05/P07 register **one shared** `ConcurrencyLimitedExecutor` (D-036) and run toolchain detection at start-up when the executor is wired in (s21). Every new migration gets the `AccountsMigrationTests` treatment (previous-era database with rows; no `DROP TABLE`/`ef_temp_` in the script). UI carry-overs (s10–s12): `/toolchains` has no sidebar row (URL only; an admin row fits in P4); the error page's database title carries the full file path; every `ErrorPage` `Fix` starts in lower case; `AppModal` has no full focus trap (dialogs arrive in P4: fix it then; the new `change-password-dialog` forced variant needs it); `Icon.razor` lists only the icons used so far. UI-GATE targets for the P4 elements are drawn when each screen is built (P04-UI-01..). Lessons: never run `pass` after a failed build (chain commands); in smoke checks wait for elements; never run `dotnet test` while the stress tool runs; `capture-templates -- shared-login` re-downloads the live Tabler/shadcn candidates: restore them with `git checkout`; a schema mutation check must edit the generated migration, not the model (a model edit trips the pending-change guard first).

### Waiting on the owner
- **Review of the s40 work:** decisions 1–12 in the [s40 Close Report](../phase-reports/phase-04-accounts/sessions/2026-12-03_s40_CLOSE.md) (esp. 3: unknown usernames are not stored in the audit; 4: counter back to 0 when locked; 7: a space counts as a special character; 9: same password refused on change).
- **Review of the s38 work:** the 7 agent-approved wireframe templates + 2 login states (`design/TEMPLATE_REGISTRY.md`, images under `design/templates/sections|components/<id>/approved/` and `pages/shared-login/approved/`), and decisions 1–10 in the [s38 Close Report](../phase-reports/phase-04-accounts/sessions/2026-12-03_s38_CLOSE.md) (esp. 7: EF Core base package in Application; 3: account-table actions).
- **Review of the s37 work (still open):** decisions 1–6 in the [s37 Close Report](../phase-reports/phase-04-accounts/sessions/2026-12-03_s37_CLOSE.md), D-037..D-042, `DATABASE.md`.
- **Push:** pushed up to `e1b2525` (in step with origin at the s40 start); the 3 s40 commits (`067125f`, `f970a19`, `fc24c75`) and this fix are local and need a new yes. Ask before pushing to `codenametempest14`.
- Phase 3 reviews (s09–s36) were closed by the Phase 3 sign-off (s36). Still open from earlier phases:
  - **Look at the real window once:** icon, title, taskbar (P02-02 and P02-20). Run `src/AdAstra.Desktop/bin/Debug/net10.0-windows10.0.17763.0/AdAstra.exe` (after `dotnet build AdAstra.slnx`).
  - Decide whether to re-open the caveats inside ticked items (see Known issues).
  - Ask before deleting the P1 spike `tests/ui-visual/spike/`.
  - 10 held features (V1.1/Later) are revisited after the coding portion; multiple choice is deferred. The Python single-process option (s21) still needs an explicit yes before it is built.
