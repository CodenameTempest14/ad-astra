# CURRENT STATE

> Overwritten at every session close. The first file read in every session (CLAUDE.md).

**Current phase:** P02 — Foundation and App Shell, **in progress** (22/50). Done this session (s03): CI green (P02-09), OPEN-08 templates, OPEN-10 target tooling, P02-15, and the engine part of P02-12 (not ticked: top-bar switcher waits for UI-11). UI-GATE component passes (P02-UI-01…) have not started.
**Last session:** 2026-12-01 s03 — [close report](../phase-reports/phase-02-foundation/sessions/2026-12-01_s03_CLOSE.md) · s02 [close](../phase-reports/phase-02-foundation/sessions/2026-12-01_s02_CLOSE.md) · [Opening Report](../phase-reports/phase-02-foundation/PHASE_OPENING.md) · [phase brief](phase-02-brief.md)
**Branches:** owner works on `codenametempest14`, Shem Dumpor on `shem-dumpor`. `main` is at the merge of pull request #2 (`4a512ba`, Phase 0 closing). Later work reaches `main` only through a reviewed pull request. All s03 work up to `448d3d7` is pushed (owner approved, 2026-12-01); the close commit may still be local (see `git status -sb`). Phase 1's pull request into `main` is still for the owner to open (Shem reviews; `gh` is not installed). See `git log -1` for the latest commit.
**Status line:** run `node tools/phase-report.mjs` · progress table: `node tools/phase-report.mjs --md`
**Phase builder:** Phase 2 is built by the owner only (confirmed s01; Shem reviews).
**Working mode (CLAUDE.md, owner 2026-12-01):** autonomous inside a phase; the owner approves the design before a phase and decides at its end. Pushes, merges to `main`, new features and scope changes always need a yes.

## Recommended model for the next session (MDL-1)
**Sonnet 5.5**: router, specimen route and the button follow the approved plan. Switch to **Opus 5.5** if the first target-vs-app comparison cannot be made to match (WebView2 vs the static target page), or if a bug survives two attempts.

## Next concrete step
1. **P02-UI-01 `button`.** (a) Add a Router to `AppRoot` and a visual-test-only specimen route `/visual/{id}/{state}` that sets `data-pass-ready` (contract in `design/targets/README.md`; keep `#title`, `#count`, `#click`, `#theme` working, `app-smoke` uses them). (b) Write `design/targets/button/default.html`, run `npm run capture-targets -- button`, and **stop: the owner approves the target against the Tabler `button` template** (then record it in `design/targets/approved.json`). (c) Build the Razor button, `npm run pass -- button`, fix every Mismatch. This also proves the tooling end to end (the one unverified item).
2. Then P02-13 (bundle Monaco locally first; the Monaco capture timeout from P01 is undiagnosed), UI-02…UI-13 one at a time (UI-GATE), P02-12 switcher in the top bar with UI-11 (remove the temporary `<select id="theme">` in `AppRoot`), P02-14 contrast scan on our own pages.
3. Carry-overs: every Razor project needs `_Imports.razor`; capture by CDP viewport emulation; the 16 px icon comes from `assets/branding/source/ad-astra-icon-16.svg`; `--visual-test` has no data to seed yet (P04/P05).
4. Delete the P1 spike `tests/ui-visual/spike/` only after asking.

## Waiting on the owner
- The pull request `codenametempest14` → `main` for Phase 1 (owner opens it on GitHub, Shem reviews).
- Review of the s01–s03 decisions (Close Reports) and D-025…D-032 in DECISIONS.md.
- **Decide: Tabler icons.** The bundled Tabler CSS has no icon font and the templates use icons; say whether to bundle `@tabler/icons-webfont` or inline SVGs (needed before components with icons).
- **Look at the real window once:** icon, title, taskbar (P02-02 and P02-20). Run `src/AdAstra.Desktop/bin/Debug/net10.0-windows10.0.17763.0/AdAstra.exe` (after `dotnet build AdAstra.slnx`).
- Decide whether to re-open the three caveats inside ticked items (Close Reports, "Unverified changes").
- Shem's GitHub username and collaborator access.
- 10 held features (V1.1/Later) are revisited after the coding portion; multiple choice is deferred.

## Known issues
- **Unverified (s03):** `pass` has never produced a real Match (proved with `button`); the theme choice surviving an app restart has not been seen.
- **Caveats inside ticked items:** P02-10 (harness firing the Stop hook not yet seen), OPEN-09 (a real browser crash was never reproduced; the exit-code path was only exercised by a bug), P02-02 (icon on the real window and taskbar not seen by the agent), P02-03 (log flush on a normal exit not exercised).
- Monaco playground capture timed out (`networkidle` and `load`) since 2026-12-01; the committed Monaco images are unchanged. Not diagnosed. Matters for P02-13 (Monaco is bundled locally in this phase).
- `theme-check` does not cover the authored wireframes.
- Re-running `npm run capture-templates -- <id>` overwrites committed template images from the live demo sites; restore unintended changes with `git checkout -- <file>` (see phase-01-brief.md).
- `check-readmes` still lists `.qodo/`, `.qodo/agents`, `.qodo/workflows` (owner said to leave them). A `TestResults/` folder can appear after `dotnet test` (git-ignored; remove it or the README check lists it).
- The `ADASTRA_DATA_FOLDER` variable redirects all app data (needed by tests); revisit in Phase 8 hardening.
- Tooling note: in this environment, bash heredocs containing backslashes mangle `\n`; write such files with the Write/Edit tools.

## Decisions so far (all in DECISIONS.md)
D-001…D-006 setup · D-007 admin = teacher + admin role · D-008 classroom network in V1 · D-009 no multiple choice yet · D-010 integrity = evidence + flags · D-011 free Run on visible tests · D-012 partial credit by weight · D-013 auto-submit at zero · D-014 practical isolation · D-015 screen sizes · D-016 keep per term · D-018 51 features approved, 10 held · D-019 exports .xlsx and .csv · D-020 multiple themes · D-021 two people, own-branch pushes · D-022 themes approved, collaboration agreed · D-023 fonts Inter + JetBrains Mono · D-024 logo direction D1 (amended s03) · **D-025 logging (Serilog behind ILogger) · D-026 settings JSON · D-027 EF Core + SQLite · D-028 xUnit v3 on Microsoft.Testing.Platform · D-029 Tabler bundled, no Tabler JS · D-030 TimeProvider · D-031 native dark title bar · D-032 UI-GATE target images.** (s03 added no D-numbers; its decisions are in its Close Report.) New feature approved earlier: F-ADM-17 term-end backup reminder.

## Parking lot (out of scope — not being pursued)
- `teacher-assessment-preview` template: planned to reuse `student-coding-workspace` with a preview banner; confirm in P05.
- PDF reports (not chosen in D-019).
- `dev-ai-assistant` page / AI diagnostic assistant (P08-07): parked by the owner (P01-CLOSE-01, 2026-12-01 s03). Not in FEATURES.md; needs owner approval and a privacy decision before any template or build.
- Slider (`.form-range`) track contrast: checked as a component in Phase 2.
- Theme choice is stored per Windows user until accounts exist; **P04 needs a checklist line to move it onto the account row** (add when P04 opens).
