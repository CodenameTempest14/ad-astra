// Renders results.json into one self-contained report.html (inline SVG, no libraries).
// Usage: node tools/pipeline-bench/report.mjs [results.json] [report.html]
import fs from 'node:fs';

const inPath = process.argv[2] ?? 'tools/pipeline-bench/out/results.json';
const outPath = process.argv[3] ?? 'tools/pipeline-bench/out/report.html';
const d = JSON.parse(fs.readFileSync(inPath, 'utf8'));
const S = d.scenarios;
const by = (section) => S.filter((s) => s.section === section);
const one = (name) => S.find((s) => s.name === name);
const f0 = (x) => Math.round(x).toLocaleString('en-US');
const f1 = (x) => x.toFixed(1);

const C = { compile: '#c9822b', run: '#2d7dd2', over: '#8a8f98', p50: '#2d7dd2', p95: '#c9822b', max: '#c0392b', thr: '#2f9e6b', ok: '#2f9e6b', bad: '#c0392b' };
const esc = (s) => String(s).replace(/&/g, '&amp;').replace(/</g, '&lt;');

// ---- tiny SVG helpers ----------------------------------------------------------------------------------------------
const W = 760, H = 330, M = { l: 62, r: 20, t: 20, b: 52 };
const nice = (max) => { const p = 10 ** Math.floor(Math.log10(max)); const m = max / p; return (m <= 1 ? 1 : m <= 2 ? 2 : m <= 5 ? 5 : 10) * p; };
function axisY(max, label, fmt = f0) {
  const top = nice(max), ticks = 5; let g = '';
  for (let i = 0; i <= ticks; i++) {
    const v = (top * i) / ticks, y = H - M.b - (v / top) * (H - M.t - M.b);
    g += `<line x1="${M.l}" x2="${W - M.r}" y1="${y}" y2="${y}" class="grid"/><text x="${M.l - 8}" y="${y + 4}" text-anchor="end" class="tick">${fmt(v)}</text>`;
  }
  g += `<text transform="translate(16 ${(H - M.b + M.t) / 2}) rotate(-90)" text-anchor="middle" class="axl">${label}</text>`;
  return { g, top, y: (v) => H - M.b - (v / top) * (H - M.t - M.b) };
}
const svg = (inner, h = H) => `<svg viewBox="0 0 ${W} ${h}" role="img">${inner}</svg>`;
const legend = (items) => `<div class="legend">${items.map(([c, t]) => `<span><i style="background:${c}"></i>${t}</span>`).join('')}</div>`;

// 1. latency breakdown (stacked: compile, run, overhead) for the sequential success scenarios
function breakdownChart() {
  const rows = [
    ['raw runner\npython (1 process)', one('raw_runner_python_hello'), true],
    ['pipeline\npython hello', one('py_hello')],
    ['pipeline\npython stdin', one('py_stdin')],
    ['pipeline\npython 2M-loop', one('py_compute')],
    ['pipeline\nC hello', one('c_hello')],
  ].filter((r) => r[1]);
  const max = Math.max(...rows.map(([, s]) => s.wall.mean));
  const ax = axisY(max * 1.1, 'mean wall time (ms)');
  const bw = 70, gap = (W - M.l - M.r - bw * rows.length) / (rows.length + 1);
  let g = ax.g;
  rows.forEach(([label, s, raw], i) => {
    const x = M.l + gap + i * (bw + gap);
    const parts = raw ? [[s.wall.mean, C.run, 'run']] : [[s.meanCompileMs, C.compile, 'build/check'], [s.meanRunMs, C.run, 'run'], [s.meanOverheadMs, C.over, 'overhead']];
    let acc = 0;
    for (const [v, col] of parts) {
      const y1 = ax.y(acc + v), y0 = ax.y(acc);
      g += `<rect x="${x}" y="${y1}" width="${bw}" height="${Math.max(0, y0 - y1)}" fill="${col}"/>`;
      acc += v;
    }
    g += `<text x="${x + bw / 2}" y="${ax.y(acc) - 6}" text-anchor="middle" class="val">${f1(s.wall.mean)} ms</text>`;
    label.split('\n').forEach((t, k) => (g += `<text x="${x + bw / 2}" y="${H - M.b + 18 + k * 14}" text-anchor="middle" class="tick">${t}</text>`));
  });
  return svg(g) + legend([[C.compile, 'build / syntax check'], [C.run, 'program run'], [C.over, 'pipeline overhead (folder, file write, cleanup)']]);
}

