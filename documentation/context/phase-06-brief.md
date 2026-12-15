# Phase 6 brief — what to load, what to ignore

- **Objective:** the teacher's PC runs the Ad Astra Host; lab PCs connect over the classroom network; hidden tests are graded on the host only; USB package fallback (F-PLT-03, F-PLT-04; also F-ADM-14, F-ADM-15, F-TCH-17).
- **Load:** `documentation/phases/phase-06-classroom-network.md`, this brief, `documentation/phase-reports/phase-06-classroom-network/PHASE_OPENING.md` and `PHASE_PLAN.md`, DECISIONS D-008, D-035, D-036, D-045..D-050, ARCHITECTURE.md "Classroom network (Phase 6 design)", SECURITY.md §2, §5 (G2, G3, G8), §7, MASTER-PLAN §9.4, §10, §12, `documentation/guides/CLASSROOM-SETUP.md`.
- **Do not load:** P5 reports, UI templates except for the page being built, execution-engine internals (use only `ICodeExecutor`, `ConcurrencyLimitedExecutor`, `OutputComparer`, `ScoreCalculator`).
- **Layout:** new project `AdAstra.Host` (ASP.NET Core minimal APIs, depends on Application); request/response DTOs and `IHostClient` in `AdAstra.Application/Network`; `HttpHostClient`, certificate and DPAPI code in `AdAstra.Infrastructure`; entities in `AdAstra.Domain`; pages in `AdAstra.UI` following the existing page → view model → component pattern. Student mode registers no database.
- **Rules specific to this phase:**
  - Only the host process opens the SQLite file; lab PCs never touch a shared database file.
  - Every endpoint calls a service method that starts with `Guard.Require`; the token only says who is asking (D-047).
  - Hidden test input and expected output appear in no student-facing response, log line, audit row or package; the contract test (D-049) goes in before the first endpoint and every new endpoint is added to it.
  - Student code on the host runs only through `IHiddenTestRunner` (D-035 seam). One shared `ConcurrencyLimitedExecutor` on the host (D-036); never a second executor.
  - Pinning code never returns `true` unconditionally; the test for a wrong code must fail closed.
  - A submission is idempotent: a re-sent submission with the same key returns the first one.
  - All time through `TimeProvider` (D-030); the lab PC clock is never trusted for the timer.
  - Every migration tested on a previous-era database with rows (`AccountsMigrationTests` pattern).
  - Honest wording: no claim that the host protects hidden tests or marks until D-035 is proven on real hardware.
- **Spikes before the features that depend on them:** (1) Kestrel with our own certificate inside the WPF process, reached by a client in a second process; (2) fingerprint pinning, right code and wrong code; (3) starting a process as a separate low-privilege local user with no access to the data folder.
- **Carry-over:** P07 must call `AccommodationRules.Effective`, `SubmissionRules`, `FeedbackRules`, `TestCaseVisibility.ForStudent`, count runs per question (`Assessment.MaxRunsPerQuestion`) and replace the student placeholder on `/`; the host API is where they are first called, so the API carries the rule results, P07 shows them.
