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
[P01 · Brand, Design System, and Template Acquisition · 29/35 done · 0 blocked · templates 70/70 · unverified 0]

### Phase Progress (end of the previous session)
| Phase | Done / Total | Progress | % |
|---|---|---|---|
| P0 Kickoff, Requirements, and Working System | 45 / 45 | ██████████ | 100% |
| P1 Brand, Design System, and Template Acquisition | 29 / 35 | ████████░░ | 83% |
| P2 Foundation and App Shell | 1 / 47 | ░░░░░░░░░░ | 2% |
| P3 Execution Engine | 0 / 32 | ░░░░░░░░░░ | 0% |
| P4 Accounts and Persistence | 0 / 35 | ░░░░░░░░░░ | 0% |
| P5 Teacher Assessment Builder | 0 / 38 | ░░░░░░░░░░ | 0% |
| P6 Classroom Network and Host Service | 0 / 45 | ░░░░░░░░░░ | 0% |
| P7 Student Workspace and Exam Workflow | 0 / 46 | ░░░░░░░░░░ | 0% |
| P8 Reporting, Diagnostics, Hardening, and Recovery | 0 / 40 | ░░░░░░░░░░ | 0% |
| P9 Packaging and Classroom Deployment | 0 / 25 | ░░░░░░░░░░ | 0% |
| **Whole project** | 75 / 388 | ██░░░░░░░░ | **19%** |

### Recommended model for this session
**Opus 5.5**, because the first task, P01-18a, is a debugging problem with no known cause (Blazor Hybrid clicks never reach .NET) and needs careful hypothesis testing. Sonnet 5.5 is enough for the closing paperwork afterwards.

### Next concrete step
1. **P01-18a:** make a button click in the BlazorWebView spike reach its C# handler, or rule that Blazor Hybrid is not usable. Evidence so far is in `tests/ui-visual/spike/README.md`: .NET → page works, page → .NET does not, with or without Playwright; the Blazor log shows no event dispatch. Ideas not yet tried: a Microsoft sample project to compare, `AddBlazorWebViewDeveloperTools()` and the F12 tools, a different WebView2 runtime, a real mouse click in the foreground, `Blazor.start()` called by hand. If it cannot be solved, that is an architecture question for the owner (D-002 / the Blazor Hybrid choice).
2. Then fix the spike window so its client area is 1366x768 (it was 1690x914), so a real compare against a template is possible.
3. P01-CLOSE-01: the owner reviews the deferral rulings in `phase-reports/phase-01-design-system/PHASE_OPENING.md` (30 plan-inventory elements deferred to their phase's OPEN-06). Then P01-CLOSE-02…05: spike capture committed, Closing Report, owner walkthrough and sign-off, tag `phase-01-complete`. **Do not start Phase 2 without the owner's decision.**

### Waiting on the owner
- The pull request `codenametempest14` → `main` **after Phase 1 closes** (owner opens it, Shem reviews; `gh` is not installed). Every further push to `codenametempest14` still needs a yes. This close-out commit about the hold is not pushed yet.
- Review of the s01 decisions listed in the Close Report (authored wireframes as templates, 30 deferred inventory elements, best-practice items not adopted).
- Decision if P01-18a cannot be solved (Blazor Hybrid or another UI host).
- Shem's GitHub username and collaborator access.
- 10 held features (V1.1/Later) are revisited after the coding portion; multiple choice is deferred.
