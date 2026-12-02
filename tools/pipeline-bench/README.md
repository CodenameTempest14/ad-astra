# pipeline-bench

Stand-alone benchmark of the shared execution pipeline (`LanguageExecutor`, Python + C adapters) with real Python and GCC.
Run `node tools/pipeline-bench/run.mjs [--quick]`: it builds in Release, runs the benchmark (writes `out/results.json`) and renders `out/report.html` (graphs, self-contained). `out/` is git-ignored; a copy of the report is kept under `documentation/phase-reports/phase-03-execution-engine/performance/`.
