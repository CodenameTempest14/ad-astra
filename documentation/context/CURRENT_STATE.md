# CURRENT STATE

> Overwritten at every session close. The first file read in every session (CLAUDE.md).

**Current phase:** P02 — Foundation and App Shell. **Not opened yet.** Phase 1 was signed off by the owner on 2026-12-01 (s03), and tag `phase-01-complete` marks it. Phase 2 starts only with the owner: plan mode, then the owner approves the phase plan (CLAUDE.md working mode).
**Last session:** 2026-12-01 s03 (Phase 1 close) — [close report](../phase-reports/phase-01-design-system/sessions/2026-12-01_s03_CLOSE.md) · [Phase 1 Closing Report](../phase-reports/phase-01-design-system/PHASE_CLOSING.md)
**Branches:** owner works on `codenametempest14`, Shem Dumpor on `shem-dumpor`. `main` is at the merge of pull request #2 (`4a512ba`, Phase 0 closing). Later work reaches `main` only through a reviewed pull request. Phase 1 is closed, so the owner can now open the pull request `codenametempest14` → `main` (Shem reviews; `gh` is not installed). See `git log -1` for the latest commit, and the s03 Close Report for whether the s03 work and the tag are pushed.
**Status line:** run `node tools/phase-report.mjs` · progress table: `node tools/phase-report.mjs --md`
**Phase builder:** Phase 1 was built by the owner only (confirmed s03; Shem reviews; he pushes only when the owner asks). Ask again for Phase 2 at the start of the next session.
**Working mode (CLAUDE.md, owner 2026-12-01):** autonomous inside a phase; the owner approves the design before a phase and decides at its end. Pushes, merges to `main`, new features and scope changes always need a yes.

## Recommended model for the next session (MDL-1)
**Opus 5.5**: the next session designs the Phase 2 plan, which is the real solution's architecture (projects, logging, settings, SQLite, the shell), and it has to settle the UI-GATE comparison method (P02-OPEN-10). Those are hard design decisions that later phases depend on. Once the plan is approved and the work is routine building, Sonnet 5.5 is enough.

## Next concrete step
1. **Phase 2 opening, in plan mode:** read `documentation/phases/phase-02-foundation.md` and MASTER-PLAN §8 and §13 Phase 2 (the brief names the sections). Present the phase plan: scope, templates (P2: 3 pages, 3 shell sections, 12 components, plus the deferred `shell-title-bar` and `shell-status-bar`), and the design decisions. Wait for the owner's approval.
2. The plan must answer **P02-OPEN-10**: how a real screen is compared with a template whose content differs (likely an Ad Astra target image per screen).
3. Early in Phase 2: **P02-OPEN-09** fix `theme-check` (crash must fail the run; must not overwrite committed captures).
4. Carry-overs: every Razor project needs `_Imports.razor`; capture by CDP viewport emulation (`tests/ui-visual/spike/README.md`); the 16 px icon comes from `assets/branding/source/ad-astra-icon-16.svg`.

## Waiting on the owner
- Push of the s03 commits and the tag `phase-01-complete` to `codenametempest14` (if not done in s03; see its Close Report).
- The pull request `codenametempest14` → `main` for Phase 1 (owner opens it on GitHub, Shem reviews).
- Approval of the Phase 2 plan (next session).
- Review of the s01, s02 and s03 decisions listed in their Close Reports.
- Shem's GitHub username and collaborator access.
- 10 held features (V1.1/Later) are revisited after the coding portion; multiple choice is deferred.

## Known issues
- `npm run theme-check` crashes the browser on `high-contrast-light` from the `buttons` page on and still exits 0. It also re-captures and overwrites committed theme images (restore with `git checkout -- design/themes`), and it does not cover the authored wireframes. Fix is P02-OPEN-09.
- Monaco playground capture times out (`networkidle` and `load`) since 2026-12-01; the committed Monaco images are unchanged. Not diagnosed.
- Re-running `npm run capture-templates -- <id>` overwrites committed template images from the live demo sites; restore unintended changes with `git checkout -- <file>` (see phase-01-brief.md).
- `check-readmes` still lists `.qodo/`, `.qodo/agents`, `.qodo/workflows` (owner said to leave them).

## Decisions so far (all in DECISIONS.md)
D-001…D-006 setup · D-007 admin = teacher + admin role · D-008 classroom network in V1 · D-009 no multiple choice yet · D-010 integrity = evidence + flags · D-011 free Run on visible tests · D-012 partial credit by weight · D-013 auto-submit at zero · D-014 practical isolation · D-015 screen sizes · D-016 keep per term · D-018 51 features approved, 10 held · D-019 exports .xlsx and .csv · D-020 multiple themes · D-021 two people, own-branch pushes · D-022 themes approved, collaboration agreed · D-023 fonts Inter + JetBrains Mono · D-024 logo direction D1 (amended s03: 16 px pixel-grid master). New feature approved: F-ADM-17 term-end backup reminder.

## Parking lot (out of scope — not being pursued)
- `teacher-assessment-preview` template: planned to reuse `student-coding-workspace` with a preview banner; confirm in P05.
- PDF reports (not chosen in D-019).
- `dev-ai-assistant` page / AI diagnostic assistant (P08-07): parked by the owner (P01-CLOSE-01, 2026-12-01 s03). Not in FEATURES.md; needs owner approval and a privacy decision before any template or build.
- Slider (`.form-range`) track contrast: checked as a component in Phase 2.
