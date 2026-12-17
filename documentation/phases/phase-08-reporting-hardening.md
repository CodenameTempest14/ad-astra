# Phase 8 — Reporting, Diagnostics, Hardening, and Recovery

**Objective:** Traceable results, developer diagnostics, proven recovery.
**Entry criteria:** Phase 7 signed off.
**Plan reference:** MASTER-PLAN.md §10, §14 diagnostics module, §13 Phase 8.

## Opening
- [ ] P08-OPEN-01 Phase 7 signed off; tag exists
- [ ] P08-OPEN-02 Phase Opening Report written
- [ ] P08-OPEN-03 Phase brief written
- [ ] P08-OPEN-04 Best-practice sources re-checked
- [ ] P08-OPEN-05 Repo-derived state table in the Opening Report
- [ ] P08-OPEN-06 Templates captured or wireframed and Approved for the elements deferred by P01-CLOSE-01: `dev-execution-diagnostics`, `submission-code-viewer`, `per-test-results-breakdown`, `score-summary-panel`, `log-filter-bar`, `log-entry-table`, `health-check-list`, `export-dialog`, `diagnostic-report-preview` (built from Monaco, data-table, modal-dialog). `dev-ai-assistant` is parked, see P08-07.

## Work items
- [ ] P08-01 Reporting queries (per P00-13 decision) with tests
- [ ] P08-02 Export to .xlsx and .csv from the same rows (D-019); test compares both outputs; CSV is UTF-8 with BOM
- [ ] P08-03 Diagnostics: system health, test runner, execution diagnostics, log explorer
- [ ] P08-04 Redacted diagnostic report (preview before copy)
- [ ] P08-05 Security boundary + resource-control tests
- [ ] P08-06 Backup/restore/migration/crash-recovery tests on representative data
- [ ] P08-07 AI diagnostic assistant — only with clear privacy controls, else RULED. **Parked** by the owner (P01-CLOSE-01, 2026-12-01 s03): not in FEATURES.md, so no template or build unless the owner approves it there first; otherwise rule it out at Phase 8.

## UI pages (one at a time — UI-GATE)
- [ ] P08-UI-01 `chart` component — Playwright pass no Mismatch
- [ ] P08-UI-02 `teacher-submission-review` — Playwright pass no Mismatch
- [ ] P08-UI-03 `teacher-gradebook` — Playwright pass no Mismatch
- [ ] P08-UI-04 `teacher-assessment-report` — Playwright pass no Mismatch
- [ ] P08-UI-05 `dev-system-health` — Playwright pass no Mismatch
- [ ] P08-UI-06 `dev-test-runner` — Playwright pass no Mismatch
- [ ] P08-UI-07 `dev-log-explorer` — Playwright pass no Mismatch
- [ ] P08-UI-08 Export dialog + diagnostic report preview — Playwright pass no Mismatch

## Acceptance
- [ ] P08-20 Scores trace to recorded test results
- [ ] P08-21 Restore recovers valid data
- [ ] P08-22 Failure modes have reproducible tests and useful diagnostics
- [ ] P08-23 Security claims match implemented controls

## Approved features to build (documentation/specs/FEATURES.md, approved 2026-10-29)
- [ ] P08-F01 F-ADM-01 Overview dashboard — acceptance test written first
- [ ] P08-F02 F-ADM-07 Integrity centre — acceptance test written first
- [ ] P08-F03 F-ADM-08 Cross-class reports — acceptance test written first
- [ ] P08-F04 F-ADM-09 Toolchain manager — acceptance test written first
- [ ] P08-F05 F-ADM-11 Audit log — acceptance test written first
- [ ] P08-F06 F-ADM-16 Diagnostics hub — acceptance test written first
- [ ] P08-F07 F-TCH-15 Manual grade override with a required reason (audited) and comments… — acceptance test written first
- [ ] P08-F08 F-TCH-16 Rejudge — acceptance test written first
- [ ] P08-F09 F-TCH-19 Gradebook with export (CSV/Excel) — acceptance test written first
- [ ] P08-F10 F-TCH-20 Question analytics — acceptance test written first
- [ ] P08-F11 F-ADM-12 (carried from P04-F05b) Data-retention rules and school logo in system settings — acceptance test written first; retention rules apply to the data P08 reports on; the logo appears on reports; added to the existing `SystemSettingsService` and Settings page (Guard, audit, UI-GATE for any new section)
- [ ] P08-F12 F-ADM-18a Lockout per lab PC and account for network sign-ins (s112 finding, SECURITY.md §14) — acceptance test written first: 5 wrong passwords from LAB-01 lock the account on LAB-01 only; the right password from LAB-02 still signs in; the desktop count is unchanged; still one generic failure (D-042), still audited with the lab PC; the atomic count of s92 kept; **guard against guessing across PCs:** the lab PC reports its own name (§12), so a per-PC count alone would let someone invent names for unlimited guesses: keep an overall cap per account on the network (e.g. 20 wrong passwords across all lab PCs lock it on the network), and count unknown or blocked PC names against that cap (design detail decided in P08, owner reviews)
- [ ] P08-F13 F-ADM-18b **Unlock** a locked account on the teacher's PC without a password reset (s112 finding) — acceptance test written first: Guard (same permission as reset), audited (`AccountUnlocked`), clears every lock of the account (desktop and per lab PC), leaves the password and `MustChangePassword` unchanged; button on the locked row of the accounts page (`teacher-account-management` template, UI-GATE re-pass)

## Closing
- [ ] P08-CLOSE-01 Full Playwright regression of the whole app, no Mismatch
- [ ] P08-CLOSE-02 `dotnet test` output in Closing Report
- [ ] P08-CLOSE-03 `/code-review` + `/security-review` on the phase diff
- [ ] P08-CLOSE-04 Docs: DEBUGGING.md, LOGGING_AND_DIAGNOSTICS.md, SECURITY.md
- [ ] P08-CLOSE-05 Phase Closing Report + phase-report output + end-of-session question
- [ ] P08-CLOSE-06 Owner sign-off; merge + tag `phase-08-complete`
