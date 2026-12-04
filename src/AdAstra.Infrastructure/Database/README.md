# src/AdAstra.Infrastructure/Database

SQLite through EF Core (D-027): the DbContext, the entity classes, and DatabaseInitializer, which migrates the database at start-up and turns failures into plain-language problems.

- `SqliteBackupService.cs` — P04-06/07 `IBackupService`: online backup (`SqliteConnection.BackupDatabase`) to `backups\adastra-<UTC stamp>.db`, `PRAGMA integrity_check` on the copy; restore stages and validates the file (intact, Ad Astra migration history, not newer than this app), saves a `-before-restore` safety copy, swaps the file, re-runs start-up (migrations, WAL), signs out and writes an audit row.
