# CURRENT STATE

> Overwritten at every session close. The first file read in every session (CLAUDE.md).

**Current phase:** P02 — Foundation and App Shell, **in progress** (39/50). s12 (auto-pilot, Sonnet 5.5): UI-14 `shared-toolchain-status` passed (4 themes) and ticked (`ToolchainTable`, page `/toolchains` with no sidebar row, `NavCatalog.FindPage`, `ToolchainService` now registered in the app); UI-15 `shared-error-page` passed (4 themes x 2 states) and ticked (`ErrorPage`, Not Found page, and a start-up database failure now shows the error page in the window instead of a message box + exit; seen in the real app with `--broken-db`). s11 (auto-pilot, Sonnet 5.5): UI-13 `shared-startup-splash` passed (0 px, 4 themes) and ticked (`StartupSplash` + static splash in `index.html`); test-only page `/dev/components` added and driven by app-smoke (toast, modal, spinner, skeleton, alert); app-smoke found that Escape did not close `AppModal`: fixed. s10 (auto-pilot, Sonnet 5.5): UI-12 `shell-content-area` passed (0 px, 4 themes) and ticked; the shell layout (`AppShell`/`ShellLayout`: sidebar + top bar + content, routing, `NavCatalog` rows, `ToastHost` inside) replaces `Home.razor`; app-smoke walks all five sidebar rows. s09 (auto-pilot): UI-11 `shell-top-bar` passed (0 px) and ticked; P02-12 ticked (theme switcher in the top bar, temporary `<select>` removed, choice survives a restart); two `pass.mjs` faults fixed (missing specimen now a Mismatch; emulation before the first navigation), all 13 elements re-passed. s08 (auto-pilot): UI-10 `shell-navigation-sidebar` passed and ticked; the drift of `button`/`card`/`form-controls` was fixed (visual-test mode now paints without the GPU; all 12 elements re-passed, 11 at 0 px). s07 (auto-pilot): UI-09 `empty-state`, `loading-indicator`, `alert-validation` passed and ticked; data-table reverted to the original design at the owner's request. s06 (auto-pilot): UI-07 `modal-dialog` and UI-08 `dropdown` passed and ticked. s05: UI-05 `status-badge`, UI-06 `toast` (single-toast target). Earlier: UI-01..04 and P02-13 passed in s04.
**Last session:** 2026-12-02 s12 — [close report](../phase-reports/phase-02-foundation/sessions/2026-12-02_s12_CLOSE.md) · s11 [close](../phase-reports/phase-02-foundation/sessions/2026-12-02_s11_CLOSE.md) · s10 [close](../phase-reports/phase-02-foundation/sessions/2026-12-02_s10_CLOSE.md) · s09 [close](../phase-reports/phase-02-foundation/sessions/2026-12-01_s09_CLOSE.md) · s08 [close](../phase-reports/phase-02-foundation/sessions/2026-12-01_s08_CLOSE.md) · s07 [close](../phase-reports/phase-02-foundation/sessions/2026-12-01_s07_CLOSE.md) · s06 [close](../phase-reports/phase-02-foundation/sessions/2026-12-01_s06_CLOSE.md) · s05 [close](../phase-reports/phase-02-foundation/sessions/2026-12-01_s05_CLOSE.md) · s04 [close](../phase-reports/phase-02-foundation/sessions/2026-12-01_s04_CLOSE.md) · s03 [close](../phase-reports/phase-02-foundation/sessions/2026-12-01_s03_CLOSE.md) · [Opening Report](../phase-reports/phase-02-foundation/PHASE_OPENING.md) · [phase brief](phase-02-brief.md)
**Branches:** owner works on `codenametempest14`, Shem Dumpor on `shem-dumpor`. `main` is at the merge of pull request #2 (`4a512ba`, Phase 0 closing). Later work reaches `main` only through a reviewed pull request. Everything up to the s09 close is pushed (owner approved, 2026-12-02 s10); the s10 commits were on origin when s11 began; everything up to the s12 close (`6cd33a8`) is pushed (owner approved, 2026-12-02 s12). Phase 1's pull request into `main` is still for the owner to open (Shem reviews; `gh` is not installed). See `git log -1` for the latest commit.
**Status line:** run `node tools/phase-report.mjs` · progress table: `node tools/phase-report.mjs --md`
**Phase builder:** Phase 2 is built by the owner only (confirmed s01; Shem reviews).
**Working mode (CLAUDE.md, owner 2026-12-01):** autonomous inside a phase; the owner approves the design before a phase and decides at its end. Pushes, merges to `main`, new features and scope changes always need a yes.

