# Phase 3 — Execution Engine

**Objective:** Reliably compile, run and evaluate code in five languages, independent of the UI.
**Entry criteria:** Phase 2 signed off.
**Plan reference:** MASTER-PLAN.md §9, §10, §13 Phase 3, §14 execution matrix.

## Opening
- [x] P03-OPEN-01 Phase 2 signed off; tag exists
- [x] P03-OPEN-02 Phase Opening Report written
- [x] P03-OPEN-03 Phase brief written
- [x] P03-OPEN-04 Best-practice sources re-checked — Microsoft Learn Job Object / CreateProcessW / attribute-list pages read before P03-04; findings in the Opening Report (s18)
- [x] P03-OPEN-05 Repo-derived state table in the Opening Report
- [x] P03-OPEN-06 All five toolchains installed on the dev machine (versions recorded) — Python 3.13.7, GCC 16.1.0, JDK 24.0.2, .NET SDK 10.0.403 (Opening Report)

## Contract and pipeline (test-first — TST-1)
- [x] P03-01 Adapter contract explained to the owner, then written (inputs, normalised result) — contract in `ExecutionContract.cs`, `ExecutionContractTests` 9 tests, `dotnet test` 82/82 (s16)
- [x] P03-02 Unique temp working directory per run + cleanup policy — `Running/RunWorkspace.cs` (random folder under `AppPaths.RunsFolder`, delete with retry in Dispose, never throws, start-up sweep of folders older than 10 min); `RunWorkspaceTests` 7 tests (red first: CS0234), `dotnet test` 89/89; app-smoke `--visual-test` sees the old leftover swept and the fresh one kept in the real app (s17)
- [x] P03-03 Process runner: argument lists (no shell strings), stdout/stderr capture, exit code, duration — `Running/UntrustedProcessRunner.cs` (`IUntrustedProcessRunner`, `ProcessSpec`, `ProcessRunResult`; stdin + both outputs handled at once, UTF-8, `CouldNotStart` instead of a throw); stand-in program `tests/AdAstra.FakeProgram`; `UntrustedProcessRunnerTests` 11 tests (red first: CS0246; mutation: reading the outputs one after the other makes 2 tests fail), `dotnet test` 100/100 (s17)
- [x] P03-04 Timeouts + process-tree kill (Job Object) — `Running/UntrustedProcessRunner.cs` + `JobObject.cs`/`Win32.cs`/`CommandLine.cs`: CreateProcessW starts the program inside its Job Object (job list, handle list), timeout → `TimedOut` and the job is killed, leftovers killed after a normal exit too, per-process memory cap, full path required (no PATH search); `UntrustedProcessRunnerLimitsTests` 5 tests + 1 PATH test (red first: 3 hung, 2 asserts failed); mutations: no kill after normal exit → 1 fails, no job list → 4 fail, no memory flag → 1 fails; `dotnet test` 106/106 (s18)
- [x] P03-05 Output size cap — `ProcessSpec.MaxOutputBytes`: one byte budget for stdout + stderr together, first N bytes kept, crossing it kills the job at once → `ProcessEnd.OutputLimitExceeded`; `UntrustedProcessRunnerOutputCapTests` 4 tests incl. the exact boundary (red first: flood ran to the 15 s timeout, 19 999 cap not enforced); mutation: no kill on overflow → flood test fails (15 s); `dotnet test` 110/110 (s18)
- [x] P03-06 Cancellation — `RunAsync(spec, CancellationToken)`: the wait races program end / timeout / cancel; a cancel kills the job (whole tree) and returns `ProcessEnd.Cancelled` (not thrown; maps onto `ExecutionOutcome.Cancelled`); a token cancelled before the start starts nothing; `UntrustedProcessRunnerCancellationTests` 4 tests (red first: 2 ran to the 10 s timeout as `TimedOut`, the pre-cancelled one returned `CouldNotStart`; control passed). Phase 2 carry-over fixed with it: `SystemProcessRunner` now kills the tree on the caller's cancel before throwing (`SystemProcessRunnerTests`, red first: fake program still alive). `dotnet test` 115/115 (s19)

