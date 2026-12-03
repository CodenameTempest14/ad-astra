# Phase 03 — Execution Engine — Closing Report — 2026-12-03 (waits for the owner: sign-off CLOSE-06)

[P03 · Execution Engine · 30/31 done after the s36 commit · 0 blocked · templates 72/72 · unverified 0]

Written for: the owner, who signs off the phase, and Shem, who reviews the pull request.

- **What was built:** an engine that runs student code in C, C++, Java, Python and C#: toolchain detection; `UntrustedProcessRunner` (Job Object from the first instruction, time/memory/output/process limits, whole-tree kill, fixed environment, overlapped pipes, bounded drain); one `LanguageExecutor` pipeline with five small adapters; `ConcurrencyLimitedExecutor` (D-036); `OutputComparer` (three policies), `ScoreCalculator`; `InternalError` kept apart from student errors (excluded from scoring). **Nothing in the app calls it yet:** P05 (teacher preview) and P07 (student Run) wire it in. No UI was built (P03-UI-01 ruled).
- **Acceptance criteria:** met for P03-01…17, F01, F02, CLOSE-01/02/03/04/05. CLOSE-06 waits for the owner.
- **Full regression pass of the Phase 2 baselines (CLOSE-01): DONE (s36).** **17 of 17 elements No Mismatch, 72/72 checks Match** ([s36k](../../../design/captures/phase-02/2026-12-03_s36k/)); the 8 elements that had failed also passed three clean rounds (s36h/i/j). **Cause of the s33 Mismatch:** not Phase 3 code (the tagged Phase 2 code gave identical counts) but a start-up race in the test mode: at 125 % Windows scaling WebView2 started at dpr 1.25 in some launches and 1 in others, and every 1.25 launch gave exactly the s33 counts (24 of 24 paired, s36e–g). **Fix:** visual-test mode passes `--force-device-scale-factor=1` (normal starts unchanged); `pass.mjs` now records dpr/screen/visibility at start-up in each PASS_REPORT. No deviations written, no targets re-captured. History: [s33 evidence](2026-12-03_s33_REGRESSION_PASS.md), [s36 Close Report](sessions/2026-12-03_s36_CLOSE.md).
- **Test suite (CLOSE-02):** `dotnet build` 0 warnings; `dotnet test --solution AdAstra.slnx`: **383 run, 383 passed, 0 failed, 0 skipped** (s36, after the visual-test fix; unit 21 s, integration 44 s; real gcc 16.1, g++, JDK 24.0.2, Python 3.13, .NET SDK) — full output [2026-12-03_s36_DOTNET_TEST.log](2026-12-03_s36_DOTNET_TEST.log), committed with the s36 change to `src/` and `tests/`. Earlier: 382/382 in s33 ([log](2026-12-03_s33_DOTNET_TEST.log)).
- **Closing stress test** (owner's phase-only rule): 100 simulated students × 5 runs = 500, mixed languages and outcomes ([s31 report](2026-12-03_s31_STRESS_TEST.md)). Before D-036: 145 and 140 runs TimedOut only because of load. After D-036 (s32): **0 and 0** load-caused TimedOut; no cross-talk, wrong result, hang, leftover folder or WER entry. **Not re-run after the s33 drain change** (normal runs never hit the 2 s cut-off; not measured).
- **Reviews:** `/security-review` (s31): no new finding on the s30 diff; a second pass found one real problem (E16, fixed). `/code-review medium` (s33, [record](2026-12-03_s33_CODE_REVIEW.md)): 10 findings, **4 fixed** (1 hang on a leaked pipe handle, test first → E17; 6 whitespace trim; 5 false comment; 10 cleanup), **6 carried**:

  | # | Finding | Carried to |
  |---|---|---|
  | 2 | Toolchain detection caches a fault for the whole session | P05/P07 (executor wiring) |
  | 3 | Expected output stored with CRLF never matches under Exact | P05 (normalise on save) |
  | 4 | `-lm` fails under clang/MSVC (only GCC tested) | before supporting clang |
  | 7 | Zero or negative timeout throws after start | P05 (validate limits) |
  | 8 | `RunWorkspace.Dispose` sleeps on a pool thread | P08 |
  | 9 | `SystemProcessRunner` synchronous wait, unawaited reads | P08 |
- **Documentation updated:** `ARCHITECTURE.md` (execution flow, bounded drain, registration rule), `DEBUGGING.md` (new: missing compiler, Java failure, timeout kill, other outcomes, leftovers, hangs), `SECURITY.md` (E1–E17 each with its test, gaps G1–G10 with evidence, §7 recommendation; E17 added s33). No new SECURITY.md text was needed at the close.
- **Known limitations and technical debt:** **Ad Astra does not sandbox student code** (SECURITY.md §1): file, network and WMI-started-process access are open; on the host this reaches the database and hidden tests, so D-035 (low-privilege account + firewall) must be built before P06. Wall-clock limits are unfair under outside load (D-036 only limits our own concurrency). Only GCC UCRT64, JDK 24, Python 3.13, .NET 10 tested; the C# stack-overflow guard is x64 only; Java class must be `public class Main`; the 6 carried findings; the blocking fallback pipe transport may leave a read thread behind.
- **Carried into the next phase:** the findings table; one **shared** `ConcurrencyLimitedExecutor` around `LanguageExecutor`; run toolchain detection at start-up; the Python single-process option (saves ~51 ms/run) only with an explicit owner yes; D-035 before P06.
- **Which parts were actually run, and what is uncertain:** **Run** — build, 382 tests (twice-green earlier in the phase), the stress tool (s31, s32), both reviews, the Phase 2 regression pass and the worktree experiment, the s33 leaked-handle test (red then green). **Not run** — the stress tool after the drain change;  anything through the real UI (the engine is not wired in); older JDKs, clang, 32-bit. **Uncertain** — why WebView2 sometimes starts at dpr 1 under 125 % scaling (outside our code; the fix makes it irrelevant for the pass); whether wall-clock timing holds on a slower lab PC.
- **Owner decisions in this phase:** D-034 (runner hardening) yes, D-035 accepted, D-036 option (a), s28 exclude-and-retry for InternalError, s26 decision 4 (LF), s33 drain limit 2 s.
- **Open question for the owner:** does the closing stress test become a **standing rule** for later phases (for example at the end of P06 and P07)?

## Phase Progress at the Phase 3 close
Run `node tools/phase-report.mjs --md`; P3 = 30/31 with CLOSE-06 open, whole project 160/392.