## Recommended model for the next session (MDL-1)
**Sonnet 5.5** for P02-14 (contrast scan) and the remaining Phase 2 items (P02-21, P02-22, phase checks); Opus 5.5 only if the contrast scan turns into theme-colour redesign. **First reply: ask auto-pilot or step-by-step (HARD RULE 5 in CLAUDE.md).**

## Next concrete step
0. **Lessons:** (s08) pass drift came from GPU painting, not layout; `--visual-test` runs WebView2 with `--disable-gpu`. If a pass drifts again, probe boxes over CDP before changing a target. (s09) **Never run `pass` after a failed build**: chain commands so a build error stops them. Blazor re-renders after a round trip: in smoke checks, wait for elements, never read the page at once. (s10) A parameterless component serving several routes is **reused** by Blazor and never gets `OnParametersSet`: subscribe to `NavigationManager.LocationChanged` (as `SectionPage` and `ShellLayout` do).
1. ~~UI-05..UI-15~~ (all element passes done). Next: P02-14 contrast scan (toast close "X", skeleton bars, sidebar active row look faint in the light themes; run it on the new pages too), then the remaining unticked P02 items (read the checklist: P02-21 database init errors by breaking the path, P02-22 hide a toolchain, phase-close checks). Per element lessons above still apply.
2. **Done (s11):** `/dev/components` (visual-test mode only, URL-only) shows `ToastHost`, `AppModal`, `AppSpinner`, skeleton, `AppAlert`; app-smoke checks them. Not yet seen moving: spinner and `Glow` (animations are off in visual-test mode). `AppModal` still has no full focus trap.
3. **s12:** `/toolchains` has no sidebar row or top-bar link (URL only); decide how people reach it. The error page's database title carries the full file path (P02-05 text): owner may want it moved into the "why" line. Every `ErrorPage` `Fix` must start in lower case (the component adds "What to do:").
3b. The shell runs as a placeholder "Sample Teacher" with only the Teacher rows (`NavCatalog`, `ShellRole`); sidebar links work, Sign out is not wired. The Not Found page has no shell. Administrator rows arrive with the Admin Console; roles with accounts in P04.
4. Carry-overs: `Icon.razor` lists only the icons used so far (add a line per icon, MIT Tabler Icons); the pass is visual only, so add behaviour tests where a component has logic.
5. Delete the P1 spike `tests/ui-visual/spike/` only after asking.

## Waiting on the owner
- **Review of the s12 work:** `shared-toolchain-status` and `shared-error-page` target approvals (agent, auto-pilot) and s12 decisions 1-7 (Close Report), esp. decision 5 (start-up failure no longer exits).
- **Review of the s11 work:** `shared-startup-splash` target approval (agent, auto-pilot) and s11 decisions 1–6 (Close Report).
- **Review of the s10 work:** `shell-content-area` target approval (agent, auto-pilot) and s10 decisions 1–8 (Close Report).
- ~~Review of the s09 work~~ and ~~push of the s09 commits~~: push done at the start of s10 (owner approved); the review of the `shell-top-bar` approval and s09 decisions 1–7 still stands unless the owner says it is confirmed.
- ~~s05 + s06 target approvals~~ confirmed by the owner (s06). s05/s06 commits were pushed (3567cc3).
- ~~data-table stretch~~ approved in s06, then **reverted to the original design at the owner's request (s07)**.
- ~~Review of the s08 work~~ (sidebar approval + decisions 1–7, incl. `--disable-gpu` in visual-test mode): confirmed by the owner (s08). ~~Push of the s08 commits~~ done.
- ~~Review the three s07 target approvals~~ (empty-state, loading-indicator, alert-validation): confirmed by the owner (s08).
- ~~Push of the s06/s07 commits~~ done (origin was up to date at the start of s08).
- ~~`data-table` target approval~~: confirmed by the owner (s06), and the reverted original design confirmed (s08).
- Push of the s04 close commit to `codenametempest14` (asked at the end of the session).
- The pull request `codenametempest14` → `main`: owner said yes (s06); `gh` is not installed, so the owner opens it via the GitHub compare link; Shem reviews.
- ~~Review of D-025…D-033~~ approved by the owner (s06).
- **Look at the real window once:** icon, title, taskbar (P02-02 and P02-20). Run `src/AdAstra.Desktop/bin/Debug/net10.0-windows10.0.17763.0/AdAstra.exe` (after `dotnet build AdAstra.slnx`).
- Decide whether to re-open the three caveats inside ticked items (Close Reports, "Unverified changes").
- Shem's GitHub username and collaborator access.
- 10 held features (V1.1/Later) are revisited after the coding portion; multiple choice is deferred.

