# AdAstra.LabClient

The lab PC's side of the classroom network (P06-13, D-048). It references **Application only**: nothing it is built
from knows SQLite, so the lab PC's code cannot open the database (`SolutionWiringTests` walks the whole reference
closure; the Infrastructure control proves the walk can see SQLite).

- `PinnedHostHandler` — the `SocketsHttpHandler` that trusts exactly one server certificate, the one matching the
  connection code (D-046). Moved here from Infrastructure in s102.
- `HttpHostClient` — `IHostClient` over that pinned link. Network trouble never throws: no answer, a timeout, a 5xx or an
  unreadable body is `Unreachable` (safe to try again), a refused certificate is `WrongHost`, a 401 is `SignedOut`, any
  other refusal is `Refused` with the host's code (`HostCallResult.RefusalCode`) and sentence. The caller's own cancel
  still throws. The session token stays in memory, in the caller's hands.

Tests: `tests/AdAstra.UnitTests/Network/HttpHostClientAnswerTests.cs` (a stub handler for what the real host never sends)
and `tests/AdAstra.IntegrationTests/Network/HttpHostClientTests.cs` (the real host over pinned HTTPS).
