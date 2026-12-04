# CURRENT STATE

> Overwritten at every session close. The first file read in every session (CLAUDE.md).

**Current phase:** P04 — Accounts and Persistence, **IN PROGRESS** (19/40; opened s37 2026-12-03; plan approved: [PHASE_PLAN.md](../phase-reports/phase-04-accounts/PHASE_PLAN.md), [Opening Report](../phase-reports/phase-04-accounts/PHASE_OPENING.md), brief `phase-04-brief.md`). Phase 3 is complete (tag `phase-03-complete`, PR #7 merged as `8670884`); its history is in `documentation/phase-reports/phase-03-execution-engine/` and in git (this file before s37: `5fe5c85`).
**Last session:** 2026-12-04 s45 — [close report](../phase-reports/phase-04-accounts/sessions/2026-12-04_s45_CLOSE.md) · previous: s44 — [close report](../phase-reports/phase-04-accounts/sessions/2026-12-04_s44_CLOSE.md)
**Branches:** owner works on `codenametempest14`, Shem Dumpor on `shem-dumpor`. `main` = `8670884` (Phase 3 merge). See `git log -1`.
**Status line:** run `node tools/phase-report.mjs` · progress table: `node tools/phase-report.mjs --md`
**Phase builder:** Phase 4 is built by the owner only (s37; Shem reviews).
**Working mode (CLAUDE.md, owner 2026-12-01):** autonomous inside a phase; HARD RULE 5 asks auto-pilot vs step-by-step every session (s37–s45: auto-pilot). Pushes, merges to `main`, new features and scope changes always need a yes.

## Recommended model for the next session (MDL-1)
**Sonnet 5.5** for the first-run screen / start-up gate or P04-UI-03 (account management). Opus 5.5 only if the gate changes how the app starts in a way that needs a design rethink. **First reply: ask auto-pilot or step-by-step (HARD RULE 5) and who builds the phase.**

## Next concrete step
**s45 done: P04-UI-02** (`shared-login`: `LoginViewModel`, `LoginPanel`, route `/login`; 3 targets agent-approved, Playwright No Mismatch 0 px; 596/596 tests; `npm run app-login` signs in through the real window and the window takes the account theme). [s45 Close Report](../phase-reports/phase-04-accounts/sessions/2026-12-04_s45_CLOSE.md). **First ask the owner the two open questions (Close Report):**
1. Nothing sends a signed-out person to `/login` and the shell still shows the placeholder "Sample Teacher" (`AppShell.razor`): add a start-up gate and wire `SidebarUser` / Sign out to `ICurrentSession`? (changes how the app starts: needs a yes)
2. A fresh install has no account and no screen creates the first administrator (D-038, template state `first-run`): add a checklist item "P04-UI-02b first-run screen" before the gate?
Then, in order, test-first: the first-run screen + gate (if yes), P04-UI-03 `teacher-account-management` (+ create/edit and reset-password dialogs; the forced `change-password-dialog` needs `AppModal`'s focus trap; the login already reports `SignedInMustChangePassword`), P04-UI-04 `teacher-backup-restore` (calls `IBackupService`). Account create / reset-password / list service methods come with P04-UI-03 / P04-F01 (all through `Guard`); when reset-password and import exist, add them to `SecretLeakTests.RunEveryAccountOperation`.
P04-F04 (F-ADM-10): scheduled daily backup (missed one at next start), backup-folder ACL write-up in SECURITY.md, decide whether a `BackupRecords` table is needed.
Carry: P05/P07 register **one shared** `ConcurrencyLimitedExecutor` (D-036) and run toolchain detection at start-up when the executor is wired in (s21). Every new migration gets the `AccountsMigrationTests` treatment (previous-era database with rows; no `DROP TABLE`/`ef_temp_` in the script). The P06 host must stop serving before a restore. UI carry-overs (s10–s12): `/toolchains` has no sidebar row (URL only; an admin row fits in P4); the error page's database title carries the full file path; every `ErrorPage` `Fix` starts in lower case; `AppModal` has no full focus trap (dialogs arrive in P4: fix it then; the new `change-password-dialog` forced variant needs it); `Icon.razor` lists only the icons used so far. UI-GATE targets for the P4 elements are drawn when each screen is built (P04-UI-01..). Lessons: never run `pass` after a failed build (chain commands); in smoke checks wait for elements; never run `dotnet test` while the stress tool runs; `capture-templates -- shared-login` re-downloads the live Tabler/shadcn candidates: restore them with `git checkout`; a schema mutation check must edit the generated migration, not the model; after restoring a mutated file touch it and rebuild. New: `AppButton` merges a caller's `class` (s45). `check-readmes` lists the git-ignored `TestResults` after a test run (delete it) and the `.qodo/*` folders (not ours). A mutation helper must restore the file even when the mutant does not build.

## Waiting on the owner
- **Review of the s45 work:** decisions 1–8 in the [s45 Close Report](../phase-reports/phase-04-accounts/sessions/2026-12-04_s45_CLOSE.md); the agent-approved targets `design/targets/shared-login/*.png`; the two questions (start-up gate; first-run screen).
- Reviews s37, s38, s41–s44 were all confirmed by the owner (s45).
- **Push:** s45 close commit is local; ask the owner before pushing to `codenametempest14` (the owner approved the s44 push at the start of s45).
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
- **`AuthenticationService` (s40), `Guard`, `AccountAdministrationService`, `ICurrentSession` (s41)** are registered in DI but not resolved by any screen yet (first use: login page, P04-UI-02); the DI container is not validated at build time. Lesson (s41): after restoring a mutated file, `touch` it before the clean build, or MSBuild may keep the mutated output.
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
