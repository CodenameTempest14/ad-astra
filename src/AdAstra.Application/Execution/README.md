# src/AdAstra.Application/Execution/

The execution contract (MASTER-PLAN §9.2): `ExecutionRequest`, `ExecutionLimits`, `ExecutionResult`, `ExecutionOutcome` and `ICodeExecutor`. Interfaces and records only; the code that runs programs lives in `AdAstra.Execution`.

Grading (P03-12): `ComparisonPolicy` (Exact, IgnoreTrailingWhitespace, NumericTolerance with absolute/relative tolerance; `Describe()` gives the sentence the teacher screen shows) and `OutputComparer.AreEqual`, pure functions with no I/O. Each rule changes exactly what its description says and nothing else (MASTER-PLAN §9.3).