// 2/3. concurrency: latency percentiles and throughput vs concurrency (log x)
function concurrencyCharts(section, title) {
  const rows = by(section);
  if (!rows.length) return '';
  const xs = rows.map((r) => r.concurrency), xmin = Math.log2(Math.min(...xs)), xmax = Math.log2(Math.max(...xs));
  const X = (c) => M.l + ((Math.log2(c) - xmin) / (xmax - xmin || 1)) * (W - M.l - M.r);
  const xlab = rows.map((r) => `<text x="${X(r.concurrency)}" y="${H - M.b + 18}" text-anchor="middle" class="tick">${r.concurrency}</text>`).join('') +
    `<text x="${(W + M.l) / 2}" y="${H - 8}" text-anchor="middle" class="axl">concurrent runs in flight</text>`;
  const line = (ax, key, col, pick) => {
    const pts = rows.map((r) => `${X(r.concurrency)},${ax.y(pick(r))}`).join(' ');
    return `<polyline points="${pts}" fill="none" stroke="${col}" stroke-width="2.5"/>` + rows.map((r) => `<circle cx="${X(r.concurrency)}" cy="${ax.y(pick(r))}" r="3.5" fill="${col}"><title>${key} @${r.concurrency}: ${f1(pick(r))}</title></circle>`).join('');
  };
  const maxLat = Math.max(...rows.map((r) => r.wall.max));
  const a1 = axisY(maxLat * 1.05, 'latency of one run (ms)');
  const lat = svg(a1.g + xlab + line(a1, 'max', C.max, (r) => r.wall.max) + line(a1, 'p95', C.p95, (r) => r.wall.p95) + line(a1, 'p50', C.p50, (r) => r.wall.p50));
  const a2 = axisY(Math.max(...rows.map((r) => r.throughput)) * 1.1, 'finished runs per second', f1);
  const thr = svg(a2.g + xlab + line(a2, 'runs/s', C.thr, (r) => r.throughput));
  const peak = rows.reduce((a, b) => (b.throughput > a.throughput ? b : a));
  return `<h3>${title}</h3><div class="two"><div>${lat}${legend([[C.p50, 'median (p50)'], [C.p95, 'p95'], [C.max, 'slowest']])}</div><div>${thr}${legend([[C.thr, 'throughput']])}</div></div>
  <p class="note">Peak throughput <b>${f1(peak.throughput)} runs/s</b> at ${peak.concurrency} in flight (this PC has ${d.machine.cores} logical cores). Beyond that, extra concurrency only adds waiting: median latency at ${rows.at(-1).concurrency} in flight is ${f0(rows.at(-1).wall.p50)} ms vs ${f0(rows[0].wall.p50)} ms alone.</p>`;
}

// 4. sequential scenario table (bars: p50 with p95 marker, log-free horizontal)
function scenarioBars() {
  const rows = by('sequential').concat(by('large_io'));
  const BH = 26, top = 16, h = top + rows.length * BH + 40, lw = 190;
  const max = Math.max(...rows.map((r) => r.wall.p95)) * 1.08;
  const X = (v) => lw + (v / max) * (W - lw - 70);
  let g = '';
  for (let i = 0; i <= 4; i++) { const v = (max * i) / 4; g += `<line x1="${X(v)}" x2="${X(v)}" y1="${top - 6}" y2="${h - 30}" class="grid"/><text x="${X(v)}" y="${h - 14}" text-anchor="middle" class="tick">${f0(v)}</text>`; }
  g += `<text x="${(W + lw) / 2}" y="${h - 1}" text-anchor="middle" class="axl">wall time of one run (ms): bar = median, tick = p95</text>`;
  rows.forEach((r, i) => {
    const y = top + i * BH;
    const col = r.language === 'c' ? C.compile : C.run;
    g += `<text x="${lw - 8}" y="${y + 16}" text-anchor="end" class="tick">${esc(r.name)}</text><rect x="${lw}" y="${y + 4}" width="${X(r.wall.p50) - lw}" height="16" fill="${col}"/>` +
      `<line x1="${X(r.wall.p95)}" x2="${X(r.wall.p95)}" y1="${y + 1}" y2="${y + 23}" stroke="${C.max}" stroke-width="2.5"/><text x="${X(r.wall.p95) + 6}" y="${y + 16}" class="val">${f0(r.wall.p50)} / ${f0(r.wall.p95)}</text>`;
  });
  return svg(g, h) + legend([[C.run, 'Python'], [C.compile, 'C (build + run)'], [C.max, 'p95']]);
}

