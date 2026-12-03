# Performance measurements (Phase 3)

`pipeline-benchmark-s21.html`: graphs of the shared pipeline (open in a browser). `results-s21.json`: the raw numbers. `exp-<threads>-<n>.json`: the thread-pool experiment (mixed stress only, default pool = 0 vs 400 minimum threads). Produced by `node tools/pipeline-bench/run.mjs` (s21, 16-core dev PC, real Python 3.13 and GCC 16.1).

`pipeline-benchmark-s22.html` / `results-s22.json`: the same benchmark after the s22 runner fix (overlapped pipes, dedicated-thread fallback), default thread pool. Mixed x64: 0 wrong of 400 (s21: 22), p95 2.3 s (s21: 5.3 s), outcome counts identical to the s21 400-minimum-threads experiment. 0 unexpected of 2,041 runs.
