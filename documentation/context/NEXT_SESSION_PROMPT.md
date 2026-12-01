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
8. **Working mode (HARD RULE 5):** in your first reply ask the owner: *"Auto-pilot or step-by-step approval for this session?"* Auto-pilot = you approve UI-GATE targets (marked as agent-approved in `approved.json`) and the owner reviews everything at the end; do not overdo it. Step-by-step = you ask for approval each time, then proceed. Either mode: if the session runs long, stop at a clean point and ask whether to refresh.
9. At the end of the session, **in this order**: Session Close Report (with the Phase Progress table), update CURRENT_STATE.md, PROGRESS_LOG.md entry, then run `node tools/continuation-prompt.mjs` and **show the generated prompt and the progress table in your final message**. This is a HARD RULE.

## Where we are
[P02 · Foundation and App Shell · 28/50 done · 0 blocked · templates 72/72 · unverified 0]

### Phase Progress (end of the previous session)
| Phase | Done / Total | Progress | % |
|---|---|---|---|
| P0 Kickoff, Requirements, and Working System | 45 / 45 | ██████████ | 100% |
| P1 Brand, Design System, and Template Acquisition | 35 / 35 | ██████████ | 100% |
| P2 Foundation and App Shell | 28 / 50 | ██████░░░░ | 56% |
| P3 Execution Engine | 0 / 32 | ░░░░░░░░░░ | 0% |
| P4 Accounts and Persistence | 0 / 36 | ░░░░░░░░░░ | 0% |
| P5 Teacher Assessment Builder | 0 / 38 | ░░░░░░░░░░ | 0% |
| P6 Classroom Network and Host Service | 0 / 45 | ░░░░░░░░░░ | 0% |
| P7 Student Workspace and Exam Workflow | 0 / 46 | ░░░░░░░░░░ | 0% |
| P8 Reporting, Diagnostics, Hardening, and Recovery | 0 / 41 | ░░░░░░░░░░ | 0% |
| P9 Packaging and Classroom Deployment | 0 / 25 | ░░░░░░░░░░ | 0% |
| **Whole project** | 108 / 393 | ███░░░░░░░ | **27%** |

### Recommended model for this session
**Sonnet 5.5** if the toast is fixed with a single-toast target; **Opus 5.5** if the owner wants the fractional-layout cause dug out. **First reply: ask auto-pilot or step-by-step (HARD RULE 5 in CLAUDE.md).**

### Next concrete step
0. **Resolve the UI-06 `toast` mismatch** (owner picks): (a) target with one toast (recommended), (b) dig into the 125 % scaling layout with Opus, (c) raise the limit for this element. Then `npm run pass -- toast --session s06`, tick. Cause so far (hypothesis): the app's fractional layout (toast 86.9 px vs 87.5, 0.4 px right shift) accumulates over stacked toasts. See the s05 Close Report.
1. ~~UI-05 `status-badge`~~ (done), then UI-07 `modal-dialog`, UI-08 `dropdown`, UI-09 `empty-state` + `loading-indicator` + `alert-validation`, one at a time (UI-GATE). Per element: write `design/targets/<id>/default.html` (copy the Approved template's markup, our content), `npm run capture-targets -- <id>`, **target approval** (the owner's rule: s04 the owner approved the first three, then delegated data-table to the agent; ask which applies), add the Razor component and a case in `Pages/VisualSpecimen.razor` with a `Pages/Specimens/*` copy of the target, `npm run pass -- <id> --session sNN`, tick, `npm run registry`, commit.
2. Then the shell: UI-10 sidebar, UI-11 top bar (**also P02-12 switcher: remove the temporary `<select id="theme">` in `Pages/Home.razor`**), UI-12 content area, UI-13 splash; P02-14 contrast scan on our own pages.
3. Carry-overs: `Icon.razor` lists only chevron-left/right (add a line per icon, MIT Tabler Icons); a component with a named child (Footer) needs its body wrapped in `<ChildContent>`; the pass is visual only, so add behaviour tests where a component has logic (`Pagination` gaps, form binding).
4. Delete the P1 spike `tests/ui-visual/spike/` only after asking.

### Waiting on the owner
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
