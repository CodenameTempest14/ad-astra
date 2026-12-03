# CURRENT STATE

> Overwritten at every session close. The first file read in every session (CLAUDE.md).

**Current phase:** P04 — Accounts and Persistence, **IN PROGRESS** (6/40; opened s37 2026-12-03; plan approved: [PHASE_PLAN.md](../phase-reports/phase-04-accounts/PHASE_PLAN.md), [Opening Report](../phase-reports/phase-04-accounts/PHASE_OPENING.md), brief `phase-04-brief.md`). Phase 3 is complete (tag `phase-03-complete`, PR #7 merged as `8670884`); its history is in `documentation/phase-reports/phase-03-execution-engine/` and in git (this file before s37: `5fe5c85`).
**Last session:** 2026-12-03 s37 — [close report](../phase-reports/phase-04-accounts/sessions/2026-12-03_s37_CLOSE.md) · previous: s36 — [close report](../phase-reports/phase-03-execution-engine/sessions/2026-12-03_s36_CLOSE.md)
**Branches:** owner works on `codenametempest14`, Shem Dumpor on `shem-dumpor`. `main` = `8670884` (Phase 3 merge). See `git log -1`.
**Status line:** run `node tools/phase-report.mjs` · progress table: `node tools/phase-report.mjs --md`
**Phase builder:** Phase 4 is built by the owner only (s37; Shem reviews).
**Working mode (CLAUDE.md, owner 2026-12-01):** autonomous inside a phase; HARD RULE 5 asks auto-pilot vs step-by-step every session (s37: auto-pilot). Pushes, merges to `main`, new features and scope changes always need a yes.

## Recommended model for the next session (MDL-1)
**Opus 5.5** for P04-OPEN-07 (UI-GATE targets composed from the approved templates: visual judgment) and the first migration (P04-05/01/02). Sonnet 5.5 is enough later, once the service pattern is set. **First reply: ask auto-pilot or step-by-step (HARD RULE 5).**

## Next concrete step
**s37 done (Phase 4 opened: plan approved, D-037..D-040, OPEN-01..06 ticked, `DATABASE.md`; [s37 Close Report](../phase-reports/phase-04-accounts/sessions/2026-12-03_s37_CLOSE.md)).** Next, in order:
1. ~~Two Opening Report questions~~ answered at the s37 close: **D-041** password = at least 8 characters with upper, lower, digit and special character (service-side check; minimum configurable, never below 8); **D-042** one generic sign-in message, the account list shows "Locked" to teachers who can unlock; the login "locked" state is the generic error plus an "ask your teacher" hint.
2. **P04-OPEN-07**: UI-GATE targets for `login-form-panel`, `account-list-table`, `account-filter-bar`, `account-create-edit-dialog`, `password-reset-dialog`, `change-password-dialog`, `confirm-destructive-dialog`, plus the `shared-login` states (default, error, locked, first-run per D-038). Build them from the approved templates (`shared-login`, `data-table`, `form-controls`, `modal-dialog`); approve as the agent under auto-pilot in `design/targets/approved.json`.
3. Then, test-first: **P04-05** data-access pattern (entities move to `AdAstra.Domain`, `IAppDbContext`/factory in Application), **P04-01** migration (checked on a copy of an `Initial`-era database: no table drop/recreate), **P04-02** PBKDF2 hasher (D-037: known vector, wrong password, rehash on weaker settings; measure sign-in time).
Carry: P05/P07 register **one shared** `ConcurrencyLimitedExecutor` (D-036) and run toolchain detection at start-up when the executor is wired in (s21). UI carry-overs (s10–s12): `/toolchains` has no sidebar row (URL only; an admin row fits in P4); the error page's database title carries the full file path; every `ErrorPage` `Fix` starts in lower case; `AppModal` has no full focus trap (dialogs arrive in P4: fix it then); `Icon.razor` lists only the icons used so far. Lessons from P2/P3 still apply: never run `pass` after a failed build (chain commands); in smoke checks wait for elements; never run `dotnet test` while the stress tool runs.

## Waiting on the owner
- **Review of the s37 work:** decisions 1–6 in the [s37 Close Report](../phase-reports/phase-04-accounts/sessions/2026-12-03_s37_CLOSE.md) (esp. 2: UI-05..07 added; 3: P04-09 theme on the account; 4: backup retention 14), D-037..D-042 as written, `DATABASE.md`.
- ~~Push of the s37 commits~~ done (`5fe5c85..35c8c1c`, owner said yes). Only this record commit is newer: ask before pushing it.
- Phase 3 reviews (s09–s36) were closed by the Phase 3 sign-off (s36). Still open from earlier phases:
  - **Look at the real window once:** icon, title, taskbar (P02-02 and P02-20). Run `src/AdAstra.Desktop/bin/Debug/net10.0-windows10.0.17763.0/AdAstra.exe` (after `dotnet build AdAstra.slnx`).
  - Decide whether to re-open the caveats inside ticked items (see Known issues).
  - Ask before deleting the P1 spike `tests/ui-visual/spike/`.
  - 10 held features (V1.1/Later) are revisited after the coding portion; multiple choice is deferred. The Python single-process option (s21) still needs an explicit yes before it is built.

## Known issues
- **Visual-test mode paints without the GPU (s08):** why the GPU path changed between s04 and s08 is not known, only bypassed. Normal starts keep the GPU, so the owner's real window can still look slightly different from the passes.
- **Sidebar:** links are wired (s10); Sign out is not. The active-row highlight is faint in the light themes (P02-14).
- **Seen working (s11, `/dev/components`, app-smoke in visual-test mode):** toast show/close, two toasts at once, modal open / Escape / X, spinner and skeleton drawn, alert shown. Escape failed before s11 (nothing in the dialog had focus): fixed (dialog takes focus on open). Still not seen: spinner and `Glow` *moving* (visual-test mode switches animations off). `AppModal` still has no full focus trap (Tab can leave it). (`AppDropdown` open/close is now covered by app-smoke, s09; arrow keys inside a menu are not built.)
- **Theme switcher (s09):** driven by Playwright and seen in a screenshot, not yet used by a person in the real GPU-painted window.
- **Runner pipes (s22):** the automatic fallback trigger (named pipe creation failing) was never seen happening; only the forced fallback mode is tested.
- **Unverified:** none counted. Still true: the Playwright passes are visual only (no behaviour tested for most components); the Monaco web worker was never seen running. Card once failed its first navigation (cause unknown; `pass` now retries once).
- **Caveats inside ticked items:** P02-10 (harness firing the Stop hook not yet seen), OPEN-09 (a real browser crash was never reproduced; the exit-code path was only exercised by a bug), P02-02 (icon on the real window and taskbar not seen by the agent), P02-03 (log flush on a normal exit not exercised).
- Monaco playground capture timed out (`networkidle` and `load`) since 2026-12-01; the committed Monaco images are unchanged. Not diagnosed. Matters for P02-13 (Monaco is bundled locally in this phase).
- `theme-check` does not cover the authored wireframes.
- Re-running `npm run capture-templates -- <id>` overwrites committed template images from the live demo sites; restore unintended changes with `git checkout -- <file>` (see phase-01-brief.md).
- `check-readmes` still lists `.qodo/`, `.qodo/agents`, `.qodo/workflows` (owner said to leave them). A `TestResults/` folder can appear after `dotnet test` (git-ignored; remove it or the README check lists it).
- The `ADASTRA_DATA_FOLDER` variable redirects all app data (needed by tests); revisit in Phase 8 hardening.
- Tooling note: in this environment, bash heredocs containing backslashes mangle `\n`; write such files with the Write/Edit tools.

## Decisions so far (all in DECISIONS.md)
D-001…D-006 setup · D-007 admin = teacher + admin role · D-008 classroom network in V1 · D-009 no multiple choice yet · D-010 integrity = evidence + flags · D-011 free Run on visible tests · D-012 partial credit by weight · D-013 auto-submit at zero · D-014 practical isolation · D-015 screen sizes · D-016 keep per term · D-018 51 features approved, 10 held · D-019 exports .xlsx and .csv · D-020 multiple themes · D-021 two people, own-branch pushes · D-022 themes approved, collaboration agreed · D-023 fonts Inter + JetBrains Mono · D-024 logo direction D1 (amended s03) · **D-025 logging (Serilog behind ILogger) · D-026 settings JSON · D-027 EF Core + SQLite · D-028 xUnit v3 on Microsoft.Testing.Platform · D-029 Tabler bundled, no Tabler JS · D-030 TimeProvider · D-031 native dark title bar · D-032 UI-GATE target images · D-033 icons as inline SVG via one `Icon` component.** · D-034 runner hardening · D-035 host low-privilege account · D-036 concurrency limit · D-037 PBKDF2 · D-038 first-run admin · D-039 ClosedXML · D-040 F-TCH-02 service only · **D-041 password 8+ with upper/lower/digit/special** · **D-042 generic sign-in message** (s04 decisions beyond D-033 are in its Close Report.) New feature approved earlier: F-ADM-17 term-end backup reminder.

## Parking lot (out of scope — not being pursued)
- `teacher-assessment-preview` template: planned to reuse `student-coding-workspace` with a preview banner; confirm in P05.
- PDF reports (not chosen in D-019).
- `dev-ai-assistant` page / AI diagnostic assistant (P08-07): parked by the owner (P01-CLOSE-01, 2026-12-01 s03). Not in FEATURES.md; needs owner approval and a privacy decision before any template or build.
- Slider (`.form-range`) track contrast: checked as a component in Phase 2.
- ~~Theme choice per Windows user~~ → checklist line **P04-09** added (s37).
