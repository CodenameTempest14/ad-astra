# CURRENT STATE

> Overwritten at every session close. The first file read in every session (CLAUDE.md).

**Current phase:** P04 — Accounts and Persistence, **IN PROGRESS** (10/40; opened s37 2026-12-03; plan approved: [PHASE_PLAN.md](../phase-reports/phase-04-accounts/PHASE_PLAN.md), [Opening Report](../phase-reports/phase-04-accounts/PHASE_OPENING.md), brief `phase-04-brief.md`). Phase 3 is complete (tag `phase-03-complete`, PR #7 merged as `8670884`); its history is in `documentation/phase-reports/phase-03-execution-engine/` and in git (this file before s37: `5fe5c85`).
**Last session:** 2026-12-03 s39 — [close report](../phase-reports/phase-04-accounts/sessions/2026-12-03_s39_CLOSE.md) · previous: s38 — [close report](../phase-reports/phase-04-accounts/sessions/2026-12-03_s38_CLOSE.md)
**Branches:** owner works on `codenametempest14`, Shem Dumpor on `shem-dumpor`. `main` = `8670884` (Phase 3 merge). See `git log -1`.
**Status line:** run `node tools/phase-report.mjs` · progress table: `node tools/phase-report.mjs --md`
**Phase builder:** Phase 4 is built by the owner only (s37; Shem reviews).
**Working mode (CLAUDE.md, owner 2026-12-01):** autonomous inside a phase; HARD RULE 5 asks auto-pilot vs step-by-step every session (s37, s38, s39: auto-pilot). Pushes, merges to `main`, new features and scope changes always need a yes.

## Recommended model for the next session (MDL-1)
**Sonnet 5.5** for P04-03 (authentication service) and P04-03a/04 (roles, `Guard`): rule-by-rule service code with clear tests, now that the schema and hasher exist. Opus 5.5 if the session also has to settle the `ICurrentSession`/`Actor` design that the P06 host reuses. **First reply: ask auto-pilot or step-by-step (HARD RULE 5) and who builds the phase.**

## Next concrete step
**s39 done: P04-01 (migration `Accounts`: `Users` + `ThemeId`, `UserRoles`, `AuditEvents`, `SystemSettings`; NOCASE unique usernames, CHECK constraints, RESTRICT FKs, UTC on read; tested on an `Initial`-era database with rows and on a copy of the real local one) and P04-02 (`Pbkdf2PasswordHasher`, D-037, RFC 7914 vectors, NFKC, 63 ms per verify). 433/433 tests, app-smoke OK. [s39 Close Report](../phase-reports/phase-04-accounts/sessions/2026-12-03_s39_CLOSE.md).** Next, in order, test-first:
1. **P04-03** authentication service (Application): D-041 password rule, D-042 one generic message, lockout 5 failures → 15 min (`LockedUntilUtc`, admin unlock), `FailedSignIns` reset on success, rehash on `SucceededButRehash`, `LastSignInUtc`, `AuditEvents` rows (never a secret), times from `TimeProvider`. **Run one dummy `Verify` when the username is unknown** so the timing doesn't reveal which usernames exist (s39 decision 11). First-run administrator (D-038) only while `Users` is empty.
2. **P04-03a/04** `Actor`, `Permission`, `Guard.Require`, `NotAuthorizedException` + audit; role combinations Student / Teacher / Teacher + Administrator (D-007) and the last-administrator rule in the service.
3. Then P04-08 audit events, P04-06/07 backup and restore.
Carry: P05/P07 register **one shared** `ConcurrencyLimitedExecutor` (D-036) and run toolchain detection at start-up when the executor is wired in (s21). Every new migration gets the `AccountsMigrationTests` treatment (previous-era database with rows; no `DROP TABLE`/`ef_temp_` in the script). UI carry-overs (s10–s12): `/toolchains` has no sidebar row (URL only; an admin row fits in P4); the error page's database title carries the full file path; every `ErrorPage` `Fix` starts in lower case; `AppModal` has no full focus trap (dialogs arrive in P4: fix it then; the new `change-password-dialog` forced variant needs it); `Icon.razor` lists only the icons used so far. UI-GATE targets for the P4 elements are drawn when each screen is built (P04-UI-01..). Lessons: never run `pass` after a failed build (chain commands); in smoke checks wait for elements; never run `dotnet test` while the stress tool runs; `capture-templates -- shared-login` re-downloads the live Tabler/shadcn candidates: restore them with `git checkout`; a schema mutation check must edit the generated migration, not the model (a model edit trips the pending-change guard first).

## Waiting on the owner
- **Review of the s39 work:** decisions 1–11 in the [s39 Close Report](../phase-reports/phase-04-accounts/sessions/2026-12-03_s39_CLOSE.md) (esp. 2: enums stored as names with CHECK; 8: NFKC normalisation, which can't change once real hashes exist; 4: UTC on read).
- **Review of the s38 work:** the 7 agent-approved wireframe templates + 2 login states (`design/TEMPLATE_REGISTRY.md`, images under `design/templates/sections|components/<id>/approved/` and `pages/shared-login/approved/`), and decisions 1–10 in the [s38 Close Report](../phase-reports/phase-04-accounts/sessions/2026-12-03_s38_CLOSE.md) (esp. 7: EF Core base package in Application; 3: account-table actions).
- **Review of the s37 work (still open):** decisions 1–6 in the [s37 Close Report](../phase-reports/phase-04-accounts/sessions/2026-12-03_s37_CLOSE.md), D-037..D-042, `DATABASE.md`.
- **Push:** `26c9a94` (s37 record), all s38 and all s39 commits are local only (owner said "not now" at the s39 start). Ask before pushing to `codenametempest14`.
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
