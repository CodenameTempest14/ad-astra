# Phase 04 — Accounts and Persistence — Closing Report — 2026-12-07 (signed off by the owner 2026-12-07; merged into main as f16c926)

[P04 · Accounts and Persistence · 41/43 done · 0 blocked · templates 79/79 · unverified 0]

Written for: the owner, who reviews and signs off the phase, and Shem, who reviews the pull request.

- **What was built:** local accounts with enforced roles and durable, recoverable data. PBKDF2 password hashing (D-037); sign-in with lockout; first-administrator set-up (D-038); the roles Student, Teacher, Administrator and a `Guard` that checks the account as it is now, in every service; audit events with no secrets; accounts moved to the database (theme on the account row); account management; academic structure (years, terms, subjects, sections); class-list import from CSV and .xlsx with a preview; system settings; manual and daily scheduled backup with restic-style retention, and restore with a safety copy; "my classes and rosters" (service only, D-040).
- **Acceptance criteria:** met for P04-01…09, UI-01…07, 20…23, F01…F06 and CLOSE-01/03/04. CLOSE-02 and CLOSE-05 are met by this report (ticked). **CLOSE-06 is the owner's sign-off, not done.** Not built, on purpose: **P04-F05b** (school logo, data-retention rules, default assessment policies; deferred by the owner, s57) and **P04-F06b** (teacher creates a class; ruled out by the owner 2026-12-07: only the administrator creates classes). The phase report counts 41/43: the two items left are CLOSE-06 (the sign-off) and the deferred P04-F05b; the ruled-out P04-F06b is not counted.
  - Restart survival (P04-20), refusal by every service (P04-21, 36 guarded methods x the callers lacking the permission = 98 calls) and database integrity (P04-22) are acceptance tests in `tests/AdAstra.IntegrationTests/Acceptance/` over one real SQLite file.
  - P04-23 (s61): the owner reset a password in the real window and we read the rows: the `PasswordReset` audit row (actor, target, outcome, no password) and `MustChangePassword = 1`; the stored hash is not the password.
- **Full Playwright regression pass (CLOSE-01): DONE (s61).** All **26 elements with targets, every state, 4 themes, through the real app: 26 of 26 "No Mismatch"** ([log](2026-12-07_s61_REGRESSION_PASS.log); reports in `design/captures/phase-02/2026-12-07_s61-regress/`). The only Acceptable deviations are the ones the owner already explained for `admin-academic-structure` (at most 0.03 % of pixels). No template changed in the regression, so there are no new baselines; the `last-pass.json` of each target records this run. Also run: `app-login`, `app-smoke`, `app-gate`, `app-accounts`, `app-backup`, `app-focus-ring`.
- **Test suite (CLOSE-02):** `dotnet build AdAstra.slnx` 0 warnings; `dotnet test --solution AdAstra.slnx`: **1194 run, 1194 passed, 0 failed, 0 skipped** (unit 22.8 s, integration 59.8 s; [full output](2026-12-07_s61_DOTNET_TEST.log)). Phase 3 closed at 383. Many rules were also checked by mutation (a deliberate break that must turn a test red, restore proven); the s60 `-wal` delete mutation survived and is recorded.
- **Reviews (CLOSE-03):** `/security-review` on the s58–s61 diff: nothing at confidence 8 or above. `/code-review medium` on the same diff: 5 findings; 1 false (the audit write cannot throw out of the prune), 4 nits recorded, none fixed (table below). **Limit of the review:** it covered the commits since the last merge into `main` (s58–s61), not all of Phase 4 as one diff; the earlier sessions' own checks are in their Close Reports. The owner decides whether a one-diff review of the whole phase is wanted.

  | # | Finding | Carried to |
  |---|---|---|
  | 1 | Scheduled timer is not re-armed after a restore | P08 |
  | 2 | One-shot 24 h timer may fire late after sleep or hibernate | P08 |
  | 3 | Focus-ring rule is broad (`input-group-flat`, `:focus-within`) | only if another flat group appears |
  | 4 | One extra database query per guarded call | P06 (when the host serves many students) |
