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
[P02 · Foundation and App Shell · 1/50 done · 0 blocked · templates 70/70 · unverified 0]

### Phase Progress (end of the previous session)
| Phase | Done / Total | Progress | % |
|---|---|---|---|
| P0 Kickoff, Requirements, and Working System | 45 / 45 | ██████████ | 100% |
| P1 Brand, Design System, and Template Acquisition | 35 / 35 | ██████████ | 100% |
| P2 Foundation and App Shell | 1 / 50 | ░░░░░░░░░░ | 2% |
| P3 Execution Engine | 0 / 32 | ░░░░░░░░░░ | 0% |
| P4 Accounts and Persistence | 0 / 36 | ░░░░░░░░░░ | 0% |
| P5 Teacher Assessment Builder | 0 / 38 | ░░░░░░░░░░ | 0% |
| P6 Classroom Network and Host Service | 0 / 45 | ░░░░░░░░░░ | 0% |
| P7 Student Workspace and Exam Workflow | 0 / 46 | ░░░░░░░░░░ | 0% |
| P8 Reporting, Diagnostics, Hardening, and Recovery | 0 / 41 | ░░░░░░░░░░ | 0% |
| P9 Packaging and Classroom Deployment | 0 / 25 | ░░░░░░░░░░ | 0% |
| **Whole project** | 81 / 393 | ██░░░░░░░░ | **21%** |

### Recommended model for this session
**Opus 5.5**: the next session designs the Phase 2 plan, which is the real solution's architecture (projects, logging, settings, SQLite, the shell), and it has to settle the UI-GATE comparison method (P02-OPEN-10). Those are hard design decisions that later phases depend on. Once the plan is approved and the work is routine building, Sonnet 5.5 is enough.

### Next concrete step
1. **Phase 2 opening, in plan mode:** read `documentation/phases/phase-02-foundation.md` and MASTER-PLAN §8 and §13 Phase 2 (the brief names the sections). Present the phase plan: scope, templates (P2: 3 pages, 3 shell sections, 12 components, plus the deferred `shell-title-bar` and `shell-status-bar`), and the design decisions. Wait for the owner's approval.
2. The plan must answer **P02-OPEN-10**: how a real screen is compared with a template whose content differs (likely an Ad Astra target image per screen).
3. Early in Phase 2: **P02-OPEN-09** fix `theme-check` (crash must fail the run; must not overwrite committed captures).
4. Carry-overs: every Razor project needs `_Imports.razor`; capture by CDP viewport emulation (`tests/ui-visual/spike/README.md`); the 16 px icon comes from `assets/branding/source/ad-astra-icon-16.svg`.

### Waiting on the owner
- Push of the s03 commits and the tag `phase-01-complete` to `codenametempest14` (if not done in s03; see its Close Report).
- The pull request `codenametempest14` → `main` for Phase 1 (owner opens it on GitHub, Shem reviews).
- Approval of the Phase 2 plan (next session).
- Review of the s01, s02 and s03 decisions listed in their Close Reports.
- Shem's GitHub username and collaborator access.
- 10 held features (V1.1/Later) are revisited after the coding portion; multiple choice is deferred.
