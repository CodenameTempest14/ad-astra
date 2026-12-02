# tests/AdAstra.FakeProgram

A tiny console program the process-runner tests start in place of a real student program (P03-03..06).
Its first argument picks what it does: `args`, `echo-stdin`, `stderr`, `exit`, `sleep`, `cwd`, `big-output`, `spawn-child` (starts a sleeping copy of itself that outlives it, P03-04), `alloc` (commits N MiB, P03-04), `flood` (writes to stdout forever, P03-05).
Not a test project and never shipped. The unit-test project references it so `AdAstra.FakeProgram.exe` is copied next to the tests.
