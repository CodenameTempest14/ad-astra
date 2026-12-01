# CURRENT STATE

> Overwritten at every session close. The first file read in every session (CLAUDE.md).

**Current phase:** P01 — Brand, Design System, and Template Acquisition. 29 of 35 items done (83%). Open: P01-18a and the five closing items (owner sign-off and tag).
**Last session:** 2026-12-01 s01 (Phase 1) — [close report](../phase-reports/phase-01-design-system/sessions/2026-12-01_s01_CLOSE.md)
**Branches:** owner works on `codenametempest14`, Shem Dumpor on `shem-dumpor`; `main` is at the merge of pull request #2 (`4a512ba`, Phase 0 closing). Later work reaches `main` only through a reviewed pull request. s01 is pushed to `codenametempest14` (up to `3278fc3`); `main` is deliberately held (owner, 2026-12-01): the pull request into `main` is opened only when Phase 1 closes. See `git log -1` for the latest commit.
**Status line:** run `node tools/phase-report.mjs` · progress table: `node tools/phase-report.mjs --md`
**Phase builder:** owner only (Shem reviews; he pushes only when the owner asks). Ask again at the start of every session.
**Working mode (CLAUDE.md, owner 2026-12-01):** autonomous inside a phase; the owner approves the design before a phase and decides at its end. Pushes, merges to `main`, new features and scope changes always need a yes.

## Recommended model for the next session (MDL-1)
**Opus 5.5**, because the first task, P01-18a, is a debugging problem with no known cause (Blazor Hybrid clicks never reach .NET) and needs careful hypothesis testing. Sonnet 5.5 is enough for the closing paperwork afterwards.

## Next concrete step
1. **P01-18a:** make a button click in the BlazorWebView spike reach its C# handler, or rule that Blazor Hybrid is not usable. Evidence so far is in `tests/ui-visual/spike/README.md`: .NET → page works, page → .NET does not, with or without Playwright; the Blazor log shows no event dispatch. Ideas not yet tried: a Microsoft sample project to compare, `AddBlazorWebViewDeveloperTools()` and the F12 tools, a different WebView2 runtime, a real mouse click in the foreground, `Blazor.start()` called by hand. If it cannot be solved, that is an architecture question for the owner (D-002 / the Blazor Hybrid choice).
2. Then fix the spike window so its client area is 1366x768 (it was 1690x914), so a real compare against a template is possible.
3. P01-CLOSE-01: the owner reviews the deferral rulings in `phase-reports/phase-01-design-system/PHASE_OPENING.md` (30 plan-inventory elements deferred to their phase's OPEN-06). Then P01-CLOSE-02…05: spike capture committed, Closing Report, owner walkthrough and sign-off, tag `phase-01-complete`. **Do not start Phase 2 without the owner's decision.**

## Waiting on the owner
- The pull request `codenametempest14` → `main` **after Phase 1 closes** (owner opens it, Shem reviews; `gh` is not installed). Every further push to `codenametempest14` still needs a yes. This close-out commit about the hold is not pushed yet.
- Review of the s01 decisions listed in the Close Report (authored wireframes as templates, 30 deferred inventory elements, best-practice items not adopted).
- Decision if P01-18a cannot be solved (Blazor Hybrid or another UI host).
- Shem's GitHub username and collaborator access.
- 10 held features (V1.1/Later) are revisited after the coding portion; multiple choice is deferred.

## Known issues
- Monaco playground capture times out (`networkidle` and `load`) since 2026-12-01; the committed Monaco images are unchanged. Not diagnosed.
- Re-running `npm run capture-templates -- <id>` overwrites committed template images from the live demo sites; restore unintended changes with `git checkout -- <file>` (see phase-01-brief.md).
- `check-readmes` still lists `.qodo/`, `.qodo/agents`, `.qodo/workflows` (owner said to leave them).

## Decisions so far (all in DECISIONS.md)
D-001…D-006 setup · D-007 admin = teacher + admin role · D-008 classroom network in V1 · D-009 no multiple choice yet · D-010 integrity = evidence + flags · D-011 free Run on visible tests · D-012 partial credit by weight · D-013 auto-submit at zero · D-014 practical isolation · D-015 screen sizes · D-016 keep per term · D-018 51 features approved, 10 held · D-019 exports .xlsx and .csv · D-020 multiple themes · D-021 two people, own-branch pushes · D-022 themes approved, collaboration agreed · D-023 fonts Inter + JetBrains Mono · D-024 logo direction D1. New feature approved: F-ADM-17 term-end backup reminder.

## Parking lot (out of scope — not being pursued)
- `teacher-assessment-preview` template: planned to reuse `student-coding-workspace` with a preview banner; confirm in P05.
- PDF reports (not chosen in D-019).
- Slider (`.form-range`) track contrast: checked as a component in Phase 2.
