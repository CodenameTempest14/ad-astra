# Phase 1 — Brand, Design System, and Template Acquisition — Closing Report — 2026-12-01

> Written in session s02 (P01-CLOSE-03); completed in s03 with the owner's ruling (CLOSE-01), walkthrough and sign-off (CLOSE-04) and the tag (CLOSE-05). **Phase 1 signed off by the owner on 2026-12-01.**

- **Acceptance criteria:**
  - Brand: logo direction D1, exports (16/32/48/256 PNG + `.ico`), legibility check, branding README (P01-01…04) — **met** — `assets/branding/`, s01.
  - Design tokens and themes: DESIGN.md, fonts Inter + JetBrains Mono, four themes (P01-05…07, 21…24) — **met** — D-020, D-022, D-023; `design/themes/THEME_REPORT.md`.
  - Templates: every planned page/section/component either Approved in the registry or deferred with a ruling (P01-08…16) — **met for 70 elements** (70/70 Approved in `design/TEMPLATE_REGISTRY.md`); **30 deferred, ruled by the owner on 2026-12-01 s03** (CLOSE-01, list and ruling below).
  - Playwright tooling: capture, compare (5 unit tests), PASS_REPORT template, WPF + BlazorWebView spike (P01-17…20, 18a) — **met** — `npm run spike-attach` 4/4 PASS on 2026-12-01 s02: attach over CDP, capture at 1366x768, .NET → page, page → .NET click.
- **P01-18a (the risk for the whole UI approach) — solved.** Clicks never reached C# because the spike had no `_Imports.razor`. Without `@using Microsoft.AspNetCore.Components.Web` the Razor compiler emits `@onclick` as plain text, with no build warning. Blazor Hybrid (D-002) needs no change. Phase 2 lesson: every Razor project needs `_Imports.razor`.
- **Capture size — solved.** At 125 % display scaling the window gave 1690x914 images. The script now emulates the template viewport over CDP (1366x768, scale 1) and captures with `Page.captureScreenshot`; result 1366x768, viewed by eye. The real Phase 2 pass should capture the same way.
- **Full Playwright regression pass:** not applicable — Phase 1 builds no product page. The first UI-GATE pass is in Phase 2.
- **Test suite:** `npm run test-compare` 5/5 (s01). `npm run spike-attach` 4/4 (s02), and its click check was shown to FAIL without the fix. No .NET test project exists yet.
- **Reviews:** no `/code-review` or `/security-review`; only spike and tooling code, no product code.
- **Templates:** 70/70 Approved. None Verified or Baselined (that needs implemented pages, Phase 2 onward).

## Deferred inventory elements (P01-CLOSE-01, owner rules)
The MASTER-PLAN UI inventory names 65 elements; 35 have a template, **30 do not**. Recomputed in s02 by comparing the plan's lists (MASTER-PLAN lines 1203–1432) with `design/templates/template-manifest.json`. Proposed ruling: **defer each to the OPEN-06 item of the phase that builds it**; that phase captures or wireframes it before building it (TEMPLATE-FIRST still applies).

| Phase | Kind | Element | Built from (already Approved) |
|---|---|---|---|
| P2 | Section | `shell-title-bar`, `shell-status-bar` | app shell templates |
| P4 | Section | `login-form-panel`, `account-list-table`, `account-filter-bar` | shared-login, data-table, form-controls |
| P4 | Component | `account-create-edit-dialog`, `password-reset-dialog`, `change-password-dialog`, `confirm-destructive-dialog` | modal-dialog, form-controls |
| P5 | Page | `teacher-assessment-preview` | parking lot: reuse `student-coding-workspace` with a preview banner |
| P5 | Section | `assessment-details-form`, `problem-statement-editor`, `starter-code-editor` | form-controls, Monaco |
| P5 | Component | `publish-assessment-dialog` | modal-dialog |
| P7 | Section | `assigned-assessments-list`, `assessment-instructions-panel` | data-table / cards |
| P7 | Component | `timer-chip`, `test-result-row`, `submit-confirm-dialog`, `time-expired-dialog` | status-badge, modal-dialog |
| P8 | Page | `dev-execution-diagnostics`, **`dev-ai-assistant`** | — |
| P8 | Section | `submission-code-viewer`, `per-test-results-breakdown`, `score-summary-panel`, `log-filter-bar`, `log-entry-table`, `health-check-list` | Monaco, data-table |
| P8 | Component | `export-dialog`, `diagnostic-report-preview` | modal-dialog |