- **Documentation updated:** `DATABASE.md` (ERD, rules, 2.1), `SECURITY.md` (sections 9 backup files, 10 who may do what), `DEBUGGING.md` (new section 8: the database will not open or a migration failed), `DECISIONS.md` (D-037…D-043), `FEATURES.md`, the phase checklist and every session's Close Report.
- **Templates:** all phase UI elements are Approved and passed (registry 79/79). Several targets are **agent-approved** under auto-pilot (the `approvedBy` field in `design/targets/approved.json`); the owner confirms them with this review.
- **Known limitations and technical debt:**
  - `ListBackups()` is not guarded (names, sizes and times in the app's own folder only); guarding it needs an `IBackupService` change. Owner's decision.
  - The Print button of the import page (window.print with print CSS) was not run.
  - `/dev/components` and `/dev/editor` are open without a session; close them in the shipped build (P8/P9).
  - Temporary passwords are shown once and never stored; nothing recovers a lost one except another reset.
  - A teacher cannot reach `/accounts` (the sidebar hides it, and the window has no address bar); the real protection is the `Guard` and its tests.
  - The first-run page keeps "at least 8 characters" on purpose (settled s57).
  - Student code is still not sandboxed (SECURITY.md section 1, Phase 3).
- **Carried into the next phase:** P05/P07 register one shared `ConcurrencyLimitedExecutor` (D-036) and run toolchain detection at start-up; every new migration is tested on a database with rows (`AccountsMigrationTests` pattern, no `DROP TABLE` or `ef_temp_`); the P06 host must stop serving before a restore; the timer nits above; the teacher screens of F-TCH-02 come with `teacher-dashboard` in P5; the deferred F05b groups (retention rules need P08).
- **Which parts were actually run, and what is uncertain:** **Run:** build, 1194 tests, the 26-element regression, the real-window scripts above, the owner's walk from the screen to the rows (twice, s61), a security review and a code review. **Uncertain:** (1) the refused path was not walked by hand (the teacher has no way to ask for it); (2) the focus-ring check never failed without the fix, the owner's screenshot is the only "before"; (3) the review scope (see Reviews); (4) the open decisions below were taken by the agent in auto-pilot and are not yet all confirmed.
- **Owner walkthrough:** 2026-12-07 (s61): a password reset from `/accounts` to the `Users` and `AuditEvents` rows, a teacher account created and signed in with a forced password change; the owner also found and had fixed the focus-ring bug. Open questions: see the list below.
- **Decisions still open for the owner's review:** the 9 s60 decisions (including whether `ListBackups()` gets a guard); the 10 s56 decisions; the s52 and s53 decisions if not yet confirmed (listed in `CURRENT_STATE.md`); the code-review triage above.
- **Owner sign-off:** **signed off by the owner, 2026-12-07 (s62)**, with the s56, s58 and s60 decisions confirmed (`ListBackups()` stays unguarded). The s52/s53 decisions and the code-review nits were not mentioned in the sign-off and stay as listed.
- **Git tag:** `phase-04-complete` on `f16c926` (PR #9, reviewed by Shem, merged into `main`; tag created locally in s62, pushed only on the owner's yes)

## Phase report
```
Phase                          done prog todo BLOCKED ruled total    %
Phase 0 Kickoff, Requirements,   45    0    0       0     0    45 100%
Phase 1 Brand, Design System,    35    0    0       0     0    35 100%
Phase 2 Foundation and App She   50    0    0       0     0    50 100%
Phase 3 Execution Engine         31    0    0       0     1    32 100%
Phase 4 Accounts and Persisten   41    0    2       0     1    44  95%
Phase 5 Teacher Assessment Bui    0    0   38       0     0    38   0%
Phase 6 Classroom Network and     0    0   45       0     0    45   0%
Phase 7 Student Workspace and     0    0   46       0     0    46   0%
Phase 8 Reporting, Diagnostics    0    0   41       0     0    41   0%
Phase 9 Packaging and Classroo    0    0   25       0     0    25   0%

Status line:
[P04 · Accounts and Persistence · 41/43 done · 0 blocked · templates 79/79 · unverified 0]
```
