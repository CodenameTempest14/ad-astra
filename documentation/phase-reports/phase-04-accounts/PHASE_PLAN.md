# Phase 4 — Accounts and Persistence: phase plan (s37)

## Context
Phase 3 is complete (tag `phase-03-complete`). Today the app runs as a placeholder "Sample Teacher" (`ShellRole.Teacher`, `NavCatalog.cs`), and the database (`AdAstraDbContext`, migration `Initial`) holds only `SchemaInfo` and `AppEvent`. Phase 4 adds real local accounts, roles enforced in services, the first real tables, backup/restore and audit events, plus the approved admin features F-ADM-02/03/04/10/12 and F-TCH-02. The checklist is `documentation/phases/phase-04-accounts.md` (36 items). The owner approves this plan and then decides at the phase end. In between, the agent works on auto-pilot this session.

## Owner decisions taken in s37 (go into DECISIONS.md as D-037..D-040)
- **D-037 Password hashing:** PBKDF2-HMAC-SHA256, 600,000 iterations, 16-byte random salt, 32-byte hash. Built into .NET (`Rfc2898DeriveBytes.Pbkdf2`) and compared with `CryptographicOperations.FixedTimeEquals`. The stored format carries its own settings (`PBKDF2-SHA256$600000$<salt>$<hash>`), so a later upgrade rehashes the password at the next sign-in.
- **D-038 First administrator:** when the database has no accounts, the login page shows a "Create the administrator account" state (built from the `shared-login` + `form-controls` templates). P9's `shared-first-run-setup` wraps it later. There is no default password.
- **D-039 Excel import:** ClosedXML (MIT, offline). The same package is reused for the .xlsx exports later (D-019). CSV is read with our own small parser, tested.
- **D-040 F-TCH-02:** the service (a teacher's classes and rosters) is built and tested in P4; its screen comes with `teacher-dashboard` in P5. P04-F06 is ticked with that note.

## Agent design choices (defaults; recorded in the Opening Report, owner can change them)
1. **Layers.** Entities move to `AdAstra.Domain` (it is empty today). Application services and the `IAppDbContext` / `IAppDbContextFactory` interfaces go in `AdAstra.Application`. EF configuration, migrations, the PBKDF2 hasher, SQLite backup and the ClosedXML reader go in `AdAstra.Infrastructure`. Screens call services only.
2. **Data-access pattern (P04-05):** one short-lived context per service operation, through the factory. No generic repository. EF parameterises every query. Operations that change several rows use one `SaveChanges` or an explicit transaction. Raw SQL is allowed only for PRAGMAs and always with parameters. Foreign keys stay on, WAL stays on (D-027).
3. **Authorization (P04-04/21):** one `ICurrentSession` holds the signed-in `Actor` (user id + roles). Every service method starts with `Guard.Require(actor, Permission.X)`. A refusal throws `NotAuthorizedException` and writes an audit event. Tests call the services directly as a Student or Teacher actor and prove that admin actions are refused even though the UI hides them. The same `Actor` is what the P06 host will check per request.
4. **Roles (D-007):** a `UserRoles(UserId, Role)` table. Allowed combinations are Student alone, Teacher, or Teacher + Administrator; any other combination is refused by the service and by a test. The last active administrator can't be deactivated or lose the role.
5. **Accounts:** users are deactivated, never deleted, so that later records keep their owner. Usernames are unique and case-insensitive; students use their student number. Lockout: 5 failed sign-ins lock the account for 15 min, and an administrator can unlock it. A reset password must be changed at the next sign-in. Password policy (F-ADM-12): **superseded by D-041** (at least 8 characters with upper, lower, digit and special character; minimum configurable, never below 8). Every sign-in failure shows the same message, so it doesn't reveal which usernames exist.
6. **Tables (migration P04-01 plus the academic structure):** `Users`, `UserRoles`, `AuditEvents`, `SchoolYears`, `Terms`, `Subjects`, `Sections` (a class = subject + term + name), `SectionTeachers`, `Enrolments`, `SystemSettings` (key/value with typed access), `BackupRecords`. The ERD and workflow walkthrough (OPEN-06) cover the whole MASTER-PLAN §11, including P5–P7 entities as concepts, before any migration. They live in `documentation/DATABASE.md` (Mermaid).
7. **Backup/restore (P04-06/07, F-ADM-10):**
   - A backup uses SQLite's online backup (`SqliteConnection.BackupDatabase`) to `DataFolder\backups\adastra-<UTC stamp>.db`, then runs `PRAGMA integrity_check` on the copy and records it in the history.
   - Scheduled backups run daily while the app is open (`TimeProvider` timer); a missed one runs at the next start.
   - A restore checks the file (integrity and Ad Astra's `SchemaInfo`; a newer schema than this app is refused), makes a safety backup of the current database, releases all connections, swaps the file, runs the migrations and signs the user out.
   - The restore is tested by actually restoring and reading the data back.
   - The ACL of the backup folder is checked and written up in SECURITY.md.
8. **Audit (P04-08):** `AuditEvents` records actor, action, target, outcome and time. A test scans the audit rows and the Serilog output after sign-in, password reset and import, and fails if a password value appears. `AppEvent` stays for app-level events.
9. **Shell:** the app starts at sign-in. `ShellRole` gains Administrator; administrators see extra rows (Accounts, Academic structure, Class import, Backup & restore, Settings). Sign out is wired, and "Change password" opens from the user menu. A student who signs in sees a placeholder home until P7.
10. **Checklist addition (needs this approval):** add UI items **P04-UI-05 `admin-academic-structure`, P04-UI-06 `admin-class-import`, P04-UI-07 `admin-system-settings`**. All three templates are Approved for P4, and features F03/F04/F05 need these pages. Also fix the stale `PHASE_INDEX.md`.

## Templates
Approved: `shared-login`, `teacher-account-management`, `teacher-backup-restore`, `admin-class-import`, `admin-academic-structure`, `admin-system-settings`, `password-field`, `avatar`, plus reused `form-controls`, `data-table`, `modal-dialog`. **OPEN-07:** targets for `login-form-panel`, `account-list-table`, `account-filter-bar`, `account-create-edit-dialog`, `password-reset-dialog`, `change-password-dialog`, `confirm-destructive-dialog`, plus the login states (error, locked, first-run). They are built from the shared templates and approved by the agent under auto-pilot, then reviewed by the owner.

## Order of work (about 10–12 sessions; a few items per session, ask to refresh when long)
1. **s37:** OPEN-01..03 (Opening Report with the decisions above, Phase 4 brief, D-037..040, checklist additions, PHASE_INDEX fix), OPEN-04 best-practice re-check (OWASP Password Storage, NIST 800-63B, SQLite backup API, EF Core docs), OPEN-05 repo state table.
2. OPEN-06 ERD + workflows → OPEN-07 targets.
3. P04-05 pattern + entities move + P04-01 migration (tested on a copy of an existing `Initial` database) + P04-02 hasher (test-first: known vector, wrong password, rehash).
4. P04-03/03a/04 authentication, roles, guards + P04-08 audit.
5. F01 accounts service, F03 academic structure, F06 my-classes service, F05 settings service (acceptance tests first).
6. P04-06/07 + F04 backup/restore, then F02 import (preview + error report before saving; CSV and .xlsx fixtures with fake names only).
7. UI, one page at a time through the UI-GATE: UI-01 password-field + avatar → UI-02 login → UI-03 accounts (+ dialogs) → UI-04 backup/restore → UI-05 academic structure → UI-06 import → UI-07 settings.
8. Acceptance P04-20..23 (owner traces "reset a password" from UI to database), then CLOSE-01..06 (regression, `dotnet test`, `/code-review` + `/security-review`, DATABASE/SECURITY/DEBUGGING docs, Closing Report, sign-off, PR, tag; ask before every push/merge).

## Critical files
- `src/AdAstra.Infrastructure/Database/AdAstraDbContext.cs`, `Entities.cs` (moves to Domain), `Migrations/`, `DatabaseInitializer.cs` (reused for the restore re-open)
- `src/AdAstra.Application/AppPaths.cs` (add `BackupsFolder`), new `Accounts/`, `Academic/`, `Backup/`, `Security/` folders
- `src/AdAstra.Desktop/App.xaml.cs` (DI: factory, services, session)
- `src/AdAstra.UI/Components/Shell/NavCatalog.cs`, `ShellLayout.razor`, `AppRoot.razor` (sign-in gate)
- `tests/AdAstra.UnitTests`, `tests/AdAstra.IntegrationTests` (real SQLite file per test), `tests/ui-visual` (passes, app-smoke sign-in)

## Verification
- Test-first for every rule (each test watched failing first); `dotnet build AdAstra.slnx` with 0 warnings; full `dotnet test --solution AdAstra.slnx`.
- Integration tests against a real SQLite file: restart survival (P04-20), restore round-trip, migration on an `Initial`-era database, FK/unique constraints (P04-22).
- Service-level authorization tests for every admin operation run as a Student or Teacher actor (P04-21).
- App: `npm run app-smoke` extended to sign in; Playwright pass per page with no Mismatch; full regression at close; theme-check after UI work.
- Owner walkthrough P04-23.