**Flag:** `dev-ai-assistant` is marked "(optional)" in MASTER-PLAN line 1427, and `documentation/specs/FEATURES.md` has no AI-assistant feature at all (searched s02). Under the FEATURES.md rule it cannot be templated or built until approved. Proposed: drop it from the inventory (or park it) rather than defer it. Owner decides.

**Ruling (owner, 2026-12-01 s03): accepted, corrected, and `dev-ai-assistant` parked.**
- *Correction found in s03:* "defer to OPEN-06" did not hold. OPEN-06 is the .NET SDK in P2 and the ER diagram in P4, and P8 had none. P5 and P7 OPEN-06 listed other sections. The owner accepted the corrected proposal: each deferred element is named in an unticked opening item of the phase that builds it.
- Where they now live: P02-OPEN-08 (2), P04-OPEN-07 (7), P05-OPEN-06 (4) + P05-UI-06 (`teacher-assessment-preview`), P07-OPEN-06 (6), P08-OPEN-06 (9). Total 29 + 1 parked = 30. Checked by script: all 30 names found in `documentation/phases/`, 0 missing.
- `dev-ai-assistant`: **parked** (CURRENT_STATE parking lot; note on P08-07). No template or build unless the owner approves it in FEATURES.md first.
- P02's entry criteria note that the two shell sections are deferred into P2 while the shell templates are Approved.

- **Known limitations and technical debt:**
  - The authored wireframes (s01) are not covered by `npm run theme-check`: that script checks Tabler demo pages. The s02 run found 0 contrast failures on every page it finished, but the browser crashed on `high-contrast-light` from `buttons` onward (exit code 0 anyway, so the script hides the crash). Its re-captures overwrote committed theme images from the live demo site; they were restored with `git checkout`.
  - Monaco playground capture times out (s01), not diagnosed. Committed images unchanged.
  - Real mouse clicks reached the spike window in s02 before any script click: the owner clicking the button by hand while the script ran (owner, 2026-12-01). The click check is built to be immune to outside clicks.
  - Best-practice items not adopted (owner decides): `/verify`, `/goal`, hook `onFailure: "block"`, `--max-turns` / `--max-budget-usd`, strict sandbox mode, WebDAV warning.
  - Shem's GitHub username and collaborator access still missing.
- **Carried into Phase 2:** `_Imports.razor` in every Razor project; capture by CDP viewport emulation; the 1366x768 spike as a starting reference; the deferred elements for P2 (`shell-title-bar`, `shell-status-bar`).
- **Which parts were actually run, and what is uncertain:**
  - Run in s02: the spike build, `spike-attach` (fail-first and pass), the generated Razor code inspection, the capture viewed by eye, `theme-check` (partial, crashed), the inventory comparison script, `check-readmes`.
  - Uncertain: why `high-contrast-light` crashes the browser; the wireframes under the four themes.
- **Owner walkthrough (P01-CLOSE-04, 2026-12-01 s03, guided, 4 steps):**
  1. *Brand:* logo D1 and fonts kept ("Yes, let's stick with it"). Owner asked to sharpen 16 px. A pixel-grid master `ad-astra-icon-16.svg` was added. The star is a 2x2 point (variant C of 3) because a "+" made the icon read "A+". D-024 amended. 32/48/256 exports unchanged.
  2. *Themes:* four themes and the `astra-dark` default confirmed. The theme-check crash fix was carried into Phase 2 as P02-OPEN-09.
  3. *Templates:* 70/70 approved, no changes ("approved, no changes"). Timer colours confirmed: orange from 5 minutes left, red at zero. Stale P05/P07-OPEN-06 lists corrected (their sections were already Approved).
  4. *Tooling:* gap found and agreed with the owner: the pixel compare against style templates with different content will report Mismatch almost always. The comparison method (likely an Ad Astra target image per screen) is decided in the Phase 2 plan, P02-OPEN-10.
- **Owner sign-off:** **signed off** — owner, 2026-12-01 s03 ("yes to both, signed off").
- **Git tag:** `phase-01-complete` (annotated) on the commit that records the sign-off (P01-CLOSE-05).

## Phase report
(the output of `node tools/phase-report.mjs` at the time of the commit is in the s02 Close Report)
