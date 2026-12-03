# Phase 3 closing stress test — s31 — 2026-12-03

Phase-only rule (owner, 2026-12-03; phase-03 checklist, "Phase-only rule: closing stress test"). Tool: `tools/stress-test`
(README there). Raw reports, one per run: [stress/](stress/). **The point is to find problems; the owner decides what to fix.**

## What was run
- **Machine:** this PC only: 16 logical cores, 15.2 GiB RAM, Windows 10.0.26200, .NET 10.0.14; gcc/g++ 16.1.0, JDK 24.0.2,
  Python 3.13.7, .NET SDK 10.0.403. **Not run:** lab PCs, the network, the host service (all Phase 6); the teacher-PC
  hardware in a real school may be weaker than this PC.
- **Load:** 100 simulated students start together, 5 requests each, one after the other = **500 `ExecuteAsync` calls**,
  real compilers, default limits (30 s compile, 5 s run, 1 MiB output, 512 MiB memory). Mix per 100: valid 30, wrong
  output 12, compile error 10, runtime error 10, infinite loop 8, output flood 8, cancel (after 3 s) 8, stack overflow 7,
  memory hog 7; the five languages evenly; seed 31.
- **Checks per request:** outcome = what that program must give; valid/wrong output graded through `ScoreCalculator.Verdict`
  (Passed/Failed) with the exact stdout; a unique token on stdin, echoed back, so **cross-talk** shows; hangs (180 s),
  exceptions, InternalError, slow cancel (> 5 s). **Whole run:** leftover processes and run folders 5 s after the end, new
  Windows Error Reporting entries, the tool's memory/handles/threads, thread pool, lag of a 250 ms timer.

| Run | Raw report | Requests | Wall | Problems |
|---|---|---|---|---|
| Catalogue, no load (each of 45 cases once) | [125349-catalogue](stress/20261203-125349-catalogue.md) | 45 | 72 s | 1: my test case (Python, see note 4) |
| Catalogue again after fixing the case | [125523-catalogue](stress/20261203-125523-catalogue.md) | 45 | 67 s | **0** |
| **Load run 1** (100 × 5, seed 31) | [125643](stress/20261203-125643.md) | 500 | 84 s | **145** load-caused TimedOut |
| **Load run 2** (same) | [125836](stress/20261203-125836.md) | 500 | 80 s | **140** load-caused TimedOut (+1 leftover, note 3) |
| Fault injected (10 × 5): two students' output swapped | [130005-fault](stress/20261203-130005-fault.md) | 50 | 15 s | 4, as it must: 2 cross-talk + 2 wrong result → **the checks can fail** |
| Experiment: 16 students (= cores) × 5, seed 32 | [130028](stress/20261203-130028.md) | 80 | 17 s | **0** |

## Findings

### 1. Under 100-way load, ~29 % of runs end TimedOut although the program is not at fault (main finding)
- Run 1: 145/500, run 2: 140/500. **Every** one is a 5 s run-limit timeout (run 5.0–5.7 s); the program would have given
  Success / RuntimeError / OutputLimitExceeded. A valid program then **fails its test**: the student loses marks for a busy PC.
- By language (run 1 / run 2): Java 62 / 62, C# 55 / 54, Python 22 / 20, C++ 6 / 4, **C 0 / 0**. By kind: every kind
  that is expected to run to an end; Cancel and InfiniteLoop are not counted (they end the same way under load).
- By time: all started in the first 60 s, when all 100 students are active (run 1: 76 started < 20 s, 37 at 20–40 s,
  32 at 40–60 s; none later, when students have finished and the load drops).
- **Hypothesis (not proven):** the 5 s run limit is wall-clock and starts before the runtime has booted (SECURITY.md G8).
  With ~100 compilers and runtimes on 16 cores, JVM and .NET start-up (the heaviest) alone takes more than 5 s; C, whose
  `main.exe` starts at once, never timed out. Support: 16 students (≈ one run per core) gave **0** problems; the thread
  pool was healthy (timer at most 70–79 ms late, at most 80 queued items), so it is **not** the s22 starvation again.