// 5. mixed stress: latency by outcome (min / median / p95 / max range bars)
function mixedChart() {
  const groups = {};
  for (const s of d.mixed) (groups[s.scenario] ??= []).push(s.wallMs);
  const names = Object.keys(groups).sort((a, b) => median(groups[a]) - median(groups[b]));
  const BH = 26, top = 16, h = top + names.length * BH + 40, lw = 170;
  const max = Math.max(...Object.values(groups).flat()) * 1.05;
  const X = (v) => lw + (v / max) * (W - lw - 40);
  let g = '';
  for (let i = 0; i <= 4; i++) { const v = (max * i) / 4; g += `<line x1="${X(v)}" x2="${X(v)}" y1="${top - 6}" y2="${h - 30}" class="grid"/><text x="${X(v)}" y="${h - 14}" text-anchor="middle" class="tick">${f0(v)}</text>`; }
  g += `<text x="${(W + lw) / 2}" y="${h - 1}" text-anchor="middle" class="axl">latency under 64-way concurrent load (ms): min to max, dot = median</text>`;
  names.forEach((n, i) => {
    const a = groups[n].slice().sort((x, y) => x - y), y = top + i * BH + 13;
    g += `<text x="${lw - 8}" y="${y + 4}" text-anchor="end" class="tick">${esc(n)} (${a.length})</text><line x1="${X(a[0])}" x2="${X(a.at(-1))}" y1="${y}" y2="${y}" stroke="${C.over}" stroke-width="5" stroke-linecap="round"/>` +
      `<circle cx="${X(median(a))}" cy="${y}" r="6" fill="${C.run}"><title>median ${f0(median(a))} ms</title></circle>`;
  });
  return svg(g, h);
}
function median(a) { const s = a.slice().sort((x, y) => x - y); return s[Math.floor(s.length / 2)]; }

// 6. soak: host memory / handles over runs
function soakChart() {
  const p = d.soak;
  if (p.length < 2) return '';
  const xmax = p.at(-1).runs, X = (n) => M.l + (n / xmax) * (W - M.l - M.r);
  const mk = (key, label, col, fmt) => {
    const lo = Math.min(...p.map((q) => q[key])), hi = Math.max(...p.map((q) => q[key]));
    const span = Math.max(hi - lo, hi * 0.05, 1);
    const ax = axisY(hi + span, label, fmt);
    const base = nice(hi + span);
    const y = (v) => H - M.b - (v / base) * (H - M.t - M.b);
    const xl = p.map((q) => `<text x="${X(q.runs)}" y="${H - M.b + 18}" text-anchor="middle" class="tick">${q.runs}</text>`).join('') + `<text x="${(W + M.l) / 2}" y="${H - 8}" text-anchor="middle" class="axl">sequential runs completed</text>`;
    const pts = p.map((q) => `${X(q.runs)},${y(q[key])}`).join(' ');
    return svg(ax.g + xl + `<polyline points="${pts}" fill="none" stroke="${col}" stroke-width="2.5"/>` + p.map((q) => `<circle cx="${X(q.runs)}" cy="${y(q[key])}" r="3.5" fill="${col}"><title>${q.runs} runs: ${fmt(q[key])}</title></circle>`).join(''));
  };
  const first = p[0], last = p.at(-1);
  return `<div class="two"><div>${mk('privateMB', 'host private memory (MB)', C.compile, f1)}</div><div>${mk('handles', 'host open handles', C.run, f0)}</div></div>
  <p class="note">Over ${last.runs} runs: private memory ${f1(first.privateMB)} to ${f1(last.privateMB)} MB, handles ${first.handles} to ${last.handles}, threads ${first.threads} to ${last.threads}, managed heap ${f1(first.managedMB)} to ${f1(last.managedMB)} MB.</p>`;
}