## Language adapters (one at a time; each with the full test matrix)
- [x] P03-07 Python adapter — matrix green — `Languages/PythonAdapter.cs` + shared pipeline `LanguageExecutor` (`ILanguageAdapter`/`LanguagePlan`; run folder, build step, limits, mapping to `ExecutionOutcome`, cleanup, toolchains detected once): a `compile()` syntax-check step makes a syntax error a CompileError, run with `-X utf8 -I -B` by full path; fast tests with a fake runner (`LanguageExecutorTests`, `PythonAdapterTests`; red first: CS0234/CS0246) and 13 real-Python matrix tests in `PythonMatrixTests` (valid, syntax error, runtime error, exit code, wrong/empty/multi-line output, stdin + UTF-8, infinite loop, output flood, cancel + folder cleaned, isolated flags); mutations: no `-X utf8 -I` → 3 fail, no syntax-check step → 1 fails; `dotnet test` 148/148 (s20)
- [x] P03-08 C adapter — matrix green — `Languages/CAdapter.cs` (`gcc -std=c17 -O1 -o main.exe main.c -lm`, then `main.exe` from the run folder; `LanguageExecutor` now resolves a relative step name inside the run folder); `CAdapterTests` 3 + 1 executor test (fast), `CMatrixTests` 10 tests with real GCC 16.1.0 (valid, compile error with gcc message, exit code + stderr, access-violation crash = RuntimeError, empty/multi-line, scanf stdin, math.h, infinite loop, output flood, cancel + folder deleted); mutations: no folder resolution → 6 fail, no -lm → only the argument unit test fails (MinGW links sqrt without -lm, so the integration test cannot prove -lm); `dotnet test` 162/162 (s20)
- [x] P03-09 C++ adapter — matrix green — `Languages/CppAdapter.cs` (`g++ -std=c++17 -O1 -static -o main.exe main.cpp adastra_abort.c`; `-static` because a MinGW build otherwise imports libstdc++-6.dll, seen with objdump); `CppAdapterTests` 4 (fast), `CppMatrixTests` 11 with real g++ 16.1 (iostream/STL, compile error, exit code + stderr, crash, uncaught exception = RuntimeError exit 3, empty/multi-line, cin, infinite loop, output flood, cancel + folder deleted, built exe names no libstdc++-6.dll); red first CS0246; mutation: no `-static` → argument test + DLL test fail. s23 defect found and fixed with it (also C): `abort()` fast-failed into Windows Error Reporting (0xC0000409, TimedOut under load, main.exe locked) → `MinGwAbortHelper` + `LanguagePlan.ExtraFiles`; red first (exit -1073740791 in C assert + C++ tests), mutation caught; `dotnet test` 184/184 twice (s23)
- [x] P03-10 Java adapter — matrix green — `Languages/JavaAdapter.cs` (`javac -J-Xms/-J-Xmx -J-XX:TieredStopAtLevel=1 -encoding UTF-8 Main.java`, then `java.exe` from the same folder: `-Xms/-Xmx` = 3/4 of the memory cap, SerialGC, no perf data / core dump, `-Dfile/stdout/stderr.encoding=UTF-8`, `-cp . Main`); measured first (s24): without -Xmx the JVM commits 1/64 of RAM and failed to start under a 128 MB cap; piped stdout was Cp1252; a JVM fatal error = exit 1, no WER, hs_err in the run folder. Carry-over #7 fixed with it: `ToolchainService` checks only the `java.exe` next to javac (never another java on PATH) and resolves Oracle's javapath launcher stub to the real JDK via `javac -J-XshowSettings:properties` (~50 ms saved per start; seen on this PC: `C:\Program Files\Java\jdk-24\bin\javac.exe`). `JavaAdapterTests` 8 cases + 2 `ToolchainServiceTests` (fast; red first: stub `NotImplementedException`, #7 test found the PATH java); `JavaMatrixTests` 14 with real JDK 24.0.2 (STL, compile error, public class not Main, exit code + stderr, uncaught exception with line numbers, OutOfMemoryError, hello world under 128 MB, JVM fatal error + folder deleted, empty/multi-line, Scanner stdin, UTF-8 both ways, infinite loop, output flood, cancel); all 14 red first; mutations: no run -Xmx → 128 MB test fails, no stdout/stderr encoding → UTF-8 test fails; `dotnet test` 208/208 twice (s24)
- [x] P03-11 C# adapter — matrix green — `Languages/CSharpAdapter.cs` + `DotnetLayout.cs`: the SDK's own `csc.dll` on the dotnet host (`dotnet csc.dll -noconfig -pathmap:{run folder}=. @csc.rsp`: `-optimize-`, portable pdb, `-utf8output`, the newest reference pack whose runtime is installed), then `dotnet main.dll` with our `main.runtimeconfig.json`; helper file `AdAstraSetup.cs` (SDK implicit usings, UTF-8 console, invariant culture, stack-overflow guard). Measured first (s25): `dotnet build` ~3.1 s and its compile went to a server outside the Job Object; csc ~0.7 s, offline, fits a 64 MB cap; optimised builds gave wrong line numbers; piped output was not UTF-8. **Defect found and fixed (s25):** under parallel load a .NET stack overflow went through Windows Error Reporting (Application Error 1000 0xc00000fd + WER report each full run): TimedOut and `main.dll` locked; the helper now installs a vectored exception handler (x64 machine code: the runtime refuses managed code there) that writes "Stack overflow." and ends with 0xC00000FD (~120 ms). `CSharpAdapterTests` 10 + `DotnetLayoutTests` 4 + 1 executor placeholder test (fast); `CSharpMatrixTests` 17 with real SDK 10.0.403 (top-level + classic Main, compile error, empty file CS5001, exit code, unhandled exception with exact line and no run-folder path, no WER for an unhandled exception, out of memory, 64 MB cap, stack overflow, empty/multi-line, stdin, UTF-8 both ways, invariant culture, infinite loop, output flood, cancel); stack-overflow test red first (runtime trace "Repeated" found), integration project failed before the fix and passed 3/3 after with no new WER report; mutations: no `-pathmap` → exact-line test fails, no UTF-8 output → UTF-8 test fails; `dotnet test` 240/240 twice (s25)

