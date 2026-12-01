# CURRENT STATE

> Overwritten at every session close. The first file read in every session (CLAUDE.md).

**Current phase:** P01 — Brand, Design System, and Template Acquisition. 32 of 35 items done (91%). Open: P01-CLOSE-01, -04, -05, all owner decisions. **Phase 1 is at its end-of-phase review; do not start Phase 2 without the owner.**
**Last session:** 2026-12-01 s02 (Phase 1) — [close report](../phase-reports/phase-01-design-system/sessions/2026-12-01_s02_CLOSE.md) · [Phase Closing Report draft](../phase-reports/phase-01-design-system/PHASE_CLOSING.md)
**Branches:** owner works on `codenametempest14`, Shem Dumpor on `shem-dumpor`; `main` is at the merge of pull request #2 (`4a512ba`, Phase 0 closing). Later work reaches `main` only through a reviewed pull request. Pushed to `codenametempest14` up to `3278fc3`; `2dd961e` and all s02 commits are **local, not pushed**. `main` is deliberately held (owner, 2026-12-01): the pull request into `main` is opened only when Phase 1 closes. See `git log -1` for the latest commit.
**Status line:** run `node tools/phase-report.mjs` · progress table: `node tools/phase-report.mjs --md`
**Phase builder:** owner only (confirmed s02; Shem reviews; he pushes only when the owner asks). Ask again at the start of every session.
**Working mode (CLAUDE.md, owner 2026-12-01):** autonomous inside a phase; the owner approves the design before a phase and decides at its end. Pushes, merges to `main`, new features and scope changes always need a yes.

## Recommended model for the next session (MDL-1)
**Sonnet 5.5** for the owner walkthrough, the deferral ruling, sign-off and the tag (review and paperwork). Switch to **Opus 5.5** once Phase 2's plan is being designed (the real solution's architecture).

## Next concrete step
1. **P01-CLOSE-01:** the owner rules on the 30 deferred inventory elements in `documentation/phase-reports/phase-01-design-system/PHASE_CLOSING.md` (proposal: defer each to its phase's OPEN-06; drop or park `dev-ai-assistant`, which is optional in the plan and not in FEATURES.md).
2. **P01-CLOSE-04:** owner walkthrough of the registry and the Closing Report, then sign-off. Fill the pending lines in PHASE_CLOSING.md.
3. **P01-CLOSE-05:** with the owner's yes, tag `phase-01-complete`, move CURRENT_STATE to Phase 2. Ask before pushing `codenametempest14`; the owner opens the pull request into `main`, Shem reviews.
4. Only after the owner's decision: Phase 2 opening (plan mode, design approval). Carry over: every Razor project needs `_Imports.razor`; capture by CDP viewport emulation (see `tests/ui-visual/spike/README.md`).

## Waiting on the owner
- P01-CLOSE-01 ruling, P01-CLOSE-04 walkthrough and sign-off, P01-CLOSE-05 tag.
- Push approval for `codenametempest14` (s01 hold commit + all s02 commits are local).
- The pull request `codenametempest14` → `main` after Phase 1 closes (owner opens it, Shem reviews; `gh` is not installed).
- Review of the s01 and s02 decisions listed in their Close Reports.
- Shem's GitHub username and collaborator access.
- 10 held features (V1.1/Later) are revisited after the coding portion; multiple choice is deferred.

## Known issues
- `npm run theme-check` crashes the browser on `high-contrast-light` from the `buttons` page on and still exits 0; it also re-captures and overwrites committed theme images (restore with `git checkout -- design/themes`). It does not cover the authored wireframes.
- Real (trusted) mouse clicks reached the spike window about three a second in s02 from an unknown source; the spike's click check is immune to it.
- Monaco playground capture times out (`networkidle` and `load`) since 2026-12-01; the committed Monaco images are unchanged. Not diagnosed.
- Re-running `npm run capture-templates -- <id>` overwrites committed template images from the live demo sites; restore unintended changes with `git checkout -- <file>` (see phase-01-brief.md).
- `check-readmes` still lists `.qodo/`, `.qodo/agents`, `.qodo/workflows` (owner said to leave them).

## Decisions so far (all in DECISIONS.md)
D-001…D-006 setup · D-007 admin = teacher + admin role · D-008 classroom network in V1 · D-009 no multiple choice yet · D-010 integrity = evidence + flags · D-011 free Run on visible tests · D-012 partial credit by weight · D-013 auto-submit at zero · D-014 practical isolation · D-015 screen sizes · D-016 keep per term · D-018 51 features approved, 10 held · D-019 exports .xlsx and .csv · D-020 multiple themes · D-021 two people, own-branch pushes · D-022 themes approved, collaboration agreed · D-023 fonts Inter + JetBrains Mono · D-024 logo direction D1. New feature approved: F-ADM-17 term-end backup reminder.

## Parking lot (out of scope — not being pursued)
- `teacher-assessment-preview` template: planned to reuse `student-coding-workspace` with a preview banner; confirm in P05.
- PDF reports (not chosen in D-019).
- Slider (`.form-range`) track contrast: checked as a component in Phase 2.
