# Phase 06 — Classroom Network and Host Service — Opening Report — 2026-12-15

- **Objective:** the teacher's PC runs the Ad Astra Host; lab PCs connect over the classroom network with no internet; submissions are graded on the host against hidden tests that never leave it; a USB package is the fallback (D-008, MASTER-PLAN §12).
- **Entry criteria check:** Phase 5 signed off — **met**: PR #11 merged into `main` as `364a17a` (owner, 2026-12-09); `git rev-parse phase-05-complete^{commit}` = `364a17a`. The tag exists **locally only**; its push to `origin` waits for the owner's yes.
- **Repo-derived state table** (`node tools/phase-report.mjs`, 2026-12-15, s88; the checklist now has 48 items: UI-05..07 were added, see the plan):

| Checklist section | Done | State |
|---|---|---|
| Opening (6) | 6 / 6 | done in s88 |
| Design decisions (P06-01..06) | 0 / 6 | recorded as D-045..D-050 in DECISIONS.md; ticked when the code that proves each one exists |
| Host service (P06-07..12) | 0 / 6 | not started |
| Student (lab PC) client (P06-13..15) | 0 / 3 | not started |
| USB fallback (P06-16..19) | 0 / 4 | not started |
| UI pages (P06-UI-01..07) | 0 / 7 | not started; every template Approved |
| Tests and evidence (P06-20..24) | 0 / 5 | not started; P06-23 needs two physical PCs (owner) |
| Approved features (F01..F05) | 0 / 5 | not started |
| Closing (6) | 0 / 6 | not started |

  What exists in the repo for this phase:
  - `AdAstra.Application/Execution`: `ICodeExecutor`, `ConcurrencyLimitedExecutor` (D-036: "P06 sets N for the host"), `OutputComparer`, `ScoreCalculator`; registered once in `App.xaml.cs` (s69).
  - `AdAstra.Application/Assessments`: `SubmissionRules`, `FeedbackRules`, `AccommodationRules.Effective`, `TestCaseVisibility.ForStudent`: no caller yet (P07 carry list; the host API is their first caller).
  - Accounts, lockout and audit from P04 (`Accounts`, `Security`), reused for network sign-in.
  - **Absent:** any HTTP server or client, any `Microsoft.AspNetCore.App` reference, a Host/Student mode, tables for lab PCs, sessions, attempts, drafts, submissions, results, clarifications. `Assessment.MaxSubmissions` and the schedule / accommodation tables are the only attempt-related data.
- **Approved plan:** [PHASE_PLAN.md](PHASE_PLAN.md) (owner, plan mode, s88). Decisions D-045..D-050. Owner answers: Q-A attempts and drafts persistence lands in P6 and P7 builds the rules on it; Q-B the three extra pages get checklist lines; Q-C the owner runs the real-hardware dry run.
- **UI inventory for this phase (UI-GATE order):** `lab-connect-to-host` (page), `connection-status-indicator` (component), `host-network-settings` (section), `package-transfer-dialog` (section), `admin-live-monitor`, `admin-lab-pcs`, `teacher-clarifications-inbox` (pages). All seven are **Approved** in `design/TEMPLATE_REGISTRY.md`; no UI-GATE target exists yet (drawn when each screen is built). `student-clarification-panel` belongs to P7.
- **Context brief:** `documentation/context/phase-06-brief.md`.
- **Best-practice re-check (P06-OPEN-04):** web, 2026-12-15, before any code.
  - **Kestrel HTTPS (Microsoft Learn, "Configure endpoints for the ASP.NET Core Kestrel web server"; `ListenOptionsHttpsExtensions.UseHttps`):** a certificate must be supplied separately from the endpoint; `UseHttps` takes an `X509Certificate2` directly, and the default-developer-certificate path throws when none exists. Adopted: give Kestrel our own certificate in code (`ListenAnyIP(port, o => o.UseHttps(cert))`), never rely on the developer certificate. Not found: any article about hosting Kestrel inside a WPF process; it is a normal `WebApplication` with `ConfigureKestrel`, to be proven by a spike test in the next session.
  - **Pinning (Microsoft Learn `HttpClientHandler.ServerCertificateCustomValidationCallback`; CWE-295 guidance):** compare the SHA-256 hash of the leaf certificate with the expected value; never return `true` unconditionally and never use `DangerousAcceptAnyServerCertificateValidator`. Caveat from the sources: a leaf pin breaks when the certificate is renewed, so the certificate is made once and kept (rotation = a new connection code for every lab PC). Because our certificate is self-signed, the chain check always reports an untrusted root; the callback therefore accepts only an exact fingerprint match and refuses everything else, including a missing certificate.
  - **Key derivation (Microsoft CA5388 and the OWASP Password Storage Cheat Sheet as cited by secondary sources, not read directly):** use the static `Rfc2898DeriveBytes.Pbkdf2` with SHA-256 (the constructors are obsolete, SYSLIB0060); at least 100,000 iterations is the analyzer floor, 600,000 is the figure cited for current guidance. Adopted: 600,000 for package passphrases, the count stored in the package so it can be raised. The sources did not cover DPAPI (`ProtectedData`, CurrentUser scope) or `AesGcm`; both are Windows/.NET documented APIs and will be re-read at the session that uses them.
  - Not re-checked: the execution engine and Monaco (settled in P2/P3/P5).
- **Risks and assumptions:**
  - The host runs student code next to the database until D-035 (low-privilege account + firewall rule) is built and proven on real hardware: no wording may claim hidden tests or marks are protected (SECURITY.md §7.3). The account setup needs a one-time administrator step on the teacher PC; the agent cannot run machine settings changes in auto mode, so it will write a `.ps1` for the owner.
  - The Kestrel-inside-WPF combination, the certificate fingerprint pinning and the low-privilege runner are the three unproven technical points: each gets a small spike test before the feature is built on it.
  - Wall-clock limits under a whole class submitting (SECURITY.md G8): N for the host is set from the 40-client load test (P06-21), not guessed.
  - 48 items and about 14 sessions; the real-hardware item (P06-23) cannot be finished without the owner and two PCs.
  - The P3 load test `UntrustedProcessRunnerLoadTests` fails in most full parallel runs (carried): the owner's call whether to loosen or isolate it.
- **Owner decisions needed before starting:** none open; the plan and the three questions were approved in plan mode (s88). Open from before: push of the CLOSE-06 commit and the tag `phase-05-complete` to `codenametempest14`.
- **Owner approval to start:** plan approved 2026-12-15 (plan mode, s88).
