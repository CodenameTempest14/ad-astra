# tests/AdAstra.IntegrationTests/Accounts

Account services against a real SQLite file (Phase 4). Each test makes its own database in a temp folder.

- `AuthenticationServiceTests.cs` — P04-03: first administrator (D-038), sign-in, one failure for every reason (D-042), one password check per attempt (dummy hash for unknown usernames), lockout 5 → 15 min on a `FakeTimeProvider`, rehash (D-037), change password (D-041), and an end-to-end scan with the real PBKDF2 hasher that no password lands in any stored row. Uses a fast counting stand-in hasher elsewhere.
- `AuthorizationTests.cs` — P04-04/21: `Guard` (refusal throws and writes one `Refused` row; nobody signed in refused), `CurrentSession`, `AccountAdministrationService` run as Student / Teacher / Administrator actors (admin actions refused, data untouched), D-007 role combinations, last active administrator, and own-password change decided by the actor.
