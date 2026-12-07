# Backup

`BackupListTable.razor`: the backup history card (P04-UI-04, template `teacher-backup-restore`): one row per file in the backup folder, newest first, with a type word (Backup, or Safety copy for the `-before-restore` file a restore leaves), when it was made, its size and a "Restore…" button that only opens the confirmation. Presentational only.

`RestoreConfirmDialog.razor`: the destructive confirmation before a restore: names the file, says what is replaced and that a safety copy is kept and the person is signed out, and keeps the red Restore button disabled until the word RESTORE is typed (`BackupRestoreViewModel.RestoreUnlocked`). A refusal from the service shows inside it as what / why / fix. Presentational only: `Pages/BackupRestore.razor` owns the `BackupRestoreViewModel` (in `AdAstra.Application/Backup`, tested without a browser).
