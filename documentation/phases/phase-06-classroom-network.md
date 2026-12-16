# Phase 6 — Classroom Network and Host Service

**Objective:** The teacher's PC runs the Ad Astra Host. Lab PCs connect to it over the classroom
network, with no internet. Submissions travel to the host, which grades them against **hidden tests
that never leave the teacher's PC**. A USB package fallback works when the network does not.
**Why this phase exists:** owner decision Q2, 2026-10-29 (DECISIONS.md D-008). The teacher console is
on the teacher's PC, and students use lab PCs.
**Entry criteria:** Phase 5 signed off (assessments can be created on the teacher's PC).
**Plan reference:** MASTER-PLAN.md §12 (now in V1), §9.4, §10; FEATURES.md F-PLT-03, F-PLT-04;
documentation/guides/CLASSROOM-SETUP.md.

## Opening
- [x] P06-OPEN-01 Phase 5 signed off; tag exists — `git rev-parse phase-05-complete^{commit}` = 364a17a (the merge of PR #11 into main); tag is local, push waits for the owner (s88)
- [x] P06-OPEN-02 Phase Opening Report written — phase-reports/phase-06-classroom-network/PHASE_OPENING.md (s88)
- [x] P06-OPEN-03 Phase brief written — documentation/context/phase-06-brief.md (s88)
- [x] P06-OPEN-04 Best-practice sources re-checked (incl. current ASP.NET Core / Kestrel guidance for local-network hosting) — checked on the web 2026-12-15 (Kestrel endpoints and HTTPS, certificate pinning in HttpClient, PBKDF2 iteration counts); recorded in the Opening Report (s88)
- [x] P06-OPEN-05 Repo-derived state table in the Opening Report — state table in the Opening Report (s88)
- [x] P06-OPEN-06 Network design explained to the owner before code (host, client, messages, failure cases), then recorded in ARCHITECTURE.md — design explained and approved in plan mode (s88, PHASE_PLAN.md); recorded in ARCHITECTURE.md "Classroom network (Phase 6 design)" and D-045 to D-050

## Design decisions (record each in DECISIONS.md)
- [ ] P06-01 Host technology (recommended: ASP.NET Core/Kestrel hosted inside the teacher app; same domain and application layers)
- [x] P06-02 Transport security on a LAN without internet (e.g. HTTPS with a host certificate pinned through the lab connection code) — D-046 (+ s89 details); `HostTransportTests` 8/8 (right code 200 over HTTPS; another certificate's code, a malformed code and an impostor server refused; no plain HTTP; `curl.exe` in a second process reaches the host and, without `-k`, refuses the certificate), `ConnectionCodeTests` 15/15, `HostCertificateTests` 4/4, all seen red against stubs first; `PinnedHostHandlerTests` 8/8 written after (M2 survived the integration tests), proven by M2; mutations M1–M6 all red (s89)
- [ ] P06-03 How lab PCs find the host (typed address + connection code; optional discovery later)
- [ ] P06-04 Client authentication and sessions (student signs in through the host; tokens expire; no passwords stored on lab PCs)
- [ ] P06-05 Where code runs: visible tests on the lab PC (Run); all tests on the host at Submit (grading)
- [ ] P06-06 Offline behaviour: autosave + queued submissions on the lab PC; timer from host-recorded start time

## Host service (test-first)
- [ ] P06-07 Host starts with the teacher app; firewall rule; port from settings — **s101, partly proven, NOT ticked:** starts with the app (Host role only, after the database opened, never in visual-test mode): `HostCertificateStore` (made once, DPAPI-protected file, unreadable = reported never replaced; 7 tests, 4 mutations), `HostRuntime` (server + grading worker as one, busy port reported, stop with grace; 6 tests, 6 mutations), port from settings (`HostPort`, default 47443, 1024–65535 else broken file; 9 tests, 2 mutations), `App.xaml.cs` wiring, retry backoff 30 s doubling to 5 min (`GradingWorker.RetryDelay`; 2 tests, 4 mutations); real-window checks in app-smoke (listening, HTTPS ping with its own certificate, plain HTTP refused; one mutation red); first real end-to-end run (`HostEndToEndTests`, real Python through pinned HTTPS: 6.67 then 10.00). **Open: "firewall rule"**: the app is not elevated, so it only builds the exact command (`HostFirewall`, 7 tests, 5 mutations) and `tools/host-firewall.ps1` is for the owner to run elevated; nothing yet shows a second PC reaching the host through it (P06-23, P09 installer). See the s101 Close Report.
- [x] P06-08 API: sign-in, list my assessments, start attempt, save draft, submit, get permitted results — `POST /api/sign-in`, `POST /api/sign-out` (s93), `GET /api/my-assessments` (s94), `POST /api/attempts` (s95), `PUT /api/drafts` (s96), `POST /api/submissions` (s97), `GET /api/attempts/{id}/results` (s98), each a thin call to one Application service, session checked first; `HostApiTests` over the real pinned HTTPS link (results: 10 cases, red first 10/10), service rules in `NetworkSessionServiceTests`, `MyAssessmentsServiceTests`, `AttemptServiceTests`, `SaveDraftTests`, `SubmitTests`, `ResultsTests` (s98: 26, 22/26 red against a NotFound stub, the 4 others NotFound / Guard cases); mutations in the s93–s98 Close Reports (s98: 27 runs, 25 red, 2 explained survivors); `dotnet test` 2276/2277 (1 P3 timing test under load, 13/13 alone), app-smoke OK (s98). Loopback only: other machines in P06-20 / P06-23
- [x] P06-09 **Student-facing API never returns hidden test data** (contract test inspects every response) — `HostContractShapeTests` (shape, 17) + `HiddenDataContractTests` (sentinels): since s98 every one of the 8 response types is a REAL host answer over the pinned link from a database whose hidden tests and reference solution are sentinels, results in their fullest form (graded against the sentinel hidden tests, feedback released); raw JSON and audit rows searched; the completeness test fails on a missing case AND on any hand-made sample (s98)
- [x] P06-10 Submission queue + grading worker on the host (uses the Phase 3 engine); handles many students at once — s99: `GradingService` (claim Queued→Grading with one conditional update; every frozen test incl. hidden through `IHiddenTestRunner`; score = `ScoreCalculator` × `SubmissionRules.ScoreFactor`; Graded + results in one transaction; InternalError/cancel/exception → Queued; recovery at start-up) and `GradingWorker` (parallelism, retry skip list); `GradingTests` 33/33 (28 service + 5 worker, red first against stubs), 31 mutation runs, all red but W5 (explained); build 0 warnings; `dotnet test` 2309/2310 (1 P3 timing test, 4/4 alone); app-smoke OK. **Not wired into the running host yet (P06-07 starts the host with the teacher app); the runner is the shared executor under the SAME Windows account until D-035 lands in P09 (SECURITY.md §7.3).**
- [x] P06-11 Concurrency: SQLite accessed only by the host process; transactions; duplicate-submission rule — **s102:** "only the host process" (owner chose (a) in s100: prove it with lab-PC mode): a lab PC (Role Student) registers no database, accounts, backup or host (`App.xaml.cs` `AddHostRoleServices` only in Host role; `AppRoot` shows the lab screen before `SessionGate`); `app-smoke -- --lab-pc` on the REAL process: no `adastra.db*` in the data folder, `e_sqlite3.dll` never loaded (`tasklist /m`), no listening port (`netstat` by process id), log says lab PC mode and no database; controls in the default run: the Host-role process DOES list `e_sqlite3.dll` and its port 47443; real-window mutation RW1 (Student role opens the database and the host) killed on 4 checks; the lab client assembly `AdAstra.LabClient` has no SQLite or Infrastructure anywhere in its reference closure (`SolutionWiringTests`, control on Infrastructure; mutations L1, L2 killed). **s100:** duplicate rule = unique `(AttemptId, IdempotencyKey)` and `(AttemptId, AssessmentQuestionId, Number)` indexes (`NetworkMigrationTests`; idempotent re-send, forced race and 6-at-once in `SubmitTests`); transactions = submit, start attempt and grading each keep their rows and audit row together (trigger tests ×3, mutations red); 6 submits at once and 6 grading workers on 24 rows on the real file, no "database is locked". **Limit:** on the teacher's PC a student's program still runs under the SAME Windows account as the host until D-035 lands in P09 (SECURITY.md §7.3), so it is not yet kept away from the file by Windows.
- [x] P06-12 Audit events for network sign-ins and submissions — s100: every event has a test that reads the row: `SignIn` / `SignInFailed` (origin = lab PC, student-only, password change required), `NetworkSignInRefused` (blocked PC), `SessionRefused` (token from another PC), `SignOut`, `StartAttempt`, `Submit` (Succeeded; Refused for Ended / LimitReached; none for a re-sent key or a guard-less call), and new in s100 `SubmissionGraded` (actor = the host, mark only; none when requeued; written in the grading transaction). No audit row holds code, input, output or a hidden-test detail (`HiddenDataContractTests` sentinels + `SENTINEL` check in `GradingTests`). 7 mutations of the new rows red; `dotnet test` 2315/2315.

## Student (lab PC) client
- [x] P06-13 Lab PC mode: connects to the host, stores nothing permanent except encrypted drafts — **s104, ticked:** connects from its own screen (P06-UI-01; app-smoke `--lab-pc` against a real host copy, connected and wrong-PC cases); the address and code live only in memory (`{"Role":"Student"}` unchanged after connecting, checked by app-smoke); drafts live in `<data folder>\drafts` (`AppPaths.DraftsFolder`, `LabDraftStore` registered only in Student role) and start-up sweeps them (app-smoke plants a leftover temporary file and an unreadable draft: both gone, log "Removed 2 …"; mutation X2 = sweep skipped, red); still no database, no SQLite, no port after connecting. **Left for P07:** the workspace that saves drafts while typing and wipes them on hand-in (the store is ready); the data folder is per Windows account (`%LOCALAPPDATA%\AdAstra`), so on pooled accounts a student's drafts stay with that account and PC (the host's draft copy is the way back). **s103:** encrypted drafts built test first with the key scope the owner approved (lab Windows accounts are pooled, so the key is a per-attempt 32-byte key made by the host, `Attempts.DraftKey` + migration `AttemptDraftKey`, sent only in the start / resume answer, held in memory on the lab PC): host side 6 tests (4 red first) + mutations H2, H3, H4 red; `LabDraftStore` (AES-256-GCM per host / attempt / question, bound as associated data; wipe; sweep after deadline or 30 days) 23 tests (23/23 red against a stub), 11 mutations red (S10 survived first: test strengthened). `dotnet test` 2407/2407. **Open:** the connect screen (P06-UI-01) and the lab screens that call the store; the lab PC does not connect from its own screen yet. See the s103 Close Report.
- [ ] P06-14 Reconnect and retry; queued submissions sent when the link returns
- [ ] P06-15 Visible-test Run works locally with no network

## USB fallback (F-PLT-03)
- [ ] P06-16 Export assessment package (encrypted, **no hidden tests**)
- [ ] P06-17 Import package on a lab PC; take the exam offline
- [ ] P06-18 Export results package per lab PC (encrypted, signed)
- [ ] P06-19 Import results packages on the teacher's PC; host grades with hidden tests

## UI pages (one at a time — UI-GATE; templates must be Approved first)
- [x] P06-UI-01 `lab-connect-to-host` (address + connection code; connected / failed states; template Approved) — s104: `LabConnectPanel` / `LabConnect` (replaces `LabStandIn`) over `LabConnectViewModel` (Application/Network; `IHostConnector`, real `LabHostConnector` in LabClient): address with optional port (default from settings, `https://` only), code in four boxes of four (a paste runs on), field messages before anything is sent, one ping through the pinned client: Connected / did not answer / wrong PC / refused. `LabConnectViewModelTests` 46 (41/44 red against a stub first; 20 mutations: 19 killed, M13 equivalent; M15/M16 survived first, tests added), `LabConnectOverTheLinkTests` 2 against a real host (mutation X1 red). Targets 5 states × 4 themes agent-approved; `npm run pass -- lab-connect-to-host --session s104` **No Mismatch 20/20** (0 px). app-smoke `--lab-pc` 14/14 PASS: the real lab window against a second app copy in Host role (refused fields; a port with nobody → did not answer; the real host with another code → wrong PC; its own code → Connected; Connect to another PC keeps the fields). `dotnet test` 2455/2455.
- [ ] P06-UI-02 `connection-status-indicator` component (online / reconnecting / offline-queued; template Approved)
- [ ] P06-UI-03 `host-network-settings` section (address, connection code, port, firewall status; template Approved)
- [ ] P06-UI-04 Package export/import dialogs (`package-transfer-dialog`, template Approved)
- [ ] P06-UI-05 `admin-live-monitor` (F-ADM-14; template Approved) — added s88 (plan Q-B)
- [ ] P06-UI-06 `admin-lab-pcs` (F-ADM-15; template Approved) — added s88 (plan Q-B)
- [ ] P06-UI-07 `teacher-clarifications-inbox` (F-TCH-17; template Approved) — added s88 (plan Q-B)

## Tests and evidence
- [ ] P06-20 Integration test: host + 3 simulated lab clients complete an exam end to end
- [ ] P06-21 Load test: 40 simulated clients submitting within one minute; grading queue drains; numbers recorded
- [ ] P06-22 Failure tests: cable pulled mid-exam, host restarted mid-exam, wrong connection code, clock differences
- [ ] P06-23 Real-hardware dry run on at least 2 physical PCs (CLASSROOM-SETUP.md §3.5) with evidence
- [ ] P06-24 `/security-review` on the network branch (auth, transport, hidden-test leakage)

## Approved features to build (documentation/specs/FEATURES.md, approved 2026-10-29)
- [ ] P06-F01 F-ADM-14 Live exam monitor — acceptance test written first
- [ ] P06-F02 F-ADM-15 Lab/host management — acceptance test written first
- [ ] P06-F03 F-PLT-03 USB fallback — acceptance test written first
- [ ] P06-F04 F-PLT-04 Classroom network mode — acceptance test written first
- [ ] P06-F05 F-TCH-17 Clarifications — acceptance test written first

## Closing
- [ ] P06-CLOSE-01 Full Playwright regression, no Mismatch; baselines approved
- [ ] P06-CLOSE-02 `dotnet test` output (incl. integration + load) in Closing Report
- [ ] P06-CLOSE-03 `/code-review` + `/security-review` on the phase diff
- [ ] P06-CLOSE-04 Docs: ARCHITECTURE.md (network), SECURITY.md (threat model for the LAN), DEBUGGING.md (cannot reach host, queued submissions), CLASSROOM-SETUP.md updated with real installer steps and port
- [ ] P06-CLOSE-05 Phase Closing Report + phase-report output + end-of-session question
- [ ] P06-CLOSE-06 Owner sign-off; merge + tag `phase-06-complete`
