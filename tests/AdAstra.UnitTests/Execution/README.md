# tests/AdAstra.UnitTests/Execution

Fast tests of toolchain detection against a pretend PC (fake locator and process runner), the execution contract (P03-01), the per-run folder (P03-02) and the process runner (P03-03 to P03-06: limits, output cap, cancellation; using `tests/AdAstra.FakeProgram`). `SystemProcessRunnerTests`: the toolchain-probe runner kills its program when the caller cancels (Phase 2 review carry-over). `UntrustedProcessRunnerLoadTests` (s22, not Fast): 16 output floods must end at the cap within 3 s while 64 silent programs run, on both pipe transports (overlapped, and the dedicated-thread fallback).

`OutputComparerTests` (P03-12, s26, 75 fast tests): the three comparison policies, edge cases (CRLF, trailing blank lines, NaN/Infinity as words, tolerance rules, huge outputs), and the rule that a wrong tolerance is refused.
