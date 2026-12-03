# tests/AdAstra.IntegrationTests/Database

Tests that use real SQLite files in a temp folder (initialisation, migration, damaged files, blocked folders).

- `DatabaseInitializerTests.cs` — start-up open/migrate/WAL and the plain problems (P02-05).
- `DataAccessPatternTests.cs` — the one-context-per-operation pattern (P04-05).
- `AccountsSchemaTests.cs` — rules the database itself enforces on the accounts tables: case-insensitive unique usernames, CHECK on Status/Role/Outcome, no-cascade foreign keys, UTC times, no model change without a migration (P04-01).
- `AccountsMigrationTests.cs` — an `Initial`-era database with rows is upgraded and keeps them; no table drop or rebuild (P04-01).
