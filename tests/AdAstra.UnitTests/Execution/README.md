# tests/AdAstra.UnitTests/Execution

Fast tests of toolchain detection against a pretend PC (fake locator and process runner), the execution contract (P03-01), the per-run folder (P03-02) and the process runner (P03-03 to P03-06: limits, output cap, cancellation; using `tests/AdAstra.FakeProgram`). `SystemProcessRunnerTests`: the toolchain-probe runner kills its program when the caller cancels (Phase 2 review carry-over).