- **Not measured:** CPU time actually used by each timed-out run (would prove "waiting, not working").
- **Options for the owner (nothing built):**
  - (a) **A concurrency limit** in front of the executor: at most N runs at once (N ≈ cores), the others wait in a queue and
    the wait does not count against any limit. Smallest change; the host needs it anyway for 40+ students (P06).
  - (b) **Measure CPU time instead of wall-clock** for the run limit (Job Object per-job CPU time limit) with a generous
    wall-clock cap for programs that sleep or wait for input. Fairer, more work; changes G8.
  - (c) Re-run a TimedOut test once when the PC was busy. Hides the symptom, doubles the load.
  - Agent recommendation: (a) now or in P06, (b) considered in P08. The owner decides.

### 1b. Follow-up s32: option (a) built, finding 1 gone on this PC (D-036)
- Owner chose (a). `ConcurrencyLimitedExecutor` wraps the executor; the tool's new `--limit N` (default = cores = 16, `0` = off).
- Same 100 × 5 mix, seed 31, same PC, same day:

| Run (raw report in `stress/`) | Limit | Load-caused TimedOut | Other problems | Wall time | Median / p95 / slowest request |
|---|---|---|---|---|---|
| `20261203-132242.md` | 16 | **0** | 0 | 77.1 s | see raw report |
| `20261203-132412.md` | 16 | **0** | 0 | 76.0 s | 14.0 / 18.2 / 20.8 s |
| `20261203-132536.md` (control) | none | 110 | 0 | 72.8 s | 13.0 / 20.5 / 23.3 s |

- Request times now include the wait in line: that is what a student would feel (a result in ~14 s instead of a wrong TimedOut).
- No leftovers, no WER entries, no InternalError, thread-pool timer at most 66 ms late, in all three runs.
- **Not shown:** a PC with fewer cores; whether N = cores is right for the host (P06 sets it); the engine is not wired into the app yet (P05/P07 must use one shared instance).

### 2. Nothing else broke under load
- **0 cross-talk, 0 wrong results** (every Success had exactly its own `ok <token>`/`no <token>`; Passed/Failed right).
- **0 InternalError, 0 hangs, 0 exceptions, 0 slow cancels** (no cancel over 5 s in either run; in run 1 the slowest returned 1.7 s after the cancel, run 2 not broken down).
- **0 leftover run folders, 0 new Windows Error Reporting entries** in all six runs; pipe fallbacks 0, UI-limit fallbacks 0.
- **No compile timeouts:** under load Java compiled in 8–10 s and C# in 10–12 s, inside the 30 s compile limit.
- The tool process: handles 305 → peak ~850–900 → end ~370, threads back down; private memory 12 → ~104–131 MiB at the
  end (hypothesis: the kept results and a GC heap not yet collected; one run is not enough to call it a leak or not).

### 3. One leftover process in load run 2: very likely not ours
`dotnet.exe` pid 31928, started 13:00:00, **after all 500 requests had returned** (≈ 12:59:58). The Stop hook started
`dotnet test` (Fast tests) at that time. **Hypothesis:** it is that test run. Weakness of the tool: it finds leftovers
by process name and start time, not by parent; a run started while the stress test runs can look like a leftover.

### 4. Notes from the runs (not bugs in Ad Astra)
- **Python `sys.setrecursionlimit(10**6)` + endless recursion** runs on the heap until the 5 s limit (TimedOut), with no
  crash. Correct for that program; the catalogue uses the default recursion limit (RecursionError) instead.
- **The timing-sensitive runner tests fail when the PC is loaded.** The Stop hook's Fast tests ran during load run 2: 4
  failed (`…kills_the_programs_the_program_started` ×2, `A_child_that_outlives_its_parent…`, `An_endless_print_loop…`);
  on a quiet PC right after: **284/284**. Same family as s25/s29/s30 Problem 1. Lesson: never run the suite during a
  stress test.

## What this does not show
- A real classroom: lab PCs send their own runs (P07) and the host runs hidden tests (P06) over the network.
- Weaker hardware (fewer cores would raise finding 1), or antivirus differences.
- Long sessions (only ~80 s runs; no soak).
