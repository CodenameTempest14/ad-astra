# src/AdAstra.Execution/Running

Running student code: the per-run folder (`RunWorkspace`, P03-02) and the process runner for untrusted code (`SandboxedProcessRunner`, P03-03; timeout, output cap and cancellation follow in P03-04..06). The name does not claim isolation: see SECURITY.md (P03-15).
Not the toolchain probe runner (`Toolchains/SystemProcessRunner`), which is only for `gcc --version` style checks.
