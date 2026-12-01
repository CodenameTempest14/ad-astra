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
[P02 · Foundation and App Shell · 33/50 done · 0 blocked · templates 72/72 · unverified 0]

### Phase Progress (end of the previous session)
| Phase | Done / Total | Progress | % |
|---|---|---|---|
| P0 Kickoff, Requirements, and Working System | 45 / 45 | ██████████ | 100% |
| P1 Brand, Design System, and Template Acquisition | 35 / 35 | ██████████ | 100% |
| P2 Foundation and App Shell | 33 / 50 | ███████░░░ | 66% |
| P3 Execution Engine | 0 / 32 | ░░░░░░░░░░ | 0% |
| P4 Accounts and Persistence | 0 / 36 | ░░░░░░░░░░ | 0% |
| P5 Teacher Assessment Builder | 0 / 38 | ░░░░░░░░░░ | 0% |
| P6 Classroom Network and Host Service | 0 / 45 | ░░░░░░░░░░ | 0% |
| P7 Student Workspace and Exam Workflow | 0 / 46 | ░░░░░░░░░░ | 0% |
| P8 Reporting, Diagnostics, Hardening, and Recovery | 0 / 41 | ░░░░░░░░░░ | 0% |
| P9 Packaging and Classroom Deployment | 0 / 25 | ░░░░░░░░░░ | 0% |
| **Whole project** | 113 / 393 | ███░░░░░░░ | **29%** |

### Recommended model for this session
**Opus 5.5** for UI-11/UI-12 (top bar + theme switcher touch the theme service; the shell layout combines sidebar, top bar and content); Sonnet 5.5 for UI-13 and the checks. **First reply: ask auto-pilot or step-by-step (HARD RULE 5 in CLAUDE.md).**

### Next concrete step
0. **Lesson from s08:** pass drift came from GPU painting, not layout; `--visual-test` now runs WebView2 with `--disable-gpu`, and passes are 0 px. If a pass drifts again, probe boxes over CDP before changing a target. The s05 "stacked toasts fail" lesson was probably the same effect (the owner may retry the three-toast target).
1. ~~UI-05..UI-10~~ (done). Next the shell, one part at a time (UI-GATE): UI-11 `shell-top-bar` (**also P02-12 switcher: remove the temporary `<select id="theme">` in `Pages/Home.razor`**), UI-12 `shell-content-area`, UI-13 `shared-startup-splash`; then P02-14 contrast scan (toast close "X" and skeleton bars look faint in high-contrast-light). Per element: target html, `npm run capture-targets -- <id>`, target approval (per session mode), component, specimen case, `npm run pass -- <id> --session sNN`, tick, `npm run registry`, README per new folder, commit.
2. UI-12 is where the shell layout comes together: `NavSidebar` (s08) + top bar + content; the active row follows the route; the rows depend on the role. Put `ToastHost` in the shell and check by hand: toast dismiss/close, `AppModal` close/Escape (no focus trap yet), `AppDropdown` open/close/outside click/Escape, `AppSpinner`, skeleton `Glow`, `AppAlert` colours. None were seen working in the app.
3. Carry-overs: `Icon.razor` lists only the icons used so far (add a line per icon, MIT Tabler Icons); the pass is visual only, so add behaviour tests where a component has logic.
4. Delete the P1 spike `tests/ui-visual/spike/` only after asking.

### Waiting on the owner
- ~~s05 + s06 target approvals~~ confirmed by the owner (s06). s05/s06 commits were pushed (3567cc3).
- ~~data-table stretch~~ approved in s06, then **reverted to the original design at the owner's request (s07)**.
- **Review the s08 work:** the `shell-navigation-sidebar` target approval and decisions 1–7 in the [s08 Close Report](../phase-reports/phase-02-foundation/sessions/2026-12-01_s08_CLOSE.md) (notably `--disable-gpu` in visual-test mode).
- **Push** of the s08 commits to `codenametempest14` (asked at the end of s08).
- **Review the three s07 target approvals** (empty-state, loading-indicator, alert-validation) in `approved.json`.
- ~~Push of the s06/s07 commits~~ done (origin was up to date at the start of s08).
- **Review the s04 Close Report decisions and confirm or reject the `data-table` target approval** (made by the agent under your delegation; `approved.json`).
- Push of the s04 close commit to `codenametempest14` (asked at the end of the session).
- The pull request `codenametempest14` → `main`: owner said yes (s06); `gh` is not installed, so the owner opens it via the GitHub compare link; Shem reviews.
- ~~Review of D-025…D-033~~ approved by the owner (s06).
- **Look at the real window once:** icon, title, taskbar (P02-02 and P02-20). Run `src/AdAstra.Desktop/bin/Debug/net10.0-windows10.0.17763.0/AdAstra.exe` (after `dotnet build AdAstra.slnx`).
- Decide whether to re-open the three caveats inside ticked items (Close Reports, "Unverified changes").
- Shem's GitHub username and collaborator access.
- 10 held features (V1.1/Later) are revisited after the coding portion; multiple choice is deferred.