## Known issues
- **Visual-test mode paints without the GPU (s08):** why the GPU path changed between s04 and s08 is not known, only bypassed. Normal starts keep the GPU, so the owner's real window can still look slightly different from the passes.
- **Sidebar:** links are wired (s10); Sign out is not. The active-row highlight is faint in the light themes (P02-14).
- **Seen working (s11, `/dev/components`, app-smoke in visual-test mode):** toast show/close, two toasts at once, modal open / Escape / X, spinner and skeleton drawn, alert shown. Escape failed before s11 (nothing in the dialog had focus): fixed (dialog takes focus on open). Still not seen: spinner and `Glow` *moving* (visual-test mode switches animations off). `AppModal` still has no full focus trap (Tab can leave it). (`AppDropdown` open/close is now covered by app-smoke, s09; arrow keys inside a menu are not built.)
- **Theme switcher (s09):** driven by Playwright and seen in a screenshot, not yet used by a person in the real GPU-painted window.
- **Unverified:** none counted. Still true: the Playwright passes are visual only (no behaviour tested for most components); the Monaco web worker was never seen running. Card once failed its first navigation (cause unknown; `pass` now retries once).
- **Caveats inside ticked items:** P02-10 (harness firing the Stop hook not yet seen), OPEN-09 (a real browser crash was never reproduced; the exit-code path was only exercised by a bug), P02-02 (icon on the real window and taskbar not seen by the agent), P02-03 (log flush on a normal exit not exercised).
- Monaco playground capture timed out (`networkidle` and `load`) since 2026-12-01; the committed Monaco images are unchanged. Not diagnosed. Matters for P02-13 (Monaco is bundled locally in this phase).
- `theme-check` does not cover the authored wireframes.
- Re-running `npm run capture-templates -- <id>` overwrites committed template images from the live demo sites; restore unintended changes with `git checkout -- <file>` (see phase-01-brief.md).
- `check-readmes` still lists `.qodo/`, `.qodo/agents`, `.qodo/workflows` (owner said to leave them). A `TestResults/` folder can appear after `dotnet test` (git-ignored; remove it or the README check lists it).
- The `ADASTRA_DATA_FOLDER` variable redirects all app data (needed by tests); revisit in Phase 8 hardening.
- Tooling note: in this environment, bash heredocs containing backslashes mangle `\n`; write such files with the Write/Edit tools.

## Decisions so far (all in DECISIONS.md)
D-001…D-006 setup · D-007 admin = teacher + admin role · D-008 classroom network in V1 · D-009 no multiple choice yet · D-010 integrity = evidence + flags · D-011 free Run on visible tests · D-012 partial credit by weight · D-013 auto-submit at zero · D-014 practical isolation · D-015 screen sizes · D-016 keep per term · D-018 51 features approved, 10 held · D-019 exports .xlsx and .csv · D-020 multiple themes · D-021 two people, own-branch pushes · D-022 themes approved, collaboration agreed · D-023 fonts Inter + JetBrains Mono · D-024 logo direction D1 (amended s03) · **D-025 logging (Serilog behind ILogger) · D-026 settings JSON · D-027 EF Core + SQLite · D-028 xUnit v3 on Microsoft.Testing.Platform · D-029 Tabler bundled, no Tabler JS · D-030 TimeProvider · D-031 native dark title bar · D-032 UI-GATE target images · D-033 icons as inline SVG via one `Icon` component.** (s04 decisions beyond D-033 are in its Close Report.) New feature approved earlier: F-ADM-17 term-end backup reminder.

## Parking lot (out of scope — not being pursued)
- `teacher-assessment-preview` template: planned to reuse `student-coding-workspace` with a preview banner; confirm in P05.
- PDF reports (not chosen in D-019).
- `dev-ai-assistant` page / AI diagnostic assistant (P08-07): parked by the owner (P01-CLOSE-01, 2026-12-01 s03). Not in FEATURES.md; needs owner approval and a privacy decision before any template or build.
- Slider (`.form-range`) track contrast: checked as a component in Phase 2.
- Theme choice is stored per Windows user until accounts exist; **P04 needs a checklist line to move it onto the account row** (add when P04 opens).
