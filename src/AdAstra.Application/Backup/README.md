# src/AdAstra.Application/Backup

Backup and restore contract (Phase 4, F-ADM-10).

- `IBackupService.cs` — `IBackupService` (`CreateBackupAsync`, `ListBackups`, `RestoreAsync`) and its result types `BackupFile`, `BackupResult`, `RestoreResult`. Both operations need `Permission.ManageBackups`; failures come back as a `UserFacingProblem`. Implemented by `AdAstra.Infrastructure/Database/SqliteBackupService.cs` (SQLite online backup, checked copy, validated restore with a safety copy).
