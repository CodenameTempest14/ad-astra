# tests/AdAstra.IntegrationTests/Database

Tests that use real SQLite files in a temp folder (initialisation, migration, damaged files, blocked folders).

- `DatabaseInitializerTests.cs` — start-up open/migrate/WAL and the plain problems (P02-05).
- `DataAccessPatternTests.cs` — the one-context-per-operation pattern (P04-05).
- `AccountsSchemaTests.cs` — rules the database itself enforces on the accounts tables: case-insensitive unique usernames, CHECK on Status/Role/Outcome, no-cascade foreign keys, UTC times, no model change without a migration (P04-01).
- `AccountsMigrationTests.cs` — an `Initial`-era database with rows is upgraded and keeps them; no table drop or rebuild (P04-01).
- `AcademicMigrationTests.cs` — an `Accounts`-era database with accounts, roles, audit rows and a setting is upgraded by the `AcademicStructure` migration and keeps them; no table drop, rebuild or change to `Users` (s52).
- `RunLimitMigrationTests.cs` — an `Assessments`-era database with an assessment is upgraded by `AssessmentRunLimit`; the row keeps its values with an unlimited run limit; the step is one `ADD COLUMN` (s81).
- `NetworkMigrationTests.cs` — an `AssessmentRunLimit`-era database with a published assessment is upgraded by `ClassroomNetwork` and keeps its rows; the step only creates tables; then the rules the database itself holds: one attempt per student and assessment, a re-sent submission key refused in its attempt (allowed in another), submission numbers, one result per frozen test, one draft per question, unique token hashes and lab PC names, status words agreeing with their times, and what a delete takes or is refused (s91).
