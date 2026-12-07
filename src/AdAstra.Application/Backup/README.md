# src/AdAstra.Application/Backup

Backup and restore contract (Phase 4, F-ADM-10).

- `IBackupService.cs` — `IBackupService` (`CreateBackupAsync`, `ListBackups`, `RestoreAsync`) and its result types `BackupFile`, `BackupResult`, `RestoreResult`. Both operations need `Permission.ManageBackups`; failures come back as a `UserFacingProblem`. Implemented by `AdAstra.Infrastructure/Database/SqliteBackupService.cs` (SQLite online backup, checked copy, validated restore with a safety copy).
- `IBackupService.CreateScheduledBackupAsync` (s59) — the daily backup the app makes by itself: same checked copy, file name ends in `-scheduled`, audit row without a user, no permission check (no person asks for it; it only adds a file). One lock keeps backups and restores apart.
- `ScheduledBackupRunner.cs` (P04-F04, s59) — `BackupSchedule` (the pure rule: last backup read from the file names, a `-before-restore` copy does not count; due a day after the last one, at once if missed, never more than a day away) and `ScheduledBackupRunner` (one-shot `TimeProvider` timer, re-armed a day later after success or an hour later after failure). Started in `App.xaml.cs` after the database opened, never in visual-test mode. Tests: `tests/AdAstra.IntegrationTests/Accounts/ScheduledBackupTests.cs`.
- `BackupRestoreViewModel.cs` — the rules of the `/backup` screen (P04-UI-04).
