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
- **Best-practice re-check (P03-OPEN-04):** done from the web in s18 (2026-12-02), before P03-04 was written. Pages read (Microsoft Learn): "Job Objects", `AssignProcessToJobObject`, `JOBOBJECT_BASIC_LIMIT_INFORMATION`, `JOBOBJECT_EXTENDED_LIMIT_INFORMATION`, "Nested Jobs", `CreateProcessW`, `InitializeProcThreadAttributeList`, `UpdateProcThreadAttribute`, `ProcessStartInfo.ArgumentList`. What they settle:
  - Children created with CreateProcess by a process in a job join the job; with neither `BREAKAWAY_OK` nor `SILENT_BREAKAWAY_OK` set they cannot leave. **Processes created through WMI (`Win32_Process.Create`) are not in the job** (limitation for SECURITY.md, P03-15).
  - `KILL_ON_JOB_CLOSE` kills every process in the job when the last job handle closes (also covers Ad Astra crashing). `TerminateJobObject` kills the job and its child jobs.
  - `PROCESS_MEMORY` / `JOB_MEMORY` limits make a commit **fail**; they do not kill the process.
  - `PROC_THREAD_ATTRIBUTE_JOB_LIST` (Windows 10+) creates the process already inside the job, so there is no "start, then assign" window; `PROC_THREAD_ATTRIBUTE_HANDLE_LIST` limits which inheritable handles the child gets (needs `bInheritHandles = TRUE`). Nested jobs exist since Windows 8, so this works when Ad Astra itself runs inside a job.
  - `CreateProcessW` needs a writable command-line buffer; passing the full path as `lpApplicationName` avoids the unquoted-path search risk. `ArgumentList` escapes arguments for `Process.Start` but cannot be used with our own CreateProcessW call, so `CommandLine.Build` follows the same Microsoft C runtime rules.
  - Result: the runner calls CreateProcessW with the job list and the handle list (s18 Close Report, decision 1).
- **Risks and assumptions:** Job Objects do not isolate files or network; no sandbox claim will be made without evidence. Memory caps through a Job Object apply to the process, and Java needs its own `-Xmx` as well.
- **Owner decisions needed before starting:** none outstanding; the plan was approved in plan mode on 2026-12-02.
- **Owner approval to start:** approved 2026-12-02 (plan mode, s16).
