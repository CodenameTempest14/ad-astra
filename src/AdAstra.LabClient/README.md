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
- `LabHostConnector` (s104) — the real `IHostConnector` of the connect screen (P06-UI-01): an `HttpHostClient` pinned by
  the typed code, sending this PC's Windows name.
- `LabDraftStore` / `AttemptDrafts` — the encrypted drafts (s103, SECURITY.md §13). Lab Windows accounts are pooled, so
  the key is the attempt's own (`AttemptResponse.DraftKey`, from the host), held only in memory. One AES-256-GCM file per
  host, attempt and question (`{host tag}/{attempt}/{question}.draft`); a wrong key, a changed or moved file reads as no
  draft. `Wipe` when handed in or over; `Sweep` deletes drafts a week past their deadline (s108: the deadline is host time and the
  lab PC's clock may run ahead; no deadline: 30 days after the last save), leftover temporary files and unreadable files.
- `AttemptDrafts` is also the lab PC's `IOutboxStore` (s105, P06-14): each queued submission is one AES-256-GCM file
  `{host tag}/{attempt}/{sequence}.outbox`, bound to its number, encrypted with the same attempt key, so a crash of the lab
  app loses nothing the student handed in. `Wipe` (hand-in) leaves them; they go when the host answers, or with the sweep.
- `OfflineExams` / `OfflineExam` (s114, P06-17, D-050) — the exam taken with no network from the teacher's USB package:
  passphrase + typed username (no password), the host's window and deadline rules on the lab clock, one attempt per
  student and package kept in an encrypted `attempt.offline` record (a restart resumes with the first start time), drafts
  and Submit presses in the same lab store with keys derived from the package passphrase (`PackageSecret`). The folder is
  a keyed hash of package id and username. The Submit presses wait there for the results package (P06-18).
  `ExportResults` (s115, P06-18) writes that results package for this lab PC: every student on the package's encrypted
  list (`students.offline`, kept by every start), sealed with `PackageFile.SealResults`; it deletes nothing.

Tests: `tests/AdAstra.UnitTests/Network/HttpHostClientAnswerTests.cs` (a stub handler for what the real host never sends)
and `tests/AdAstra.IntegrationTests/Network/HttpHostClientTests.cs` (the real host over pinned HTTPS);
`tests/AdAstra.UnitTests/Network/LabDraftStoreTests.cs` (the draft store); `LabOutboxStoreTests.cs` (queued submissions on disk);
`tests/AdAstra.IntegrationTests/Network/OutboxOverTheLinkTests.cs` (queue and reconnect against a real host that goes away);
`tests/AdAstra.IntegrationTests/Network/LabConnectOverTheLinkTests.cs` (the connect screen's rules with this connector and a real host);
`tests/AdAstra.UnitTests/Network/OfflineExamsTests.cs` (the exam offline from a package);
`tests/AdAstra.UnitTests/Network/OfflineResultsExportTests.cs` (the results package a lab PC exports).
