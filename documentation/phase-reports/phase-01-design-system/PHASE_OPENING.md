# Phase 1 — Brand, Design System, and Template Acquisition — Opening Report — 2026-12-01

> Written late. Most of Phase 1's design and template work was done in Phase 0 sessions (2026-10-29/30), so this report records the state found in the repo on 2026-12-01 and the plan for the rest.

- **Objective:** Decide what Ad Astra looks like, element by element, before building it.
- **Entry criteria check:**
  - Phase 0 signed off — **met**: owner sign-off 2026-10-30, tag `phase-00-complete` on commit `e5cbb28`.
  - UI inventory approved — **met**: P00-18, owner approval 2026-10-29.
- **Repo-derived state table** (from `documentation/phases/phase-01-design-system.md`, counted by script, 2026-12-01 before this session's work):

| Section | Done | Not done |
|---|---|---|
| Opening | OPEN-01 | OPEN-02…05 (this report and the brief, done now) |
| Brand | 01 | 02, 03, 04 (done in this session, see s01 Close Report) |
| Design tokens | 05, 06, 07, 21, 22, 23, 24 | — |
| Template acquisition | 08, 09, 10, 11, 12, 13, 16 | 14, 15 |
| Playwright tooling | 17 | 18, 19, 20 |
| Closing | — | CLOSE-01…05 |

- **UI inventory for this phase:** Phase 1 builds no page. The registry (`design/TEMPLATE_REGISTRY.md`) holds **60** Approved elements (32 pages, 7 sections, 21 components). The checklist text still says "24 pages" and "45/45"; those are stale counts from the first capture round. The repo wins; the numbers are corrected in the checklist evidence.
- **Inventory gap found:** the MASTER-PLAN "UI inventory" lists name 68 elements; 28 have a template, **40 do not** (computed by comparing the plan to `template-manifest.json`). Rulings:
  - Phase 5 and Phase 7 sections (question-list-sidebar, test-case-table, comparison-policy-panel, assessment-settings-panel, workspace-problem-panel, workspace-output-console, workspace-test-results-panel, workspace-timer-bar, workspace-question-navigator, results-summary-panel): **P01-14, captured in this phase** where a real source exists, otherwise written as structural note plus wireframe.
  - Everything else (Phase 2 title/status bar, Phase 4 dialogs and account lists, Phase 8 diagnostics and log tables, small components such as `timer-chip`, `test-result-row`): **deferred** to the OPEN-06 item of the phase that builds it. Most are compositions of already Approved components (modal-dialog, data-table, form-controls, status-badge). Final deferral rulings are listed in the Close Report and the Phase Closing Report (P01-CLOSE-01).
  - The plan's `teacher-assessment-preview` page stays in the parking lot (CURRENT_STATE).
- **Context brief:** `documentation/context/phase-01-brief.md`
- **Best-practice re-check (P01-OPEN-04):** fetched Anthropic's *Claude Code best practices* and *security* pages on 2026-12-01 (the page text shows no dates, so "what changed since 2026-10-29" cannot be proven). Points that agree with our playbook: keep CLAUDE.md short; enforce zero-exception rules with hooks; give Claude a pass/fail check and evidence; `/clear` between tasks; require human sign-off on merges. Points to consider, **not adopted yet, owner decides** (they change workflow, not just wording): `/verify` and `/goal` commands, `onFailure: "block"` in hooks, `--max-turns` / `--max-budget-usd` for unattended runs, a strict sandbox mode, and the Windows warning about WebDAV. The `/fewer-permission-prompts` skill is already available here. Rules from the pages were not copied into CLAUDE.md.
- **Risks and assumptions:**
  - Section captures crop live Tabler demo pages; if a demo page changes, the capture changes (mitigated: approved images are committed).
  - P01-18 needs WebView2 Runtime and a .NET SDK (10.0.403 installed per the checklist) and Opus-level care; it may be left for a session of its own.
  - Assumes the 40-element inventory gap is settled by the rulings above; the owner can overrule at the Phase 1 sign-off.
- **Owner decisions needed before starting:** none blocking. At the phase end: accept the deferral rulings and the "not adopted" best-practice items.
- **Owner approval to start:** Phase was already in progress. On 2026-12-01 the owner said to check the new working-mode rules, work in auto mode and ping only when the agent ends the session. Recorded as approval to continue Phase 1 per its checklist. No plan-mode approval step was held; flagged for the owner.
