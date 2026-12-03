// One command: build Release, run the benchmark, render the report.  node tools/pipeline-bench/run.mjs [--quick]
import { spawnSync } from 'node:child_process';
const quick = process.argv.includes('--quick') ? ['--quick'] : [];
const run = (cmd, args) => { const r = spawnSync(cmd, args, { stdio: 'inherit' }); if (r.status !== 0 && cmd !== 'dotnet') process.exit(r.status ?? 1); return r.status; };
if (run('dotnet', ['build', 'tools/pipeline-bench', '-c', 'Release', '--nologo', '-v', 'q']) !== 0) process.exit(1);
run('dotnet', ['run', '-c', 'Release', '--no-build', '--project', 'tools/pipeline-bench', '--', ...quick]);   // exit 1 = unexpected outcomes: still render the report
run('node', ['tools/pipeline-bench/report.mjs']);
