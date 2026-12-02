# src/AdAstra.Execution/Running

Running student code: the per-run folder (`RunWorkspace`, P03-02) and the process runner for untrusted code (`UntrustedProcessRunner`, P03-03; timeout, Job Object tree kill and memory cap P03-04; output cap P03-05: one byte budget for stdout + stderr, crossing it kills the run; cancellation P03-06: a cancelled token kills the job like a timeout and returns `ProcessEnd.Cancelled`, never throws).

P03-04 files: `Win32.cs` (the Windows functions called directly), `JobObject.cs` (one job per run: kill-on-close, memory cap, no crash dialog), `CommandLine.cs` (argument list to one command line, Microsoft C runtime rules). The runner starts the program with CreateProcessW **already inside** its job, so nothing it starts can escape the kill (WMI-started processes excepted: SECURITY.md). The name does not claim isolation: see SECURITY.md (P03-15).
Not the toolchain probe runner (`Toolchains/SystemProcessRunner`), which is only for `gcc --version` style checks.
