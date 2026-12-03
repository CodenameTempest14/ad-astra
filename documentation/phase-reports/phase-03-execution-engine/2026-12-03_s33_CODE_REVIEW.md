# Phase 3 — `/code-review` on the phase diff (P03-CLOSE-03), s33, 2026-12-03

Run: `/code-review medium phase-02-complete..HEAD -- src` (29 files, +1941/−12). The reviewer read the code and ran nothing;
each finding was then judged by the agent against the code and earlier decisions.

| # | File | Finding | Verdict | Action |
|---|---|---|---|---|
| 1 | `Running/UntrustedProcessRunner.cs:158` | After `KillAll` the runner waits for the pipes with no limit; a stdout handle duplicated into a process outside the job (same Windows user) keeps the run, and its `ConcurrencyLimitedExecutor` slot, waiting forever | **Real: reproduced** by a test (fake program `leak-stdout` copies its stdout handle into the test process; the run never returned, 20 s timeout) | **Fixed s33** (owner chose option (a)): bounded drain, at most 2 s after the job ends, then our ends are closed and the output read so far is kept. SECURITY.md E17. |
| 2 | `Languages/LanguageExecutor.cs:31` | `Lazy<Task>` caches toolchain detection for the whole session, including a timeout or a faulted task | Real | Carry to P05/P07 (executor wiring): re-detect after a failure, never cache a fault. |
| 3 | `Execution/OutputComparer.cs` | The executor turns program CRLF into LF (s27), but expected output is compared as stored: an expected `"3\r\n"` never matches under Exact | Real | Carry to P05: store expected output with LF (normalise on save, the teacher's textbox gives CRLF). |
| 4 | `Languages/CAdapter.cs:16` | `-lm` breaks C under clang targeting MSVC (`m.lib`), shown as the student's CompileError | Plausible (only GCC UCRT64 tested) | Carry: test clang before supporting it, or drop `-lm` for clang. |
| 5 | `Running/RunWorkspace.cs:5` | Comment claimed two runs "can never see each other's files" (false: same user, no file limit) | **Real** | **Fixed s33**: comment now says it is not isolation and points to SECURITY.md. |
| 6 | `Execution/OutputComparer.cs` | `TrimEnd()` removed every Unicode whitespace, not only spaces/tabs as the rule says | **Real** | **Fixed s33, test first**: 4 new cases (NBSP, `\f`, `\v`, U+3000) failed, then passed with `TrimEnd(' ', '\t')`. |
| 7 | `Running/UntrustedProcessRunner.cs:146` | A zero or negative `Timeout` throws after the process started | Real (edge case) | Carry to P05: validate limits where the teacher sets them; consider a guard in `RunAsync`. |
| 8 | `Running/RunWorkspace.cs` | `Dispose` retries with `Thread.Sleep` on a pool thread | Performance | Carry to P08. |
| 9 | `Toolchains/SystemProcessRunner.cs:51` | Synchronous `WaitForExit(5 s)` inside an async method; read tasks unawaited | Performance | Carry to P08. |
| 10 | `Languages/LanguageExecutor.cs` | `Join` equals plain concatenation | Real cleanup | **Fixed s33.** |

After the fixes: `dotnet build` 0 warnings; `dotnet test --solution AdAstra.slnx` 382/382 (381 after fixes 5/6/10, then +1 for finding 1) ([log](2026-12-03_s33_DOTNET_TEST.log)).
