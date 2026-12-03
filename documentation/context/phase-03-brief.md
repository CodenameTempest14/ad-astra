# Phase 3 brief — what to load, what to ignore

- **Objective:** an execution engine with no UI: compile and run student code in five languages, compare output, score it.
- **Load:** `documentation/phases/phase-03-execution-engine.md`, this brief, `documentation/phase-reports/phase-03-execution-engine/PHASE_OPENING.md`, MASTER-PLAN §9, §10 and §14 (execution matrix), the approved plan `C:\Users\MJ Butaya\.claude\plans\playful-crunching-reef.md`.
- **Do not load:** other phase checklists, `design/`, UI components (no end-user UI this phase).
- **Layout:** contract types in `AdAstra.Application/Execution`; pipeline, runner, adapters and grading in `AdAstra.Execution`. No UI or database code in either.
- **Rules specific to this phase:**
  - Student code is untrusted. Argument lists only, never shell strings. No sandbox claim without evidence.
  - A Job Object manages the process tree and memory; it does not isolate files or network.
  - Application errors (`InternalError`) and student errors (compile error, runtime error, timeout) are different outcomes.
  - Test-first for the comparer, the scorer and the runner limits; watch each test fail first.
  - Fast tests use fake processes; tests that need real compilers go in `AdAstra.IntegrationTests`.
- **Carry-overs from the Phase 2 review that belong here:** ~~`SystemProcessRunner` does not kill the child on cancel~~ (fixed s19, with P03-06); `ToolchainService` may probe a different `java` than the javac's.
