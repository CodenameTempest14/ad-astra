// P01-18 spike check: start the WPF + BlazorWebView window, attach Playwright to its WebView2 over CDP,
// prove we can read the page, click a Blazor button and see the UI change, then capture a screenshot.
//
// Build first:  cd tests/ui-visual/spike/AdAstraSpike && dotnet build
// Run:          cd tests/ui-visual && npm run spike-attach
//
// The debug port is opened only for this run, by the environment variable below, and only on localhost.
// The real product must never set it (WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS is read from the environment of the
// process that starts the app, so shipping builds are unaffected unless someone sets it on purpose).
import { chromium } from '@playwright/test';
import { spawn, execFileSync } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..', '..');
const exe = path.join(root, 'tests', 'ui-visual', 'spike', 'AdAstraSpike', 'bin', 'Debug', 'net10.0-windows10.0.17763.0', 'AdAstraSpike.exe');
const outDir = path.join(root, 'design', 'captures', 'phase-01', '2026-12-01_s02');
const PORT = 9222;
if (!fs.existsSync(exe)) { console.error(`Build the spike first: ${exe} not found`); process.exit(2); }
fs.mkdirSync(outDir, { recursive: true });

const app = spawn(exe, [], {
  env: { ...process.env, WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS: `--remote-debugging-port=${PORT}` },
  stdio: 'ignore',
});
let failed = null;
try {
  // Wait for the WebView2 debug endpoint to come up.
  let up = false;
  for (let i = 0; i < 60 && !up; i++) {
    try { up = (await fetch(`http://127.0.0.1:${PORT}/json/version`)).ok; } catch { await new Promise((r) => setTimeout(r, 500)); }
  }
  if (!up) throw new Error(`WebView2 debug port ${PORT} never opened`);

  const browser = await chromium.connectOverCDP(`http://127.0.0.1:${PORT}`);
  // The WebView2 may expose about:blank first; poll every page until the one that contains the Blazor app appears.
  let page = null;
  for (let i = 0; i < 40 && !page; i++) {
    for (const p of browser.contexts().flatMap((c) => c.pages())) {
      if (await p.$('#title').catch(() => null)) { page = p; break; }
    }
    if (!page) await new Promise((r) => setTimeout(r, 500));
  }
  if (!page) throw new Error('attached over CDP, but no page contains #title (Blazor UI never rendered)');
  console.log(`attached to page: ${page.url()} title="${await page.title()}"`);

  const results = [];
  const check = (name, ok, detail) => { results.push({ name, ok }); console.log(`${ok ? 'PASS' : 'FAIL'}  ${name}${detail ? ' - ' + detail : ''}`); };
  const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

  // 1. Playwright can read the Blazor-rendered page.
  const heading = await page.textContent('#title');
  check('read the page over CDP', heading === 'Hello from Ad Astra', `heading "${heading}"`);

  // 2. Capture (taken before the interaction checks so a failing check still leaves the evidence).
  // The file name carries the REAL pixel size read from the PNG header: the window's client area is not
  // automatically 1366x768 (display scaling and window chrome), and compare.mjs treats a size difference as a Mismatch.
  // s02: s01 got 1690x914 (125 % display scaling). Sizing the window alone is not exact (1366 WPF units rounded to
  // 1367 CSS px) and screenshot({ scale: 'css' }) is ignored over CDP. So, like Playwright's own viewport option, the
  // capture emulates the template viewport (1366x768, device scale 1) through CDP and clears it afterwards.
  const cdp = await page.context().newCDPSession(page);
  await cdp.send('Emulation.setDeviceMetricsOverride', { width: 1366, height: 768, deviceScaleFactor: 1, mobile: false });
  await sleep(300);
  const [vp, dpr] = await page.evaluate(() => [`${window.innerWidth}x${window.innerHeight}`, window.devicePixelRatio]);
  // The WebView2 still renders at the monitor's pixel ratio, so the clip is scaled down by it to get CSS-pixel output.
  const { data } = await cdp.send('Page.captureScreenshot', { format: 'png', clip: { x: 0, y: 0, width: 1366, height: 768, scale: 1 / dpr } });
  const png = Buffer.from(data, 'base64');
  await cdp.send('Emulation.clearDeviceMetricsOverride');
  console.log(`      devicePixelRatio during capture: ${dpr}`);
  const size = `${png.readUInt32BE(16)}x${png.readUInt32BE(20)}`;
  const shot = path.join(outDir, `spike-webview2__dark__${size}.png`);
  fs.writeFileSync(shot, png);
  check('capture a screenshot at the template viewport', vp === '1366x768' && size === '1366x768', `CSS viewport ${vp}, image ${size}, ${path.relative(root, shot)}`);

  // 3. .NET -> page: a timer inside the component updates the page by itself.
  const t0 = Number(await page.textContent('#ticks')); await sleep(2500); const t1 = Number(await page.textContent('#ticks'));
  check('host -> page updates (timer ticks)', t1 > t0, `ticks ${t0} -> ${t1}`);

  // 4. page -> .NET: a mouse click must run the C# handler and re-render. (P01-18a: failed in s01 because the
  // spike had no _Imports.razor, so @onclick compiled to plain markup.) Real mouse input from the desktop can also
  // reach the window (seen in s02: trusted clicks before the script clicked), so the check does not expect "1".
  // Instead the page counts every click that reaches the button, and the .NET counter must match that count.
  const seen = await page.evaluate(() => {
    window.__clicks = 0;
    document.getElementById('click').addEventListener('click', () => { window.__clicks++; }, true);
    return Number(document.getElementById('count').textContent);
  });
  await page.click('#click');
  let net = -1, dom = -2;
  for (let i = 0; i < 20 && net !== dom; i++) {
    await sleep(250);
    [net, dom] = await page.evaluate(() => [Number(document.getElementById('count').textContent), window.__clicks]);
    net -= seen;
  }
  check('page -> .NET event (button click)', dom >= 1 && net === dom, `.NET counter rose by ${net}, page saw ${dom} click(s)`);
  if (results.some((r) => !r.ok)) failed = new Error(results.filter((r) => !r.ok).map((r) => r.name).join('; '));
  await browser.close();
} catch (e) {
  failed = e;
} finally {
  try { execFileSync('taskkill', ['/PID', String(app.pid), '/T', '/F'], { stdio: 'ignore' }); } catch { /* already gone */ }
}
if (failed) { console.error('SPIKE CHECKS FAILED:', failed.message); process.exit(1); }
console.log('SPIKE OK');
