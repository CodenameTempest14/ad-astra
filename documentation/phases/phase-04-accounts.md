# Phase 4 — Accounts and Persistence

**Objective:** Local accounts, enforced roles, durable and recoverable data.
**Entry criteria:** Phase 3 signed off.
**Plan reference:** MASTER-PLAN.md §10, §11, §13 Phase 4.

## Opening
- [x] P04-OPEN-01 Phase 3 signed off; tag exists — tag `phase-03-complete` on `8670884` (PR #7 merged into `main`); Opening Report (s37)
- [x] P04-OPEN-02 Phase Opening Report written — `documentation/phase-reports/phase-04-accounts/PHASE_OPENING.md` (s37)
- [x] P04-OPEN-03 Phase brief written — `documentation/context/phase-04-brief.md` (s37)
- [x] P04-OPEN-04 Best-practice sources re-checked — OWASP Password Storage + Authentication, NIST SP 800-63B rev 4, Microsoft.Data.Sqlite backup, SQLite VACUUM INTO; findings and two corrections in the Opening Report (s37)
- [x] P04-OPEN-05 Repo-derived state table in the Opening Report — s37
- [x] P04-OPEN-06 Entity-relationship diagram + workflow walkthrough done before migrations (plan §11) — `documentation/DATABASE.md` §2 (Mermaid ERDs, P4 detailed, P5–P7 concepts) and §3 (11 walkthroughs incl. the six of §11) (s37)
- [x] P04-OPEN-07 Templates captured or wireframed and Approved for the elements deferred by P01-CLOSE-01: `login-form-panel`, `account-list-table`, `account-filter-bar`, `account-create-edit-dialog`, `password-reset-dialog`, `change-password-dialog`, `confirm-destructive-dialog` (built from shared-login, data-table, form-controls, modal-dialog) — s38: 7 authored wireframes in `design/templates/wireframes/` (app's bundled CSS) + `shared-login` states `locked` (D-042) and `first-run` (D-038), all captured OK (`capture-log.json`), registry 79/79 Approved; agent-approved under auto-pilot (`approvedBy` in the manifest), owner reviews. UI-GATE targets (`design/targets/`) are drawn when each screen is built (P04-UI-02/03/04).

## Work items (test-first for every rule)
- [x] P04-01 Users table + migration — s39: entities `User`/`UserRole`/`AuditEvent`/`SystemSetting` + enums in `AdAstra.Domain/Accounts.cs`; mapping in `AdAstraDbContext` (NOCASE unique username, CHECK on Status/Role/Outcome from the enum names, no-cascade FKs, UTC on read); migration `20261203111334_Accounts` (only CREATE TABLE/INDEX, read line by line). Tests first (compile-red, then run-red: `Migrate()` refuses pending model changes): `AccountsSchemaTests` (14) + `AccountsMigrationTests` (2: `Initial`-era file with rows upgraded by `DatabaseInitializer`, rows kept; script from Initial has no `DROP TABLE`/`ef_temp_`). Mutations in the migration/context each turned only their tests red (no NOCASE → 2, no CHECK → 3, CASCADE → 1, no UTC → 2). Copy of the real local `Initial`-era DB upgraded with `dotnet ef database update`: 2 migrations, 4 new tables, integrity ok, 0 FK violations (it holds no rows, so row-keeping rests on the test). `dotnet test` 408/408, `app-smoke` OK.
- [x] P04-02 Password hashing (algorithm decision recorded) — s39: decision D-037 (+ implementation note: NFKC, 10M stored-iteration cap). `IPasswordHasher`/`PasswordVerification` in `AdAstra.Application/Accounts`, `Pbkdf2PasswordHasher` in `AdAstra.Infrastructure/Security` (`Rfc2898DeriveBytes.Pbkdf2`, `FixedTimeEquals`, 600,000 iterations, 16-byte salt, 32-byte hash), singleton in `App.xaml.cs`. Tests first (compile-red): `Pbkdf2PasswordHasherTests` (25): RFC 7914 §11 vectors (bytes re-derived with Python `hashlib`, not our code), wrong passwords, D-037 shape at 600,000, rehash on fewer iterations (and never for a wrong password), 10 damaged stored values fail without throwing, NFKC. Mutations: iterations ignored → 80,000 vector red; no NFKC → Unicode test red; no rehash → 3 red. Measured: one verify at 600,000 = **63 ms** (dev PC). `dotnet test` 433/433, `app-smoke` OK.
- [x] P04-03 Authentication service — s40: `AuthenticationService` (Application/Accounts; singleton in `App.xaml.cs`) + `AccountRules.cs` (`PasswordPolicy` D-041 with the System Setting `Accounts.PasswordMinimumLength`, never below 8; `UsernameRule` ASCII letters/digits/`._-` up to 100, owner s39). Sign-in: one `SignInResult.Failed` object for unknown/wrong/deactivated/locked (D-042), reason only in the `SignInFailed` audit row, nothing typed as an unknown username stored; exactly one `Verify` per attempt (dummy hash for unknown usernames, s39 decision 11); 5 wrong → `LockedUntilUtc` = now + 15 min from `TimeProvider`, counter back to 0, `AccountLocked` audit; attempts while locked neither count nor extend; success resets the counter, clears the lock, sets `LastSignInUtc`, rehashes on `SucceededButRehash`. First administrator only while `Users` is empty, Teacher + Administrator (D-038, D-007). Change password: current password, D-041, not the same as the current one, clears `MustChangePassword`. Tests first (compile-red, then stub-red: 21/28 rules, 25/27 service): `AccountRulesTests` (28, unit) + `AuthenticationServiceTests` (27, real SQLite, `FakeTimeProvider`, counting hasher; one end-to-end test with the real PBKDF2 hasher scans every stored row for the passwords). 12 mutations, each red only in its own tests (no dummy verify, lock at 6, `>=` at the 15:00 boundary, no rehash, no reset, typed username stored, second admin, same password, locked attempts counted, no 8 floor, Unicode usernames, space not special), files restored byte for byte. `dotnet test` 488/488, `app-smoke` OK. Not yet resolved through DI by any screen (first use: P04-UI-02).
- [x] P04-03a Roles: Student, Teacher, Administrator; one account may be Teacher + Administrator (D-007); role checks in services — s41: `RoleRules.IsAllowedCombination` (Student alone / Teacher / Teacher + Administrator; none, Administrator alone and Student + anything refused) and the role → permission table in `Application/Accounts/Authorization.cs`; `AccountAdministrationService.ChangeRolesAsync` enforces it (`AccountError.InvalidRoles`). Tests first (compile-red): `RolePermissionTests` (unit, 22 cases) + `AuthorizationTests` (real SQLite). Mutations: Administrator alone allowed → 2 red; Teacher granted ManageAccounts → 3 red.
- [x] P04-04 Role checks in application services (tests prove UI-hidden actions are still rejected) — s41: `Actor` (user id + roles, `Actor.From(SignedInUser)`), `Permission`, `Guard.RequireAsync(actor, permission, action)` (async service, not static: the `Refused` audit row needs the database) → `NotAuthorizedException`; `ICurrentSession`/`CurrentSession`; `AccountAdministrationService` (change roles, deactivate, reactivate, all `ManageAccounts`) with the last-active-administrator rule; `AuthenticationService.ChangePasswordAsync(Actor?, …)` changes only the actor's own password. Tests call the services as Student / Teacher / Administrator actors: data unchanged and exactly one `Refused` row. 10 mutations (no guard in 3 methods, Guard writes no row, null actor allowed, Teacher grants, Administrator alone, no last-admin check in 2 places, deactivated admin counted), each red only in its own tests. `dotnet test` 526/526, `app-smoke` OK. Not yet used by any screen (first use: P04-UI-02 login sets `ICurrentSession`).
- [x] P04-05 Data-access layer pattern (parameterised, transactions) — s38: `AdAstra.Domain` project (entities moved), `IAppDbContext`/`IAppDbContextFactory` in Application (+ EF Core base package), `AppDbContextFactory` (Pooling off, ForeignKeys on) registered in DI; tests first (compile-red): `DataAccessPatternTests` (FK + WAL per context, hostile string stored as text, one SaveChanges all-or-nothing, uncommitted transaction rolls back), `RawSqlConventionTests` (only constant PRAGMAs), layer rules in `SolutionWiringTests`. Both guards seen failing on purpose (FK off → 0 ≠ 1; planted string-built SQL caught). `dotnet test` 392/392, `app-smoke` OK.
- [ ] P04-06 Backup
- [ ] P04-07 Restore — tested by actually restoring
- [ ] P04-08 Audit events (no passwords/secrets in logs)
- [ ] P04-09 Theme choice moves from the per-Windows-user `settings.json` onto the account row (`Users.ThemeId`, F-PLT-05; parking-lot item, added s37)

## UI pages (one at a time — UI-GATE)
- [ ] P04-UI-01 `password-field` + `avatar` components — Playwright pass no Mismatch
- [ ] P04-UI-02 `shared-login` (default, error, locked states) — Playwright pass no Mismatch
- [ ] P04-UI-03 `teacher-account-management` (+ create/edit and reset-password dialogs) — Playwright pass no Mismatch
- [ ] P04-UI-04 `teacher-backup-restore` (+ destructive confirm) — Playwright pass no Mismatch
- [ ] P04-UI-05 `admin-academic-structure` (F-ADM-04) — Playwright pass no Mismatch (added s37, approved plan decision 10)
- [ ] P04-UI-06 `admin-class-import` (F-ADM-03: preview + error report) — Playwright pass no Mismatch (added s37)
- [ ] P04-UI-07 `admin-system-settings` (F-ADM-12) — Playwright pass no Mismatch (added s37)

## Acceptance
- [ ] P04-20 Accounts and records survive restart
- [ ] P04-21 Unauthorised operations rejected by services
- [ ] P04-22 Database integrity tests pass
- [ ] P04-23 Owner traces an account operation from UI to database

## Approved features to build (documentation/specs/FEATURES.md, approved 2026-10-29)
- [ ] P04-F01 F-ADM-02 User management — acceptance test written first
- [ ] P04-F02 F-ADM-03 Bulk import of class lists from CSV/Excel with a preview and error… — acceptance test written first
- [ ] P04-F03 F-ADM-04 Academic structure — acceptance test written first
- [ ] P04-F04 F-ADM-10 Backup & restore — acceptance test written first
- [ ] P04-F05 F-ADM-12 System settings — acceptance test written first
- [ ] P04-F06 F-TCH-02 My classes & rosters (read from admin's structure; a teacher may also… — acceptance test written first (service only in P4; screen with `teacher-dashboard` in P5, D-040)

## Closing
- [ ] P04-CLOSE-01 Full Playwright regression, no Mismatch; new baselines approved
- [ ] P04-CLOSE-02 `dotnet test` output in Closing Report
- [ ] P04-CLOSE-03 `/code-review` + `/security-review` on the phase diff
- [ ] P04-CLOSE-04 Docs: DATABASE.md, SECURITY.md, DEBUGGING.md (migration failure)
- [ ] P04-CLOSE-05 Phase Closing Report + phase-report output + end-of-session question
- [ ] P04-CLOSE-06 Owner sign-off; merge + tag `phase-04-complete`
