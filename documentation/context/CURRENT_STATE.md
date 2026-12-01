# CURRENT STATE

> Overwritten at every session close. The first file read in every session (CLAUDE.md).

**Current phase:** P02 — Foundation and App Shell, **in progress** (15/50). The owner approved the phase plan on 2026-12-01 (plan mode). Skeleton items P02-01…07 are done; UI-GATE work has not started.
**Last session:** 2026-12-01 s01 — [close report](../phase-reports/phase-02-foundation/sessions/2026-12-01_s01_CLOSE.md) · [Opening Report](../phase-reports/phase-02-foundation/PHASE_OPENING.md) · [phase brief](phase-02-brief.md)
**Branches:** owner works on `codenametempest14`, Shem Dumpor on `shem-dumpor`. `main` is at the merge of pull request #2 (`4a512ba`, Phase 0 closing). Later work reaches `main` only through a reviewed pull request. **`codenametempest14` is 10 local commits ahead of origin: not pushed** (needs the owner's yes). Phase 1's pull request into `main` is still for the owner to open (Shem reviews; `gh` is not installed). See `git log -1` for the latest commit.
**Status line:** run `node tools/phase-report.mjs` · progress table: `node tools/phase-report.mjs --md`
**Phase builder:** Phase 2 is built by the owner only (confirmed s01; Shem reviews).
**Working mode (CLAUDE.md, owner 2026-12-01):** autonomous inside a phase; the owner approves the design before a phase and decides at its end. Pushes, merges to `main`, new features and scope changes always need a yes.

## Recommended model for the next session (MDL-1)
**Sonnet 5.5**: P02-08…15 follow the approved plan and are routine building. Switch to **Opus 5.5** if the first target-image comparison cannot be made to match (rendering differences between the target page and the app), or if a bug survives two attempts.

## Next concrete step
1. **P02-08 visual-test mode** (`--visual-test`: seeded data, frozen clock through `TimeProvider` (D-030), fixed 1366×768 viewport, animations off, CDP port on). Start with a test for the frozen clock.
2. Then in order: P02-09 GitHub Actions (windows-latest: build + `dotnet test --solution AdAstra.slnx`), P02-10 Stop hook running `dotnet test --filter-trait "Category=Fast"` (check the exact xunit v3 filter syntax first), P02-11 CLAUDE.md commands (build/test/run/`app-smoke`/`dotnet dotnet-ef`).
3. Then bundle Tabler CSS 1.7.1 and the Inter and JetBrains Mono fonts into `AdAstra.UI/wwwroot` (D-029, D-023, licences into `THIRD_PARTY_NOTICES.md`), the theme engine (P02-12 `tools/build-themes.mjs`, 13, 15), the OPEN-08 templates (`shell-title-bar`, `shell-status-bar`) and the target tooling (`capture-targets`, `pass`, registry "Target" column). Then `npm run pass` for the first component (P02-UI-01 `button`).
4. Carry-overs: every Razor project needs `_Imports.razor`; capture by CDP viewport emulation (`tests/ui-visual/spike/README.md`); the 16 px icon comes from `assets/branding/source/ad-astra-icon-16.svg`.
5. Delete the P1 spike `tests/ui-visual/spike/` only after asking (it is kept as a reference until the real app has its own pass script).

## Waiting on the owner
- **Push approval** for `codenametempest14` (10 local commits).
- The pull request `codenametempest14` → `main` for Phase 1 (owner opens it on GitHub, Shem reviews).
- Review of the s01 decisions (Close Report) and D-025…D-032 in DECISIONS.md.
- **Look at the real window once:** icon, title, taskbar (P02-02 and P02-20). Run `src/AdAstra.Desktop/bin/Debug/net10.0-windows10.0.17763.0/AdAstra.exe` (after `dotnet build AdAstra.slnx`).
- Decide whether to re-open the three caveats inside ticked items (Close Report, "Unverified changes").
- Shem's GitHub username and collaborator access.
- 10 held features (V1.1/Later) are revisited after the coding portion; multiple choice is deferred.

## Known issues
- **Caveats inside ticked items:** OPEN-09 (a real browser crash was never reproduced; the exit-code path was only exercised by a bug), P02-02 (icon on the real window and taskbar not seen by the agent), P02-03 (log flush on a normal exit not exercised).
- Monaco playground capture timed out (`networkidle` and `load`) since 2026-12-01; the committed Monaco images are unchanged. Not diagnosed. Matters for P02-13 (Monaco is bundled locally in this phase).
- `theme-check` does not cover the authored wireframes.
- Re-running `npm run capture-templates -- <id>` overwrites committed template images from the live demo sites; restore unintended changes with `git checkout -- <file>` (see phase-01-brief.md).
- `check-readmes` still lists `.qodo/`, `.qodo/agents`, `.qodo/workflows` (owner said to leave them). A `TestResults/` folder can appear after `dotnet test` (git-ignored; remove it or the README check lists it).
- The `ADASTRA_DATA_FOLDER` variable redirects all app data (needed by tests); revisit in Phase 8 hardening.
- Tooling note: in this environment, bash heredocs containing backslashes mangle `\n`; write such files with the Write/Edit tools.

## Decisions so far (all in DECISIONS.md)
D-001…D-006 setup · D-007 admin = teacher + admin role · D-008 classroom network in V1 · D-009 no multiple choice yet · D-010 integrity = evidence + flags · D-011 free Run on visible tests · D-012 partial credit by weight · D-013 auto-submit at zero · D-014 practical isolation · D-015 screen sizes · D-016 keep per term · D-018 51 features approved, 10 held · D-019 exports .xlsx and .csv · D-020 multiple themes · D-021 two people, own-branch pushes · D-022 themes approved, collaboration agreed · D-023 fonts Inter + JetBrains Mono · D-024 logo direction D1 (amended s03) · **D-025 logging (Serilog behind ILogger) · D-026 settings JSON · D-027 EF Core + SQLite · D-028 xUnit v3 on Microsoft.Testing.Platform · D-029 Tabler bundled, no Tabler JS · D-030 TimeProvider · D-031 native dark title bar · D-032 UI-GATE target images.** New feature approved earlier: F-ADM-17 term-end backup reminder.

## Parking lot (out of scope — not being pursued)
- `teacher-assessment-preview` template: planned to reuse `student-coding-workspace` with a preview banner; confirm in P05.
- PDF reports (not chosen in D-019).
- `dev-ai-assistant` page / AI diagnostic assistant (P08-07): parked by the owner (P01-CLOSE-01, 2026-12-01 s03). Not in FEATURES.md; needs owner approval and a privacy decision before any template or build.
- Slider (`.form-range`) track contrast: checked as a component in Phase 2.
- Theme choice is stored per Windows user until accounts exist; **P04 needs a checklist line to move it onto the account row** (add when P04 opens).
