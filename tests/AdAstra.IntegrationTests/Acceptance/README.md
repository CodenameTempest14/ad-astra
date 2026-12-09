# Acceptance

Phase acceptance lines proven end to end over the real services and a real SQLite file (s60).

- `PhaseFourBed.cs`: every Phase 4 service on one database made by the normal start-up path. `Restart()` drops every
  connection and builds the services again, as a closed and re-opened app would. `Snapshot()` reads every table (except the
  audit log) with plain SQL, plus the backup folder's file names. Two equal snapshots mean nothing changed.
- `UnauthorisedOperationsAcceptanceTests.cs`: **P04-21**. Every guarded service method is refused for callers who lack
  the permission, audited and without side effects. Reflection keeps the table complete. A signed-in session is checked
  against the account as it is now (SECURITY.md §10).
- `RestartSurvivalAcceptanceTests.cs`: **P04-20**. Everything P4 stores is written through the services, the app is
  "restarted", and every row, audit entry, read and password must be the same and still work. A restore survives a
  restart.
- `DatabaseIntegrityAcceptanceTests.cs`: **P04-22**. `integrity_check` and `foreign_key_check` after every kind of
  write (live file and every backup), the catalogue of foreign keys / unique indexes / CHECKs, and all-or-nothing writes
  (failures planted with a test-only trigger) (DATABASE.md §2.1).
- `QuestionBankAcceptanceTests.cs`: **P05-F02 / P05-F03**. One teacher story each for the question bank (personal and shared, filters, clone) and coding questions (statement, starter code, visible and hidden tests, no hidden text for a student). Added after the service tests, proven by mutation.
