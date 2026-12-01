# CURRENT STATE

> Overwritten at every session close. The first file read in every session (CLAUDE.md).

**Current phase:** P02 — Foundation and App Shell, **in progress** (28/50). s05 (auto-pilot): UI-05 `status-badge` passed and ticked. **UI-06 `toast` is built but its Playwright pass fails (0.67-1.22 %, limit 0.5 %) and is NOT ticked; UI-GATE: no element after it is started.** Earlier: UI-01..04 and P02-13 passed in s04.
**Last session:** 2026-12-01 s05 — [close report](../phase-reports/phase-02-foundation/sessions/2026-12-01_s05_CLOSE.md) · s04 [close](../phase-reports/phase-02-foundation/sessions/2026-12-01_s04_CLOSE.md) · s03 [close](../phase-reports/phase-02-foundation/sessions/2026-12-01_s03_CLOSE.md) · [Opening Report](../phase-reports/phase-02-foundation/PHASE_OPENING.md) · [phase brief](phase-02-brief.md)
**Branches:** owner works on `codenametempest14`, Shem Dumpor on `shem-dumpor`. `main` is at the merge of pull request #2 (`4a512ba`, Phase 0 closing). Later work reaches `main` only through a reviewed pull request. All s03 work up to `448d3d7` is pushed (owner approved, 2026-12-01); the close commit may still be local (see `git status -sb`). Phase 1's pull request into `main` is still for the owner to open (Shem reviews; `gh` is not installed). See `git log -1` for the latest commit.
**Status line:** run `node tools/phase-report.mjs` · progress table: `node tools/phase-report.mjs --md`
**Phase builder:** Phase 2 is built by the owner only (confirmed s01; Shem reviews).
**Working mode (CLAUDE.md, owner 2026-12-01):** autonomous inside a phase; the owner approves the design before a phase and decides at its end. Pushes, merges to `main`, new features and scope changes always need a yes.

## Recommended model for the next session (MDL-1)
**Sonnet 5.5** if the toast is fixed with a single-toast target; **Opus 5.5** if the owner wants the fractional-layout cause dug out. **First reply: ask auto-pilot or step-by-step (HARD RULE 5 in CLAUDE.md).**

## Next concrete step
0. **Resolve the UI-06 `toast` mismatch** (owner picks): (a) target with one toast (recommended), (b) dig into the 125 % scaling layout with Opus, (c) raise the limit for this element. Then `npm run pass -- toast --session s06`, tick. Cause so far (hypothesis): the app's fractional layout (toast 86.9 px vs 87.5, 0.4 px right shift) accumulates over stacked toasts. See the s05 Close Report.
1. ~~UI-05 `status-badge`~~ (done), then UI-07 `modal-dialog`, UI-08 `dropdown`, UI-09 `empty-state` + `loading-indicator` + `alert-validation`, one at a time (UI-GATE). Per element: write `design/targets/<id>/default.html` (copy the Approved template's markup, our content), `npm run capture-targets -- <id>`, **target approval** (the owner's rule: s04 the owner approved the first three, then delegated data-table to the agent; ask which applies), add the Razor component and a case in `Pages/VisualSpecimen.razor` with a `Pages/Specimens/*` copy of the target, `npm run pass -- <id> --session sNN`, tick, `npm run registry`, commit.
2. Then the shell: UI-10 sidebar, UI-11 top bar (**also P02-12 switcher: remove the temporary `<select id="theme">` in `Pages/Home.razor`**), UI-12 content area, UI-13 splash; P02-14 contrast scan on our own pages.
3. Carry-overs: `Icon.razor` lists only chevron-left/right (add a line per icon, MIT Tabler Icons); a component with a named child (Footer) needs its body wrapped in `<ChildContent>`; the pass is visual only, so add behaviour tests where a component has logic (`Pagination` gaps, form binding).
4. Delete the P1 spike `tests/ui-visual/spike/` only after asking.

## Waiting on the owner
- **s05: choose the toast option (a/b/c above)**, and confirm or reject the agent's approvals of the `status-badge` and `toast` targets. Nothing from s05 is pushed (commits `d7e39b3`, `e539470` and the close commit are local).
- **Tell me about the docked data-table** (window size, theme, how opened, rebuilt exe?) or say revert it.
- **Review the s04 Close Report decisions and confirm or reject the `data-table` target approval** (made by the agent under your delegation; `approved.json`).
- Push of the s04 close commit to `codenametempest14` (asked at the end of the session).
- The pull request `codenametempest14` → `main` for Phase 1 (owner opens it on GitHub, Shem reviews).
- Review of D-025…D-033 in DECISIONS.md.
- **Look at the real window once:** icon, title, taskbar (P02-02 and P02-20). Run `src/AdAstra.Desktop/bin/Debug/net10.0-windows10.0.17763.0/AdAstra.exe` (after `dotnet build AdAstra.slnx`).
- Decide whether to re-open the three caveats inside ticked items (Close Reports, "Unverified changes").
- Shem's GitHub username and collaborator access.
- 10 held features (V1.1/Later) are revisited after the coding portion; multiple choice is deferred.

## Known issues
- **Unverified (s04, counts 1): the stretched data-table showed about 7 px under the card in the owner's real window; the test window measures 31.8 px. Not reproduced (see the Close Report addendum). Ask the owner how the window was opened and its size, or `git revert 63166a9` to drop the stretch.** Also: the Playwright passes are visual only (no behaviour tested for the new components); the Monaco web worker was never seen running; the theme choice surviving an app restart has not been seen. Card once failed its first navigation (cause unknown; `pass` now retries once).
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
