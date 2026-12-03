# src/AdAstra.Application/Execution/

The execution contract (MASTER-PLAN §9.2): `ExecutionRequest`, `ExecutionLimits`, `ExecutionResult`, `ExecutionOutcome` and `ICodeExecutor`. Interfaces and records only; the code that runs programs lives in `AdAstra.Execution`.

Grading (P03-12): `ComparisonPolicy` (Exact, IgnoreTrailingWhitespace, NumericTolerance with absolute/relative tolerance; `Describe()` gives the sentence the teacher screen shows) and `OutputComparer.AreEqual`, pure functions with no I/O. Each rule changes exactly what its description says and nothing else (MASTER-PLAN §9.3).

Scoring (P03-13, D-012): `ScoreCalculator.Calculate` (points × passed weight ÷ total weight, or all-or-nothing; decimal, two places) and `ScoreCalculator.Passed` (run succeeded AND output matches the test's policy). Pure; not wired into the app yet.

Concurrency limit (s32, D-036): `ConcurrencyLimitedExecutor` wraps any `ICodeExecutor` so that at most N runs (default = logical cores) are inside the engine at once; the others wait before any compile/run limit starts, and a cancel while waiting returns `Cancelled`. Use one shared instance per PC. Not wired into the app yet (P05/P07).