// 7. experiment: same mixed stress with the default thread pool vs a pre-grown one (files exp-<minThreads>-<n>.json)
function experiment() {
  const dir = inPath.slice(0, Math.max(inPath.lastIndexOf('/'), inPath.lastIndexOf(String.fromCharCode(92))) + 1);
  const files = fs.existsSync(dir || '.') ? fs.readdirSync(dir || '.').filter((n) => /^exp-[0-9]+-[0-9]+[.]json$/.test(n)) : [];
  if (!files.length) return '';
  const groups = {};
  for (const n of files) {
    const j = JSON.parse(fs.readFileSync(dir + n, 'utf8'));
    const m = j.scenarios[0], fl = j.mixed.filter((s) => s.scenario === 'py_output_flood').map((s) => s.wallMs), mt = j.machine.minThreads;
    (groups[mt] ??= []).push({ bad: m.unexpected, total: m.totalWallMs, p95: m.wall.p95, flood: median(fl), floodBad: j.mixed.filter((s) => s.scenario === 'py_output_flood' && !s.asExpected).length, floodN: fl.length, ovh: m.meanOverheadMs });
  }
  const avg = (a, k) => a.reduce((s, x) => s + x[k], 0) / a.length;
  const rows = Object.keys(groups).sort((a, b) => a - b).map((k) => {
    const g = groups[k];
    return `<tr><td>${k === '0' ? 'default (.NET grows it slowly)' : 'pre-grown to ' + k + ' threads'}</td><td>${g.length}</td><td class="${avg(g, 'bad') ? 'bad' : 'ok'}">${f1(avg(g, 'bad'))} of 400</td><td>${f1(avg(g, 'floodBad'))} of ${f1(avg(g, 'floodN'))}</td><td>${f0(avg(g, 'flood'))}</td><td>${f0(avg(g, 'p95'))}</td><td>${f1(avg(g, 'total') / 1000)} s</td><td>${f0(avg(g, 'ovh'))}</td></tr>`;
  }).join('');
  return `<h2>Finding: thread-pool starvation under load</h2>
<p class="note">At 64 runs in flight, some output-flood programs ended as <b>TimedOut</b> (after the 5 s limit) instead of <b>OutputLimitExceeded</b> (normally about 115 ms). Cause: Windows anonymous pipes have no real asynchronous I/O, so every pipe read or write the runner awaits holds one thread-pool thread while it waits, and each run keeps up to three pipes open. 64 runs need about 190 blocked threads, and .NET adds new pool threads only once or twice a second, so some reads simply wait their turn past the timeout. Same stress, run twice per setting:</p>
<table><tr><th>Thread pool</th><th>runs</th><th>wrong outcomes</th><th>floods wrong</th><th>flood median ms</th><th>p95 ms</th><th>400 runs took</th><th>overhead ms</th></tr>${rows}</table>
<p class="note">So the pipeline is correct at moderate load, but a classroom of 30+ students submitting together can produce false "time limit exceeded" verdicts and slower runs. It is fixable inside the runner (give the pipe reads their own threads, or open the pipes for overlapped I/O). Nothing is changed yet; this needs your decision.</p>`;
}

