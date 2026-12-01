// P02-02 smoke check on the REAL app (not the spike): start AdAstra.exe, attach Playwright to its WebView2 over CDP,
// check that the Blazor root rendered, that a click reaches the C# handler, and that the window has the right title.
// Becomes the base of the UI-GATE `pass` script later in Phase 2.
//
// Build first:  dotnet build AdAstra.slnx          Run (from tests/ui-visual):  npm run app-smoke
//
// The debug port is opened only for this run through the environment variable below, on localhost only. The
// product never sets it. The script starts its own copy of the app with its own WebView2 profile folder, and
// stops only that copy (by process id).
import { chromium } from '@playwright/test';
import { spawn, execFileSync } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..', '..');
const exe = path.join(root, 'src', 'AdAstra.Desktop', 'bin', 'Debug', 'net10.0-windows10.0.17763.0', 'AdAstra.exe');
const outDir = path.join(os.tmpdir(), 'ad-astra-app-smoke');
const PORT = 9333;
if (!fs.existsSync(exe)) { console.error(`Build first: ${exe} not found`); process.exit(2); }
fs.mkdirSync(outDir, { recursive: true });
const profile = fs.mkdtempSync(path.join(os.tmpdir(), 'adastra-wv2-'));
const dataFolder = fs.mkdtempSync(path.join(os.tmpdir(), 'adastra-data-'));   // the app's logs and settings go here, not into the real profile

const app = spawn(exe, [], {
  env: { ...process.env, ADASTRA_DATA_FOLDER: dataFolder, WEBVIEW2_USER_DATA_FOLDER: profile, WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS: `--remote-debugging-port=${PORT}` },
  stdio: 'ignore',
});
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const results = [];
const check = (name, ok, detail) => { results.push({ name, ok }); console.log(`${ok ? 'PASS' : 'FAIL'}  ${name}${detail ? ' - ' + detail : ''}`); };
let failed = null;
try {
  let up = false;
  for (let i = 0; i < 60 && !up; i++) {
    try { up = (await fetch(`http://127.0.0.1:${PORT}/json/version`)).ok; } catch { await sleep(500); }
  }
  if (!up) throw new Error(`WebView2 debug port ${PORT} never opened (did the app start? is it already crashed?)`);
  const browser = await chromium.connectOverCDP(`http://127.0.0.1:${PORT}`);
  let page = null;
  for (let i = 0; i < 40 && !page; i++) {
    for (const p of browser.contexts().flatMap((c) => c.pages())) if (await p.$('#title').catch(() => null)) { page = p; break; }
    if (!page) await sleep(500);
  }
  if (!page) throw new Error('attached over CDP, but no page contains #title (the Blazor root never rendered)');

  check('Blazor root rendered', (await page.textContent('#title')) === 'Ad Astra', `heading "${await page.textContent('#title')}"`);

  // Page -> .NET: count the clicks that reach the button and compare with the C# counter (see spike-attach.mjs).
  const before = await page.evaluate(() => { window.__c = 0; document.getElementById('click').addEventListener('click', () => { window.__c++; }, true); return Number(document.getElementById('count').textContent); });
  await page.click('#click');
  let net = -1, dom = -2;
  for (let i = 0; i < 20 && net !== dom; i++) { await sleep(250); [net, dom] = await page.evaluate(() => [Number(document.getElementById('count').textContent), window.__c]); net -= before; }
  check('click reaches the C# handler', dom >= 1 && net === dom, `.NET counter rose by ${net}, page saw ${dom}`);

  // The window caption, read from Windows for THIS process id only.
  const caption = execFileSync('powershell', ['-NoProfile', '-Command', `(Get-Process -Id ${app.pid}).MainWindowTitle`], { encoding: 'utf8' }).trim();
  check('window title is "Ad Astra"', caption === 'Ad Astra', `caption "${caption}"`);

  // The app must have written its start-up line to the log folder (P02-03).
  const logDir = path.join(dataFolder, 'logs');
  const logFile = fs.existsSync(logDir) ? fs.readdirSync(logDir).find((f) => f.startsWith('adastra-')) : undefined;
  const logText = logFile ? fs.readFileSync(path.join(logDir, logFile), 'utf8') : '';
  check('log file written with the start-up line', logText.includes('Ad Astra starting'), logFile ? `${logFile}, ${logText.split(/\r?\n/).filter(Boolean).length} line(s)` : 'no log file');

  check('database created and migrated at start-up', fs.existsSync(path.join(dataFolder, 'adastra.db')) && logText.includes('Database ready'), 'adastra.db present, "Database ready" logged');

  const shot = path.join(outDir, 'app-smoke.png');
  await page.screenshot({ path: shot });
  console.log(`      screenshot: ${shot}`);
  await browser.close();
  if (results.some((r) => !r.ok)) failed = new Error(results.filter((r) => !r.ok).map((r) => r.name).join('; '));
} catch (e) {
  failed = e;
} finally {
  try { execFileSync('taskkill', ['/PID', String(app.pid), '/T', '/F'], { stdio: 'ignore' }); } catch { /* already gone */ }
  for (const d of [profile, dataFolder]) { try { fs.rmSync(d, { recursive: true, force: true }); } catch { /* still locked: harmless temp folder */ } }
}
if (failed) { console.error('APP SMOKE FAILED:', failed.message); process.exit(1); }
console.log('APP SMOKE OK');
