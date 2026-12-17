# Network (Application)

Phase 6 classroom network: rules and contracts shared by the host and the lab client, with no server or
socket code (D-045..D-049).

- `AttemptService` (s95) — a student starts or resumes their attempt (`StartAsync`): only an assessment they are
  given (else `NotFound`), inside their own window (`NotOpenYet` / `Ended`); the host records the start and the
  deadline once (the earlier of start + own limit and own closing time); one attempt per student and assessment.
  `SaveDraftAsync` (s96) keeps one question's code of the student's own running attempt (one row, overwritten;
  `NotFound` / `Ended` / `CodeTooLong`). `SubmitAsync` (s97) hands one question's code in (D-048): the same
  key again returns the first receipt; numbered per question, the limit through `SubmissionRules.CheckNext`; Queued,
  with one audit row (`NotFound` / `Ended` / `CodeTooLong` / `LimitReached` / `KeyReused`). `ResultsAsync` (s98)
  gives the student's own results: per question the latest graded submission, visible passes, hidden tests only
  counted; score and hidden passes only once `FeedbackRules.MayShow` allows (after close = Closed or everyone's
  last end passed); `NotFound` only.
- `HostFirewall` (s101) — builds the exact `netsh` command for the one firewall rule (TCP, one port, local subnet, private and domain only); the app is not elevated, so it only shows it. `HostStatus` — what the host is doing (running, port, connection code, problem) for the screens that will show it.
- `GradingWorker` backs off a row it could not run: `RetryAfter`, doubled each time up to `MaxRetryAfter` (30 s to 5 min), never given up (s101).
- `ConnectionCode` — the code a lab PC types to trust the host: the first 80 bits of the SHA-256 of the host
  certificate, in Crockford base32 (`XXXX-XXXX-XXXX-XXXX`). The client accepts a server only on an exact match.
- `HostContracts` — the requests a lab PC sends and the responses the host sends back. Every response
  implements `IHostResponse`; the hidden-data contract test (D-049) checks every one of them. `HostApi` holds the
  paths and the lab PC header, `HostRefusal` + `HostRefusalCodes` the one refusal body (s93).
- `IHostClient` — the lab PC's way to the host; each call answers a `HostCallResult<T>` (a response, or
  unreachable / wrong host / signed out / refused). The HTTPS implementation comes with the first endpoint.
- `MyAssessmentsService` (s94) — the assessments a student sees on a lab PC: Published, given to a class of an
  active term they are enrolled in, with their own window (`AccommodationRules.Effective`); students only
  (`Permission.TakeAssessments`).
- `NetworkSessionService` — a student signs in from a lab PC (the P04 password rules through a `SignInChannel`:
  students only, lab PC named in the audit row) and gets a random token; only its SHA-256 is stored. Each request's
  token becomes an `Actor` (`AuthenticateAsync`): sliding 60-minute expiry, 8 hours at most, bound to its lab PC,
  one open session per student. `LabPcName` is the rule for a lab PC's name (D-047, SECURITY.md §12).
- `LabPcService` — an administrator lists, blocks and unblocks lab PCs (`Permission.ManageLabPcs`, F-ADM-15);
  blocking ends the PC's open sessions.
- `StudentWindows` (s95, internal) — the one rule for "which assessments is this student given, and with which
  window", shared by `MyAssessmentsService` and `AttemptService` so they cannot disagree.
- `StudentProjection` — the one way stored assessment rows become what a student receives: frozen copy
  only, tests through `TestCaseVisibility.ForStudent` (hidden tests only counted), no reference solution.