// ---- numbers for the summary ---------------------------------------------------------------------------------------
const raw = one('raw_runner_python_hello'), hello = one('py_hello'), ch = one('c_hello');
const pySweep = by('concurrency_python'), cSweep = by('concurrency_c');
const peakPy = pySweep.reduce((a, b) => (b.throughput > a.throughput ? b : a));
const peakC = cSweep.length ? cSweep.reduce((a, b) => (b.throughput > a.throughput ? b : a)) : null;
const mixed = by('mixed')[0];
const h = d.hygiene;
const loop = one('py_infinite_loop_1s'), cancel = one('py_cancel_300ms');
const checks = [
  ['Every run ended with the expected outcome', h.unexpected === 0, `${h.unexpected} unexpected of ${f0(h.totalRuns)} runs`],
  ['No run folder left behind', h.leftoverFolders === 0, `${h.leftoverFolders} left`],
  ['No Python process left running', h.extraPython <= 0, `${h.extraPython} extra`],
  ['No compiled main.exe left running', h.leftoverMainExe === 0, `${h.leftoverMainExe} left`],
  ['Infinite loop stopped at its 1 s limit', loop && loop.wall.p95 < 1000 + 600, loop ? `median ${f0(loop.wall.p50)} ms, slowest ${f0(loop.wall.max)} ms` : 'n/a'],
  ['Cancel after 300 ms returns promptly', cancel && cancel.wall.p95 < 300 + 600, cancel ? `median ${f0(cancel.wall.p50)} ms, slowest ${f0(cancel.wall.max)} ms` : 'n/a'],
  ['Host memory flat during soak', d.soak.length > 1 && d.soak.at(-1).privateMB - d.soak[0].privateMB < 50, d.soak.length > 1 ? `${f1(d.soak.at(-1).privateMB - d.soak[0].privateMB)} MB change` : 'n/a'],
  ['Host handles flat during soak', d.soak.length > 1 && d.soak.at(-1).handles - d.soak[0].handles < 50, d.soak.length > 1 ? `${d.soak.at(-1).handles - d.soak[0].handles} change` : 'n/a'],
];

