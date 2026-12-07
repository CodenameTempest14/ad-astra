# Phase 04 — Accounts and Persistence — Opening Report — 2026-12-03

- **Objective:** local accounts, enforced roles, durable and recoverable data (MASTER-PLAN §13 Phase 4).
- **Entry criteria check:** Phase 3 signed off — **met**: tag `phase-03-complete` exists (`git tag`, on `8670884`), PR #7 merged into `origin/main` (`git branch -r --contains 8670884` → `origin/main`), P03-CLOSE-06 ticked.
- **Repo-derived state table** (from `node tools/phase-report.mjs` and the repo, 2026-12-03, s37):

| Checklist section | Done | State |
|---|---|---|
| Opening (7) | 0 → 5 after this report | in progress (OPEN-06 ERD, OPEN-07 targets next) |
| Work items (P04-01..08, 03a) | 0 / 9 | not started |
| UI pages (P04-UI-01..07) | 0 / 7 | not started (UI-05..07 added s37, plan decision 10) |
| Acceptance (P04-20..23) | 0 / 4 | not started |
| Approved features (F01..F06) | 0 / 6 | not started |
| Closing (6) | 0 / 6 | not started |

  What already exists in the repo for this phase:
  - `AdAstra.Infrastructure/Database`: `AdAstraDbContext` with only `SchemaInfo` and `AppEvent`; one migration `20261201050831_Initial`; `DatabaseInitializer` (migrate, WAL, every failure explained as a `UserFacingProblem`).
  - `AdAstra.Domain` is empty (README only).
  - The shell runs as a placeholder "Sample Teacher" (`ShellRole.Teacher` only, `NavCatalog.cs`); Sign out is not wired.
  - `AppPaths` has no backups folder yet.
  - Templates Approved for P4 (registry): `shared-login`, `teacher-account-management`, `teacher-backup-restore`, `admin-class-import`, `admin-academic-structure`, `admin-system-settings`, `password-field`, `avatar`. None has a UI-GATE target yet.
- **Approved plan:** [PHASE_PLAN.md](PHASE_PLAN.md) (approved by the owner in plan mode, s37). Owner decisions D-037..D-040 (DECISIONS.md). Agent design choices 1–10 are in the plan; the owner can change any of them at review.
- **UI inventory for this phase:** pages `shared-login` (default, error, locked, first-run), `teacher-account-management`, `teacher-backup-restore`, `admin-academic-structure`, `admin-class-import`, `admin-system-settings`; components `password-field`, `avatar`; sections/dialogs `login-form-panel`, `account-list-table`, `account-filter-bar`, `account-create-edit-dialog`, `password-reset-dialog`, `change-password-dialog`, `confirm-destructive-dialog` (OPEN-07).
- **Context brief:** `documentation/context/phase-04-brief.md`.
- **Best-practice re-check (P04-OPEN-04):** done from the web in s37 (2026-12-03), before any code. Pages read and what they settle:
  - **OWASP Password Storage Cheat Sheet:** PBKDF2-HMAC-SHA256 "600,000 iterations"; a unique salt per password; store algorithm and work factor with the hash; upgrade the work factor "when the user next authenticates". → D-037 as planned.
  - **OWASP Authentication Cheat Sheet:** answer with a **generic error message** whether the username is wrong, the password is wrong, or the account is **locked or disabled**; response time should not reveal which check failed. Lockout counters belong to the account; no fixed threshold is prescribed (example: 10 minutes, or growing delays).
  - **NIST SP 800-63B rev 4:** passwords used as the only factor need **a minimum of 15 characters** (8 only when used with another factor); composition rules SHALL NOT be imposed; periodic change SHALL NOT be required; check new passwords against a blocklist (breached, dictionary, context words); failed attempts limited (rev 4 allows up to 100, figure from a summary, not re-read verbatim).
  - **Microsoft.Data.Sqlite "Online backup"** + sqlite.org backup page: `SqliteConnection.BackupDatabase(target)` copies the live database; it blocks other writers while it copies (fine for our size). **`VACUUM INTO`** writes a consistent snapshot to a new file and is an alternative. → plan choice 7 stands (`BackupDatabase`), `VACUUM INTO` kept as the fallback.
  - **Two plan points corrected by these sources (owner questions below):** plan choice 5 said "NIST: minimum 8"; rev 4 says 15 for password-only sign-in. The `shared-login` "locked" state conflicts with OWASP's generic-message rule.
- **Risks and assumptions:**
  - Phase 4 is large (now 39 items, 7 pages). It is spread over about 10–12 sessions, a few items each.
  - Restoring a database while the app holds connections: all connections must be released first (`SqliteConnection.ClearAllPools`); proven by an integration test.
  - PBKDF2 at 600,000 iterations costs roughly a few hundred ms per sign-in (to be measured). 40 students signing in at once on the host (P06) could queue; measured in P06, not here.
  - Moving entities to `AdAstra.Domain` changes namespaces in the migration snapshot; the new migration must be checked against the `Initial` database (no table drop/recreate).
- **Owner decisions needed:** both answered at the s37 close: (1) password policy **D-041** (at least 8 characters with upper, lower, digit and special character; differs from NIST rev 4, recorded); (2) **D-042** one generic sign-in message, locks shown to teachers on the account list (option a).
- **Owner approval to start:** approved 2026-12-03 (plan mode, s37).
