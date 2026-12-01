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
[P01 · Brand, Design System, and Template Acquisition · 32/35 done · 0 blocked · templates 70/70 · unverified 0]

### Phase Progress (end of the previous session)
| Phase | Done / Total | Progress | % |
|---|---|---|---|
| P0 Kickoff, Requirements, and Working System | 45 / 45 | ██████████ | 100% |
| P1 Brand, Design System, and Template Acquisition | 32 / 35 | █████████░ | 91% |
| P2 Foundation and App Shell | 1 / 47 | ░░░░░░░░░░ | 2% |
| P3 Execution Engine | 0 / 32 | ░░░░░░░░░░ | 0% |
| P4 Accounts and Persistence | 0 / 35 | ░░░░░░░░░░ | 0% |
| P5 Teacher Assessment Builder | 0 / 38 | ░░░░░░░░░░ | 0% |
| P6 Classroom Network and Host Service | 0 / 45 | ░░░░░░░░░░ | 0% |
| P7 Student Workspace and Exam Workflow | 0 / 46 | ░░░░░░░░░░ | 0% |
| P8 Reporting, Diagnostics, Hardening, and Recovery | 0 / 40 | ░░░░░░░░░░ | 0% |
| P9 Packaging and Classroom Deployment | 0 / 25 | ░░░░░░░░░░ | 0% |
| **Whole project** | 78 / 388 | ██░░░░░░░░ | **20%** |

### Recommended model for this session
**Sonnet 5.5** for the owner walkthrough, the deferral ruling, sign-off and the tag (review and paperwork). Switch to **Opus 5.5** once Phase 2's plan is being designed (the real solution's architecture).

### Next concrete step
1. **P01-CLOSE-01:** the owner rules on the 30 deferred inventory elements in `documentation/phase-reports/phase-01-design-system/PHASE_CLOSING.md` (proposal: defer each to its phase's OPEN-06; drop or park `dev-ai-assistant`, which is optional in the plan and not in FEATURES.md).
2. **P01-CLOSE-04:** owner walkthrough of the registry and the Closing Report, then sign-off. Fill the pending lines in PHASE_CLOSING.md.
3. **P01-CLOSE-05:** with the owner's yes, tag `phase-01-complete`, move CURRENT_STATE to Phase 2. Ask before pushing `codenametempest14`; the owner opens the pull request into `main`, Shem reviews.
4. Only after the owner's decision: Phase 2 opening (plan mode, design approval). Carry over: every Razor project needs `_Imports.razor`; capture by CDP viewport emulation (see `tests/ui-visual/spike/README.md`).

### Waiting on the owner
- P01-CLOSE-01 ruling, P01-CLOSE-04 walkthrough and sign-off, P01-CLOSE-05 tag.
- Push approval for `codenametempest14` (s01 hold commit + all s02 commits are local).
- The pull request `codenametempest14` → `main` after Phase 1 closes (owner opens it, Shem reviews; `gh` is not installed).
- Review of the s01 and s02 decisions listed in their Close Reports.
- Shem's GitHub username and collaborator access.
- 10 held features (V1.1/Later) are revisited after the coding portion; multiple choice is deferred.