const kpi = (v, l, s = '') => `<div class="kpi"><b>${v}</b><span>${l}</span><em>${s}</em></div>`;
const html = `<!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>Pipeline Benchmark</title>
<style>
:root{--bg:#fff;--fg:#1b1f24;--mut:#5b6470;--card:#f5f7fa;--line:#dfe3e8}
@media (prefers-color-scheme:dark){:root{--bg:#14171b;--fg:#e8ebef;--mut:#9aa4b0;--card:#1d2127;--line:#2c333b}}
body{margin:0;background:var(--bg);color:var(--fg);font:15px/1.5 system-ui,Segoe UI,sans-serif}
main{max-width:860px;margin:0 auto;padding:24px 16px 60px}
h1{font-size:26px;margin:0 0 4px}h2{margin:38px 0 6px;font-size:20px}h3{margin:22px 0 4px;font-size:16px}
.sub{color:var(--mut);margin:0 0 20px}.note{color:var(--mut);font-size:13.5px;margin:6px 0 0}
.kpis{display:grid;grid-template-columns:repeat(auto-fit,minmax(170px,1fr));gap:10px}
.kpi{background:var(--card);border:1px solid var(--line);border-radius:10px;padding:12px 14px;display:flex;flex-direction:column}
.kpi b{font-size:24px}.kpi span{font-size:13px}.kpi em{font-size:12px;color:var(--mut);font-style:normal}
svg{width:100%;height:auto;display:block}.grid{stroke:var(--line)}.tick{fill:var(--mut);font-size:11px}.axl{fill:var(--mut);font-size:11.5px}.val{fill:var(--fg);font-size:11.5px}
.legend{display:flex;flex-wrap:wrap;gap:4px 16px;font-size:12.5px;color:var(--mut);margin:2px 0 0 62px}.legend i{display:inline-block;width:10px;height:10px;border-radius:2px;margin-right:5px}
.two{display:grid;grid-template-columns:1fr 1fr;gap:12px}@media(max-width:760px){.two{grid-template-columns:1fr}.legend{margin-left:0}}
table{border-collapse:collapse;width:100%;font-size:13px}th,td{padding:6px 8px;border-bottom:1px solid var(--line);text-align:right}th:first-child,td:first-child{text-align:left}th{color:var(--mut);font-weight:600}
.ok{color:${C.ok}}.bad{color:${C.bad}}
</style></head><body><main>
<h1>Shared pipeline benchmark</h1>
<p class="sub">${esc(d.machine.started)} · ${d.machine.cores} logical cores · .NET ${esc(d.machine.dotnet)} · ${f0(h.totalRuns)} real runs through <code>LanguageExecutor</code> with real Python and GCC${d.machine.quick ? ' · QUICK MODE (fewer runs)' : ''}</p>

<div class="kpis">
${kpi(f0(hello.wall.p50) + ' ms', 'Python hello, typical run', `p95 ${f0(hello.wall.p95)} ms · raw interpreter ${f0(raw.wall.p50)} ms`)}
${kpi(f0(ch.wall.p50) + ' ms', 'C hello, typical run', `compile ${f0(ch.meanCompileMs)} ms + run ${f0(ch.meanRunMs)} ms`)}
${kpi(f1(peakPy.throughput) + ' runs/s', 'Python peak throughput', `at ${peakPy.concurrency} in flight`)}
${peakC ? kpi(f1(peakC.throughput) + ' runs/s', 'C peak throughput', `at ${peakC.concurrency} in flight`) : ''}
${kpi(f0(d.coldStartMs) + ' ms', 'Very first run', 'JIT + toolchain detection, paid once')}
${kpi(f1(hello.meanOverheadMs) + ' ms', 'Pipeline overhead per run', 'folder + file write + cleanup + bookkeeping')}
</div>

<h2>Where the time goes</h2>
<p class="note">One run is: create folder, write source, build or syntax-check, run, delete folder. The grey part is everything the pipeline itself adds, outside the two child processes.</p>
${breakdownChart()}

<h2>Every scenario, one at a time</h2>
${scenarioBars()}

<h2>Concurrency: how many students at once</h2>
${concurrencyCharts('concurrency_python', 'Python hello')}
${concurrencyCharts('concurrency_c', 'C hello (a full gcc compile each time)')}

<h2>Maximum mixed load</h2>
<p class="note">${mixed.runs} runs, 64 at a time, a random mix of 12 kinds: hello, stdin, CPU-heavy, runtime error, syntax error, infinite loop (1 s limit), output flood, cancel, C hello, C compile error. Finished in ${f1(mixed.totalWallMs / 1000)} s = <b>${f1(mixed.throughput)} runs/s</b>; unexpected outcomes: <b class="${mixed.unexpected ? 'bad' : 'ok'}">${mixed.unexpected}</b>.</p>
${mixedChart()}

<h2>Leak soak</h2>
<p class="note">${one(S.find((s) => s.section === 'soak').name).runs} sequential runs; the host process is sampled along the way.</p>
${soakChart()}

${experiment()}

<h2>Health checks</h2>
<table><tr><th>Check</th><th>Result</th><th>Detail</th></tr>${checks.map(([n, ok, t]) => `<tr><td>${esc(n)}</td><td class="${ok ? 'ok' : 'bad'}">${ok ? 'pass' : 'FAIL'}</td><td>${esc(t)}</td></tr>`).join('')}</table>

<h2>All numbers</h2>
<table><tr><th>Scenario</th><th>conc.</th><th>runs</th><th>runs/s</th><th>min</th><th>mean</th><th>p50</th><th>p95</th><th>p99</th><th>max</th><th>overhead</th><th>bad</th></tr>
${S.map((s) => `<tr><td>${esc(s.name)}</td><td>${s.concurrency}</td><td>${s.runs}</td><td>${f1(s.throughput)}</td><td>${f0(s.wall.min)}</td><td>${f0(s.wall.mean)}</td><td>${f0(s.wall.p50)}</td><td>${f0(s.wall.p95)}</td><td>${f0(s.wall.p99)}</td><td>${f0(s.wall.max)}</td><td>${f1(s.meanOverheadMs)}</td><td class="${s.unexpected ? 'bad' : ''}">${s.unexpected}</td></tr>`).join('')}</table>
<p class="note">All times in milliseconds of wall-clock time as the caller sees them. "overhead" = wall time minus the build and run times the pipeline itself reports. Machine: ${esc(d.machine.os)}; Python at ${esc(d.machine.python)}; GCC at ${esc(d.machine.gcc)}.</p>
</main></body></html>`;
fs.writeFileSync(outPath, html);
console.log('wrote', outPath);
