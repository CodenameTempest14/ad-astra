# tests/AdAstra.IntegrationTests/Accounts

Account services against a real SQLite file (Phase 4). Each test makes its own database in a temp folder.

- `AuthenticationServiceTests.cs` — P04-03: first administrator (D-038), sign-in, one failure for every reason (D-042), one password check per attempt (dummy hash for unknown usernames), lockout 5 → 15 min on a `FakeTimeProvider`, rehash (D-037), change password (D-041), and an end-to-end scan with the real PBKDF2 hasher that no password lands in any stored row. Uses a fast counting stand-in hasher elsewhere.
- `AuthorizationTests.cs` — P04-04/21: `Guard` (refusal throws and writes one `Refused` row; nobody signed in refused), `CurrentSession`, `AccountAdministrationService` run as Student / Teacher / Administrator actors (admin actions refused, data untouched), D-007 role combinations, last active administrator, and own-password change decided by the actor.
- `SecretLeakTests.cs` — P04-08: runs every account operation with the real PBKDF2 hasher and real Serilog file logging, then scans all audit columns and log lines for passwords, the typed unknown name and stored hashes; two canary tests prove the scan can fail.
- `BackupRestoreTests.cs` — P04-06/07: backup (standalone checked file, WAL rows included, names never collide, guard) and restore (really restores, safety copy, sign-out, refuses damaged / not-ours / newer / missing files, upgrades an older schema).
- `LoginViewModelTests.cs` — P04-UI-02: the sign-in screen without a browser: right login sets the session, one message for every failure (D-042), hint from the 3rd failure, empty fields never reach the service, password cleared after every attempt, double press ignored, forced password change reported.
