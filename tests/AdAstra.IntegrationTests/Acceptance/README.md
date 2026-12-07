# Acceptance

Phase acceptance lines proven end to end over the real services and a real SQLite file (s60).

- `PhaseFourBed.cs`: every Phase 4 service on one database made by the normal start-up path. `Restart()` drops every
  connection and builds the services again, as a closed and re-opened app would. `Snapshot()` reads every table (except the
  audit log) with plain SQL, plus the backup folder's file names. Two equal snapshots mean nothing changed.
- `UnauthorisedOperationsAcceptanceTests.cs`: **P04-21**. Every guarded service method is refused for callers who lack
  the permission, audited and without side effects. Reflection keeps the table complete. A signed-in session is checked
  against the account as it is now (SECURITY.md §10).