Matrix per language: valid program · compile/syntax error · runtime error · correct and incorrect output · empty and multi-line output · stdin input · infinite loop · excessive output · cancellation + cleanup.

## Grading
- [ ] P03-12 Output comparison policies (exact, whitespace-normalised, numeric tolerance) — tests first
- [ ] P03-13 Scoring component (partial credit per P00-09 decision) — tests first
- [ ] P03-14 Application errors vs student errors kept distinct in results

## Security
- [ ] P03-15 Isolation evaluation written (Job Objects, restricted token, Windows Sandbox availability) — SECURITY.md
- [ ] P03-16 Security limitations documented and tested; no sandbox claims without evidence
- [ ] P03-17 `/security-review` on the execution branch

## UI
- [ ] P03-UI-01 (Only if built) `dev-execution-sandbox` page — template Approved first, then Playwright pass no Mismatch — else RULED

## Approved features to build (documentation/specs/FEATURES.md, approved 2026-10-29)
- [ ] P03-F01 F-PLT-01 Five languages via adapters; per-language limits — acceptance test written first
- [ ] P03-F02 F-TCH-07 Output comparison policy per test (exact / ignore trailing whitespace… — acceptance test written first

## Closing
- [ ] P03-CLOSE-01 Regression pass of Phase 2 baselines, no Mismatch
- [ ] P03-CLOSE-02 `dotnet test` output (full matrix) in Closing Report
- [ ] P03-CLOSE-03 `/code-review` on the phase diff
- [ ] P03-CLOSE-04 Docs: ARCHITECTURE.md (execution flow), DEBUGGING.md (missing compiler, Java failure, timeout kill), SECURITY.md
- [ ] P03-CLOSE-05 Phase Closing Report + phase-report output + end-of-session question
- [ ] P03-CLOSE-06 Owner sign-off; merge + tag `phase-03-complete`
