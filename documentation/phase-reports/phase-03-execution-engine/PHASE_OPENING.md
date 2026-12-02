# Phase 03 — Execution Engine — Opening Report — 2026-12-02

- **Objective:** reliably compile, run and evaluate code in C, C++, Java, Python and C#, independent of the UI (MASTER-PLAN §13 Phase 3).
- **Entry criteria check:** Phase 2 signed off — **met**: tag `phase-02-complete` exists (`git tag`), PR #5 merged at `52f4479`, P02-CLOSE-06 ticked.
- **Repo-derived state table** (from `node tools/phase-report.mjs`, 2026-12-02):

| Checklist section | Done | State |
|---|---|---|
| Opening (6) | 0 → 5 after this report (OPEN-04 below) | in progress |
| Contract and pipeline (P03-01..06) | 0 / 6 | not started |
| Language adapters (P03-07..11) | 0 / 5 | not started |
| Grading (P03-12..14) | 0 / 3 | not started |
| Security (P03-15..17) | 0 / 3 | not started |
| UI (P03-UI-01) | 0 / 1 | to be RULED (see plan) |
| Approved features (F01, F02) | 0 / 2 | not started |
| Closing (6) | 0 / 6 | not started |

  What already exists in the repo for this phase: `AdAstra.Execution` has only toolchain detection (`ToolchainService`, `SystemProcessRunner`, `PathExecutableLocator`). `SystemProcessRunner` is for version probes only and does not kill the child when the caller cancels (Phase 2 review finding).
- **UI inventory for this phase:** none. `dev-execution-sandbox` has no template and will not be built (RULED).
- **Context brief:** `documentation/context/phase-03-brief.md`.
- **Toolchains installed on the dev machine (P03-OPEN-06, run 2026-12-02):** Python 3.13.7 · GCC / g++ 16.1.0 (MSYS2 ucrt64, `C:\msys64\ucrt64\bin`) · javac 24.0.2 and `java` 24.0.2 (2025-07-15) · .NET SDK 10.0.403 · Windows 11 Home (no Windows Sandbox).
- **Best-practice re-check (P03-OPEN-04):** **not done from the web this session.** Sources named in the plan for the later steps are the Microsoft Win32 documentation for Job Objects (`JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`, `JOB_OBJECT_LIMIT_PROCESS_MEMORY`) and the .NET `Process`/`ProcessStartInfo.ArgumentList` documentation. They will be read when the runner is written (P03-04) and recorded here, so OPEN-04 stays unticked until then.
- **Risks and assumptions:** Job Objects do not isolate files or network; no sandbox claim will be made without evidence. Memory caps through a Job Object apply to the process, and Java needs its own `-Xmx` as well.
- **Owner decisions needed before starting:** none outstanding; the plan was approved in plan mode on 2026-12-02.
- **Owner approval to start:** approved 2026-12-02 (plan mode, s16).
