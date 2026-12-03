# pipeline-bench

Stand-alone benchmark of the shared execution pipeline (`LanguageExecutor`, Python + C adapters) with real Python and GCC.
Run `node tools/pipeline-bench/run.mjs [--quick]`: it builds in Release, runs the benchmark (writes `out/results.json`) and renders `out/report.html` (graphs, self-contained). `out/` is git-ignored; a copy of the report is kept under `documentation/phase-reports/phase-03-execution-engine/performance/`.

## Experiment: `--overhead` (s23)
`dotnet run -c Release --project tools/pipeline-bench -- --overhead` repeats the C pipeline steps by hand (create folder, write source, compile, run the new `main.exe` twice, run a byte-identical copy, delete the folder) and prints p50/mean/max per step. s23 result (30 runs, twice): the s21 "C overhead" of ~70 ms is the **first start of a new executable file** (~75 ms before the program starts; ~6 ms on a second start of the same file; ~45 ms for a fresh copy). Folder delete ~1 ms, never retried. Likely an antivirus check on first execution (not confirmed). Outside our code; no app change.
