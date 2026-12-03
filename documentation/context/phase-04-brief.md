# Phase 4 brief — what to load, what to ignore

- **Objective:** local accounts, roles enforced in services, the first real tables, backup/restore, audit events, and the admin features F-ADM-02/03/04/10/12 + F-TCH-02 (service only).
- **Load:** `documentation/phases/phase-04-accounts.md`, this brief, `documentation/phase-reports/phase-04-accounts/PHASE_OPENING.md`, the approved plan `documentation/phase-reports/phase-04-accounts/PHASE_PLAN.md`, DECISIONS D-007, D-027, D-037..D-040. MASTER-PLAN §10 (account controls) and §11 only for OPEN-06 and the migrations. `documentation/DATABASE.md` once it exists.
- **Do not load:** other phase checklists, Phase 3 execution code (`AdAstra.Execution`), `design/` images except the template of the page being built.
- **Layout:** entities in `AdAstra.Domain`; services, `Actor`/`Permission`/`Guard`, `IAppDbContext` in `AdAstra.Application`; EF configuration, migrations, PBKDF2 hasher, backup, ClosedXML reader in `AdAstra.Infrastructure`. Screens call services only.
- **Rules specific to this phase:**
  - Every admin/teacher operation checks `Guard.Require(actor, Permission.X)` in the service; a test as a Student/Teacher actor proves the refusal.
  - Never log or audit a password, hash or reset value; a test scans audit rows and the log output.
  - Users are deactivated, never deleted. The last active administrator can't be removed.
  - The ERD + workflow walkthrough (OPEN-06) comes **before** the first migration. Each migration is tested on a copy of a database made by the previous migration.
  - A restore is tested by restoring and reading the data back, not by making a backup.
  - Fixtures and screenshots use invented names only (no real student data).
- **Carry-over:** P05/P07 register one shared `ConcurrencyLimitedExecutor` (D-036): not this phase, but don't register a second engine path here.
