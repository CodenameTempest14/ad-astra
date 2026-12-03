# stress-test

The Phase 3 closing stress test (phase-only rule in `documentation/phases/phase-03-execution-engine.md`, s31).
A stand-alone console that drives the real execution pipeline (`LanguageExecutor` with all five adapters and the real
compilers on this PC). It is not part of `AdAstra.slnx` and never runs inside `dotnet test`.

## What it does
- **Load run (default):** 100 simulated students start together; each sends 5 requests one after the other (500
  `ExecuteAsync` calls). The mix is fixed and seeded: valid 30 %, wrong output 12 %, compile error 10 %, runtime error
  10 %, infinite loop 8 %, output flood 8 %, cancel (after 3 s) 8 %, stack overflow 7 %, memory hog 7 %, spread evenly
  over C, C++, Java, Python and C#.
- Every request gets a unique token on stdin and the programs echo it, so output that reaches the wrong student shows up as
  **cross-talk**. Each result is checked against the outcome and output that program must give (valid → Passed, wrong
  output → Failed, through `ScoreCalculator.Verdict`).
- It also records hangs, exceptions, `InternalError`s, timeouts not caused by the program, slow cancels, leftover processes
  and run folders, new Windows Error Reporting entries, its own memory/handles/threads, the thread pool and the lag of a
  250 ms timer (the starvation signal).

## Run
Build first, then run from the repository root (the report path is relative to it):

    dotnet build tools/stress-test -c Release
    dotnet run -c Release --no-build --project tools/stress-test                  # load run, 100 x 5
    dotnet run -c Release --no-build --project tools/stress-test -- --catalogue   # each of the 45 cases once, no load
    dotnet run -c Release --no-build --project tools/stress-test -- --inject-fault   # must report 2 cross-talk problems

Options: `--students N`, `--requests M`, `--seed S`, `--report <path>`, `--limit N` (s32: at most N runs inside the engine at once through `ConcurrencyLimitedExecutor`; default = logical cores; `0` = no limit, the s31 behaviour). Exit code 0 = no problem found, 1 = problems.
Each run writes a raw report to `documentation/phase-reports/phase-03-execution-engine/stress/`.

It uses the whole PC for minutes (hundreds of compilers). Close other heavy work first.
