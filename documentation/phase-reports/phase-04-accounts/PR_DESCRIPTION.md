## Phase 4: Accounts and Persistence

Merges `codenametempest14` into `main`. The owner signed Phase 4 off on 2026-12-07 (session s62). This pull request is the review step before the merge.

### What this phase delivers
- Accounts: sign-in, first-run setup, password change and reset, forced password change, teacher accounts.
- Persistence: SQLite database with migrations, backup and restore, backup retention (7 / 4 / 12).
- Administrator screens: account management, academic structure (terms, classes, sections, enrolment), roster import from a spreadsheet, system settings.
- A service-layer permission Guard and an audit trail (`AuditEvents`). The service layer decides, hiding a button is not security.

### Evidence
- Build clean (warnings are errors); **1194 tests** pass.
- Full Playwright regression: **26 of 26 UI elements, every state, 4 themes, no Mismatch**.
- Real-window scripts run: `app-login`, `app-smoke`, `app-gate`, `app-accounts`, `app-backup`, `app-focus-ring`.
- The owner walked a password reset from the screen to the `Users` and `AuditEvents` rows.
- `/security-review` on s58–s61: nothing at confidence 8 or above. `/code-review medium`: 5 findings, 1 false, 4 nits recorded and not fixed.

### Where to start reading
1. `documentation/phase-reports/phase-04-accounts/PHASE_CLOSING.md` — what was built, decisions, what was run, what is uncertain.
2. The Close Reports of sessions s58–s61 (`documentation/phase-reports/phase-04-accounts/sessions/`) — the last stretch, which the reviews covered.
3. `src/AdAstra.Application/Accounts/Authorization.cs` and the Guard — the permission checks.

### Known limits
- Student code is still **not sandboxed** (`SECURITY.md` section 1).
- The reviews covered s58–s61, not the whole phase as one diff. Earlier sessions' own checks are in their Close Reports.
- Not built on purpose: **P04-F05b** (school logo, retention rules, default assessment policies; deferred by the owner) and **P04-F06b** (teacher creates a class; ruled out by the owner, only the administrator creates classes).
- The refused path of the password-reset trace was not walked by hand (a teacher has no way to ask for it).
- Several UI targets were approved by the agent under auto-pilot (`approvedBy` in `design/targets/approved.json`); the owner confirmed them in review.

### After the review
Merge needs the owner's yes, naming `main`. Then the tag `phase-04-complete` is created and checklist item P04-CLOSE-06 is ticked. P05 does not start before that.

🤖 Generated with [Claude Code](https://claude.com/claude-code)
