# Phase 6 plan — Classroom Network and Host Service

_Approved by the owner in plan mode, s88 (2026-12-15), owner only, auto-pilot. Design recommendations 1–10 are recorded as D-045 to D-050 in DECISIONS.md; Q-A, Q-B and Q-C were approved as recommended._

## Context
P5 is signed off (PR #11 in `main` as `364a17a`, tag `phase-05-complete`). P6 (`documentation/phases/phase-06-classroom-network.md`) puts D-008 into practice: the teacher's PC runs the **Ad Astra Host** (only database, hidden tests, grading); lab PCs run the **Student app** over the classroom network (no internet); a USB package is the fallback. Hidden tests never reach a lab PC.

## Design (each is a decision in DECISIONS.md)
1. **Host technology (D-045):** ASP.NET Core / Kestrel inside the teacher app, new project `AdAstra.Host` (minimal APIs), same Application services and the same SQLite file; only the host process opens the database. Started by `App` in Host mode, stopped before a restore. Rejected: a Windows service.
2. **Transport (D-046):** HTTPS with a self-signed host certificate made at first run (key protected with DPAPI). The lab connection code carries a truncated SHA-256 fingerprint of that certificate; the lab client pins it. Typed address + code; no discovery in V1.
3. **Sessions (D-047):** student signs in through the host with the P04 account rules; opaque random token (stored hashed, sliding expiry, bound to the registered lab PC); nothing stored on the lab PC.
4. **Modes and offline (D-048):** one executable, `Role = Host | Student` in settings.json; Student mode registers no database or admin pages. Run (visible tests) on the lab PC; Submit sends source only, graded on the host with the shared `ConcurrencyLimitedExecutor`. Lab PC keeps DPAPI-encrypted drafts and a submission queue with idempotency keys; the timer runs from the host-recorded start.
5. **Hidden-test boundary (D-049):** one student-view projection; a contract test reflects over every response type and calls every endpoint with hidden-test sentinel strings in the database, asserting they appear in no response, log or audit row. Student code on the host runs only through `IHiddenTestRunner` (seam for D-035: low-privilege account + firewall rule; spike in P6, installer in P9).
6. **USB fallback (D-050):** zip + manifest; assessment package encrypted with a passphrase (AES-GCM, PBKDF2) and **without hidden tests**; results package per lab PC encrypted and HMAC-signed; honest limit: a lab PC that holds the key can forge its own results.
7. **P06/P07 split (Q-A, approved):** P6 adds minimal persistence (`LabPcs`, `ClientSessions`, `Attempts`, `Drafts`, `Submissions`, `SubmissionResults`) and the API calls; P7 builds the rules on top (P07-01..07).
8. **Extra pages (Q-B, approved):** `P06-UI-05 admin-live-monitor`, `P06-UI-06 admin-lab-pcs`, `P06-UI-07 teacher-clarifications-inbox` added to the checklist. Their templates are already Approved.
9. **Real hardware (Q-C, approved):** P06-23 needs two physical PCs; the agent writes the run sheet, the owner runs it; the item stays unticked until evidence exists.

## Order of work (about 14 sessions, one unverified change at a time, test first)
1. Opening (this session): Opening Report, brief, decisions, ARCHITECTURE network section, checklist updated.
2. Seams and contracts: `AdAstra.Host` project, mode in settings, DTOs and `IHostClient`, the hidden-data contract test first.
3. Data model: entities, migration, migration test with a previous-era database.
4. Security core: certificate, connection code, pinning, session tokens, lockout, audit.
5. API: sign-in, my assessments, start attempt, save draft, submit (idempotent), permitted results.
6. Grading worker: persisted queue, restart recovery, N for the host, `IHiddenTestRunner` and the low-privilege-account spike.
7. Lab client: connect, encrypted drafts, reconnect and queue, local visible-test Run.
8. USB packages.
9. UI, one page at a time under the UI-GATE: `lab-connect-to-host`, `connection-status-indicator`, `host-network-settings`, `package-transfer-dialog`, `admin-live-monitor`, `admin-lab-pcs`, `teacher-clarifications-inbox`.
10. F-ADM-14, F-ADM-15, F-TCH-17 services (acceptance test first).
11. Evidence: 3-client end to end, 40-client load test with numbers, failure tests, run sheet for P06-23.
12. Close: regression, `dotnet test`, code and security review, docs, Closing Report, owner sign-off.

## Verification
Test red first, then green; mutation checks for each security rule; `dotnet build` 0 warnings; `dotnet test`; app-smoke extended (host starts, a Student-mode process connects on loopback with a right and a wrong code); app-contrast; Playwright pass per page in four themes; 40-client load test; owner-run dry run on two PCs.

## Not in this plan (needs the owner's yes first)
Host discovery by broadcast; any feature outside FEATURES.md; changes to P07's checklist; pushes; anything touching `main`.
