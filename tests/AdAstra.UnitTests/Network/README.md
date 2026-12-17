# Network (unit tests)

Fast tests for the classroom-network rules of Phase 6 that need no server: the connection code and the pin
(D-046), and `HostContractShapeTests`, the shape half of the hidden-data contract (D-049): what a
student-facing response type may hold.
`SubmissionOutboxTests`, `LabOutboxStoreTests` and `HostLinkTests` (s105, P06-14) hold the lab PC's queue order, its
encrypted keeping, and the reconnect backoff (with `FakeTimeProvider`).
`VisibleTestRunnerTests` (s107, P06-15) hold the lab PC's Run against a scripted engine: visible tests only, each by its
own rule, compile error once, Ad Astra's failure as "could not run", cancel; and that the student view carries the rule.
Tests that start a real host are in `tests/AdAstra.IntegrationTests/Network/`.

`PackageFileTests` (s113, P06-16) hold the USB package file: round trip, manifest fields, nothing of the exam readable
without the passphrase, fresh salt and nonce, wrong passphrase, NFC, every edited byte refused, kind / version / iteration
bounds, files that are not packages, size cap, passphrase length. Not `Fast`: each seal and open runs PBKDF2 at 600,000.
Since s114 they also hold `PackageSecret` (one key per label, another export = other keys, the payload key not handed out).

`OfflineExamsTests` (s114, P06-17) hold the exam taken offline from a package: username rule before the passphrase, the
host's window and deadline rules on the lab clock, resume with the first start time after a restart, another student on
the same PC sees nothing, drafts and Submit presses (order, numbers, limit, deadline), the sweep, and no username,
package id, title or code in any path or file byte. Not `Fast` (PBKDF2 per start).

`ResultsPackageFileTests` (s115, P06-18) hold the results file: it opens with the passphrase alone, the manifest (kind,
both ids, the assessment's salt), nothing readable, the exact key derivation (label + results id), the kinds kept apart,
every edited id or byte refused. `OfflineResultsExportTests` (s115, P06-18) hold the export on the lab PC: every student
of the package once, no one from another package, drafts and presses with their keys, nothing deleted, a deleted record
(no start time; earlier presses before a new start), the refusals, and the list of students (unreadable, swept with its
last student). Both not `Fast`.
