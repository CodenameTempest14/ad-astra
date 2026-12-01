# Continue Ad Astra (prompt generated 2026-12-01)

You are continuing **Ad Astra**, a Windows programming-assessment desktop app (teachers build coding assessments, students solve them in C, C++, Java, Python or C#). Repo: https://github.com/CodenameTempest14/ad-astra.git. Your branch: `codenametempest14` (work and push only there; see `git log -1` for the latest commit). Start with `git checkout codenametempest14` and `git pull`.

## HARD RULES (full text in CLAUDE.md and documentation/guides/CLAUDE-CODE-PLAYBOOK.md)
1. Read in this order and nothing more: CLAUDE.md, documentation/context/CURRENT_STATE.md, the current phase checklist in documentation/phases/, the last Session Close Report.
2. Start the session with a Session Start Report that includes the **Phase Progress table** (run `node tools/phase-report.mjs --md`) and says **which Claude model to use and why**.
3. Open every reply with the status line from `node tools/phase-report.mjs`.
4. **UI-GATE:** never continue to the next page until the current page passes its Playwright comparison with no Mismatch. No page/section/component without an Approved template.
5. No new feature is planned or built until the owner approves it in documentation/specs/FEATURES.md.
6. **Push only to your own branch** (owner: `codenametempest14`, Shem Dumpor: `shem-dumpor`) and **ask before every push**. Never push to `main` or the other person's branch.
7. **Ask before every merge to `main`**, naming the target; `main` changes only by a pull request that the other person reviews. In your first reply ask: *"Is this phase being built only by you, or is Shem also working on it?"* (Shem normally only reviews and pushes only when the owner asks).
8. At the end of the session, **in this order**: Session Close Report (with the Phase Progress table), update CURRENT_STATE.md, PROGRESS_LOG.md entry, then run `node tools/continuation-prompt.mjs` and **show the generated prompt and the progress table in your final message**. This is a HARD RULE.

## Where we are
[P02 · Foundation and App Shell · 22/50 done · 0 blocked · templates 72/72 · unverified 0]

### Phase Progress (end of the previous session)
| Phase | Done / Total | Progress | % |
|---|---|---|---|
| P0 Kickoff, Requirements, and Working System | 45 / 45 | ██████████ | 100% |
| P1 Brand, Design System, and Template Acquisition | 35 / 35 | ██████████ | 100% |
| P2 Foundation and App Shell | 22 / 50 | ████░░░░░░ | 44% |
| P3 Execution Engine | 0 / 32 | ░░░░░░░░░░ | 0% |
| P4 Accounts and Persistence | 0 / 36 | ░░░░░░░░░░ | 0% |
| P5 Teacher Assessment Builder | 0 / 38 | ░░░░░░░░░░ | 0% |
| P6 Classroom Network and Host Service | 0 / 45 | ░░░░░░░░░░ | 0% |
| P7 Student Workspace and Exam Workflow | 0 / 46 | ░░░░░░░░░░ | 0% |
| P8 Reporting, Diagnostics, Hardening, and Recovery | 0 / 41 | ░░░░░░░░░░ | 0% |
| P9 Packaging and Classroom Deployment | 0 / 25 | ░░░░░░░░░░ | 0% |
| **Whole project** | 102 / 393 | ███░░░░░░░ | **26%** |

### Recommended model for this session
**Sonnet 5.5**: router, specimen route and the button follow the approved plan. Switch to **Opus 5.5** if the first target-vs-app comparison cannot be made to match (WebView2 vs the static target page), or if a bug survives two attempts.

### Next concrete step
1. **P02-UI-01 `button`.** (a) Add a Router to `AppRoot` and a visual-test-only specimen route `/visual/{id}/{state}` that sets `data-pass-ready` (contract in `design/targets/README.md`; keep `#title`, `#count`, `#click`, `#theme` working, `app-smoke` uses them). (b) Write `design/targets/button/default.html`, run `npm run capture-targets -- button`, and **stop: the owner approves the target against the Tabler `button` template** (then record it in `design/targets/approved.json`). (c) Build the Razor button, `npm run pass -- button`, fix every Mismatch. This also proves the tooling end to end (the one unverified item).
2. Then P02-13 (bundle Monaco locally first; the Monaco capture timeout from P01 is undiagnosed), UI-02…UI-13 one at a time (UI-GATE), P02-12 switcher in the top bar with UI-11 (remove the temporary `<select id="theme">` in `AppRoot`), P02-14 contrast scan on our own pages.
3. Carry-overs: every Razor project needs `_Imports.razor`; capture by CDP viewport emulation; the 16 px icon comes from `assets/branding/source/ad-astra-icon-16.svg`; `--visual-test` has no data to seed yet (P04/P05).
4. Delete the P1 spike `tests/ui-visual/spike/` only after asking.

### Waiting on the owner
- The pull request `codenametempest14` → `main` for Phase 1 (owner opens it on GitHub, Shem reviews).
- Review of the s01–s03 decisions (Close Reports) and D-025…D-032 in DECISIONS.md.
- **Decide: Tabler icons.** The bundled Tabler CSS has no icon font and the templates use icons; say whether to bundle `@tabler/icons-webfont` or inline SVGs (needed before components with icons).
- **Look at the real window once:** icon, title, taskbar (P02-02 and P02-20). Run `src/AdAstra.Desktop/bin/Debug/net10.0-windows10.0.17763.0/AdAstra.exe` (after `dotnet build AdAstra.slnx`).
- Decide whether to re-open the three caveats inside ticked items (Close Reports, "Unverified changes").
- Shem's GitHub username and collaborator access.
- 10 held features (V1.1/Later) are revisited after the coding portion; multiple choice is deferred.