- `GradingService` / `GradingWorker` / `IHiddenTestRunner` (s99, P06-10) — the host's submission queue. `GradeNextAsync` takes
  the oldest Queued row (one conditional update, so two workers never share one), runs the student's code against every
  frozen test (hidden included) through `IHiddenTestRunner`, and writes Graded + score + one result row per test in one
  transaction. Ad Astra's own failures put the row back to Queued; `RecoverInterruptedAsync` does the same for rows a crash
  left in Grading. `GradingWorker` is the loop (parallelism, idle delay, retry skip list). Not started by the host yet (P06-07).
  Grading also writes one `SubmissionGraded` audit row (actor = the host; attempt, number and mark only) in the same transaction (s100, P06-12).
- `SubmissionOutbox` / `IOutboxStore` (s105, P06-14) — one attempt's submissions on the lab PC: kept in the store before
  anything is sent, each with its own idempotency key; sent oldest first, one round at a time; a receipt or a host refusal
  removes one, no answer / wrong host / signed out stops the round and keeps it and every later one for the next round (same key).
- `HostLink` (s105, P06-14) — the lab PC's watch on the link: Online / Reconnecting / WrongHost from every call's outcome;
  pings after 2, 4, 8, 16, then every 30 s while the host is silent; any answer brings it back Online and runs the
  "back online" work once (send the queue). The wrong host is never retried silently.
- `VisibleTestRunner` (s107, P06-15) — Run on the lab PC: the student's code against the question's VISIBLE tests only,
  through this PC's own shared engine (`ICodeExecutor`), with no host client at all, so it works with the network gone.
  Each test is judged by its own rule (`StudentTestCase.Policy()`, the rule now travels with the visible test) with the
  host's own function and limits. A compile error is found once; Ad Astra's own failure stops the Run as "could not run"
  (detail to the log only); hidden tests are only a number here.
- `HostNetworkSettings.cs` (s111, P06-UI-03) — `HostNetworkSettingsViewModel` builds what the *Classroom network* settings group shows (addresses, port, code, firewall state and words, lab PCs signed in); `FirewallRuleReader` reads the text of `netsh ... show rule` (only the exit code and English field names, anything else is *Not checked*); `HostAddressFilter` keeps private IPv4 addresses; `IHostAddresses`, `IFirewallProbe`, `IConnectedLabPcs` (via `LabPcService`) are the seams the tests fake.
- `AssessmentPackage` / `PackageFile` / `PackageExportService` (s113, P06-16, F-PLT-03, D-050) — the USB fallback's
  assessment package. `AssessmentPackage` is what a lab PC gets on the stick: one published assessment for one class
  (its window and time limit, no student, no accommodation), questions through `StudentProjection.Question`; it is an
  `IHostResponse`, so both halves of the hidden-data contract test cover it. `PackageFile` seals and opens the file: a
  zip of `manifest.json` (format, version, kind, package id, PBKDF2-SHA256 600,000 iterations + 16-byte salt, AES-256-GCM
  12-byte nonce; nothing of the exam) and `payload.bin` (tag + ciphertext), with the exact manifest bytes as associated
  data; passphrase NFC-normalised, at least 10 characters not counting outer spaces; opening checks size, zip shape,
  manifest and iteration bounds before deriving a key, and answers one `WrongPassphraseOrDamaged` for a wrong passphrase
  or any edited byte. `PackageSecret` (s114, P06-17): the one key the passphrase gives; every key in use comes from it by
  HKDF-SHA256 with its own label (payload, the lab PC's offline folder and drafts), so no key does two jobs. `PackageExportService.ExportAssessmentAsync` is the teacher's export (owner only, published only,
  a class it is given to; one `PackageExported` audit row, never the passphrase). Opening on a lab PC is P06-17.
- `ResultsPackage` (s115, P06-18, D-050) — what a lab PC's results file carries back: per student the username, first
  start and deadline (lab clock), latest drafts and every Submit press with its idempotency key. `PackageFile.SealResults`
  / `OpenResults` write and read it: the same zip, kind `results`, the manifest copying the assessment package's salt and
  iterations (the teacher opens it with the passphrase alone) and naming both ids; the key is HKDF of the package key with
  `ad-astra/package/v1/results` + the results id; the GCM tag is the signature.
