# CURRENT STATE

> Overwritten at every session close. The first file read in every session (CLAUDE.md).

**Current phase:** P04 — Accounts and Persistence, **IN PROGRESS** (24/42; opened s37 2026-12-03; plan approved: [PHASE_PLAN.md](../phase-reports/phase-04-accounts/PHASE_PLAN.md), [Opening Report](../phase-reports/phase-04-accounts/PHASE_OPENING.md), brief `phase-04-brief.md`). Phase 3 is complete (tag `phase-03-complete`, PR #7 merged as `8670884`); its history is in `documentation/phase-reports/phase-03-execution-engine/` and in git (this file before s37: `5fe5c85`).
**Last session:** 2026-12-04 s51 — [close report](../phase-reports/phase-04-accounts/sessions/2026-12-04_s51_CLOSE.md) · previous: s50 — [close report](../phase-reports/phase-04-accounts/sessions/2026-12-04_s50_CLOSE.md)
**Branches:** owner works on `codenametempest14`, Shem Dumpor on `shem-dumpor`. `main` = `8670884` (Phase 3 merge). See `git log -1`.
**Status line:** run `node tools/phase-report.mjs` · progress table: `node tools/phase-report.mjs --md`
**Phase builder:** Phase 4 is built by the owner only (s37; Shem reviews).
**Working mode (CLAUDE.md, owner 2026-12-01):** HARD RULE 5 asks auto-pilot vs step-by-step every session (s37–s46: auto-pilot; s47: step-by-step; s48–s49 auto-pilot, s50 and **s51: auto-pilot**). Pushes, merges to `main`, new features and scope changes always need a yes.

## Recommended model for the next session (MDL-1)
**Opus 5.5** for the first half of P04-UI-05 (the academic tables and their delete/cascade rules); Sonnet 5.5 is fine for the screen once the service is green. **First reply: ask auto-pilot or step-by-step (HARD RULE 5) and who builds the phase.**

## Next concrete step
**s51 done:** the accounts-list badges pass contrast (Administrator primary, Teacher/Student/Active secondary, Locked danger), the accounts route is in the committed `app-contrast` scan (68 combinations, 0 failures), the UI-03 targets were re-captured (and given the "Backup and restore" sidebar row they lacked), Playwright No Mismatch 28/28, 805/805 tests; P04-F01 ticked (owner confirmed the s46–s50 reviews). [s51 Close Report](../phase-reports/phase-04-accounts/sessions/2026-12-04_s51_CLOSE.md).
Next, in order: **P04-UI-05 `admin-academic-structure`** (F-ADM-04): no academic entities, migration or service exist yet. Write the table design and cascade rules down (short), the F-ADM-04 acceptance test first, then the migration (`AccountsMigrationTests` treatment), `AcademicStructureService`, view model, then the screen from the Approved template. Then P04-UI-06, P04-UI-07. P04-F03 and P04-F06 (service only, D-040) use the same tables.
P04-F04 (F-ADM-10) still open: scheduled daily backup (missed one at next start), backup-folder ACL write-up in SECURITY.md, decide whether a `BackupRecords` table is needed.
Lesson (s51): when a sidebar row is added, re-pass every earlier page; the accounts targets lacked the s50 row and failed 28/28 until fixed.
Carry: P05/P07 register **one shared** `ConcurrencyLimitedExecutor` (D-036) and run toolchain detection at start-up when the executor is wired in (s21). Every new migration gets the `AccountsMigrationTests` treatment (previous-era database with rows; no `DROP TABLE`/`ef_temp_` in the script). The P06 host must stop serving before a restore. UI carry-overs (s10–s12): the error page's database title carries the full file path; every `ErrorPage` `Fix` starts in lower case; `Icon.razor` lists only the icons used so far. The first-run page says "at least 8 characters" as fixed text (revisit with P04-UI-07 system settings). `/dev/components` and `/dev/editor` are open without a session: close them in the shipped build (P8/P9). UI-GATE targets for the P4 elements are drawn when each screen is built. Lessons: never run `pass` after a failed build (chain commands, `set -o pipefail`); in smoke checks wait for elements; never run `dotnet test` while the stress tool runs; `capture-templates -- shared-login` re-downloads the live Tabler/shadcn candidates: restore them with `git checkout`; a schema mutation check must edit the generated migration, not the model; after restoring a mutated file touch it and rebuild; **a mutation helper must back up to a quoted path without spaces (e.g. `/tmp`), check the backup is not empty, and prove the restore with `cmp`**; since the gate, every real-window script needs a seeded account and a sign-in (`scripts/lib/app-account.mjs`); `AppButton` merges a caller's `class`. `check-readmes` lists the git-ignored `TestResults` after a test run (delete it) and the `.qodo/*` folders (not ours).

## Waiting on the owner
- **Review of the s51 work:** decisions 1–2 in the [s51 Close Report](../phase-reports/phase-04-accounts/sessions/2026-12-04_s51_CLOSE.md) (badge colours: keep the calmer set? what "confirm decisions" covered); the re-captured agent-approved targets `design/targets/teacher-account-management/*`.
- **Confirmed by the owner in s51:** the reviews of s46–s50 (all their decisions as the agent chose them, including P04-F01 ticked). Earlier: s37, s38, s41–s45.
- **Push:** the s46 commit, the s47 commits and the s48–s51 commits are local; the owner said "don't push yet" (s47). Ask before pushing to `codenametempest14` (s45 close commit is already on origin).
- Phase 3 reviews (s09–s36) were closed by the Phase 3 sign-off (s36). Still open from earlier phases:
  - **Look at the real window once:** icon, title, taskbar (P02-02 and P02-20). Run `src/AdAstra.Desktop/bin/Debug/net10.0-windows10.0.17763.0/AdAstra.exe` (after `dotnet build AdAstra.slnx`); it now opens the first-run screen on an empty database.
  - Decide whether to re-open the caveats inside ticked items (see Known issues).
  - Ask before deleting the P1 spike `tests/ui-visual/spike/`.
  - 10 held features (V1.1/Later) are revisited after the coding portion; multiple choice is deferred. The Python single-process option (s21) still needs an explicit yes before it is built.

## Known issues
- **Visual-test mode paints without the GPU (s08):** why the GPU path changed between s04 and s08 is not known, only bypassed. Normal starts keep the GPU, so the owner's real window can still look slightly different from the passes.
- **Sidebar:** links are wired (s10); Sign out is wired (s46). The active-row highlight is faint in the light themes (P02-14).
- **Seen working (s11, `/dev/components`, app-smoke in visual-test mode):** toast show/close, two toasts at once, modal open / Escape / X, spinner and skeleton drawn, alert shown. Escape failed before s11 (nothing in the dialog had focus): fixed (dialog takes focus on open). Still not seen: spinner and `Glow` *moving* (visual-test mode switches animations off). `AppModal` has a focus trap since s47 (Tab and Shift+Tab only; not tried with a screen reader). (`AppDropdown` open/close is now covered by app-smoke, s09; arrow keys inside a menu are not built.)
- **Theme switcher (s09):** driven by Playwright and seen in a screenshot, not yet used by a person in the real GPU-painted window.
- **Runner pipes (s22):** the automatic fallback trigger (named pipe creation failing) was never seen happening; only the forced fallback mode is tested.
- **`AuthenticationService` (s40), `Guard`, `ICurrentSession` (s41)** are used by the login, first-run page and gate; **`AccountAdministrationService` and `AccountManagementViewModel` (s48)** are resolved by the `/accounts` page (seen in the real window by `app-accounts`); the DI container is not validated at build time. Lesson (s41): after restoring a mutated file, `touch` it before the clean build, or MSBuild may keep the mutated output.
- **Contrast (s50, fixed s51):** the accounts list badges failed 4.5:1; Administrator now `bg-primary-lt`, Teacher/Student/Active `bg-secondary-lt`, Locked `bg-danger-lt`; `/visual/teacher-account-management/default` is in the committed `app-contrast` scan (68 combinations, 0 failures). Roles and status are still told by their words, not colour alone.
- **Flakes (s50, cause not found):** `app-backup` timed out once in 4 runs and `app-gate` failed its first-run checklist step once in 2 runs, both right after heavy runs (load is a guess).
- **Not seen (s50):** `/backup` with a screen reader; the Restore flow while a P06 host is serving (it must stop first: nothing enforces it yet); big backup files; a restore while student code runs.
- **Flake (s49):** `password-field` astra-dark gave one Mismatch (800 px, one tile) in 1 of 5 runs and Match in the other 4; cause not found.
- **Not seen (s49):** the dialog with a screen reader; the "account menu" variant of `change-password-dialog` (not built).
- **Not seen (s48):** the temporary-password Copy button (clipboard permission in WebView2), the `/accounts` page in `app-contrast`, `app-smoke --broken-db-path`, hundreds of accounts.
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
