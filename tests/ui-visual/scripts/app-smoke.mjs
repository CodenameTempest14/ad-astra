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

// Modes:  (none) the script opens the debug port itself through the environment variable;
//         --visual-test  starts the app with its own --visual-test flag and NO variable, so the APP must open the port (P02-08);
//         --expect-closed  normal start without the flag or variable: the debug port must stay closed (a product never opens one).
const VISUAL = process.argv.includes('--visual-test');
const EXPECT_CLOSED = process.argv.includes('--expect-closed');
const env = { ...process.env, ADASTRA_DATA_FOLDER: dataFolder, WEBVIEW2_USER_DATA_FOLDER: profile };
delete env.WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS;
if (!VISUAL && !EXPECT_CLOSED) env.WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS = `--remote-debugging-port=${PORT}`;
const launch = () => spawn(exe, VISUAL ? ['--visual-test'] : [], { env, stdio: 'ignore' });
let app = launch();   // replaced once by the restart check (P02-12: the theme choice survives a restart)
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
// Wait for the debug port, attach over CDP and return the page that shows the start screen (#title).
async function attach() {
  let up = false;
  for (let i = 0; i < 60 && !up; i++) {
    try { up = (await fetch(`http://127.0.0.1:${PORT}/json/version`)).ok; } catch { await sleep(500); }
  }
  if (!up) throw new Error(`WebView2 debug port ${PORT} never opened (did the app start? is it already crashed?)`);
  const browser = await chromium.connectOverCDP(`http://127.0.0.1:${PORT}`);
  for (let i = 0; i < 40; i++) {
    for (const p of browser.contexts().flatMap((c) => c.pages())) if (await p.$('#title').catch(() => null)) return { browser, page: p };
    await sleep(500);
  }
  throw new Error('attached over CDP, but no page contains #title (the Blazor root never rendered)');
}
const results = [];
const check = (name, ok, detail) => { results.push({ name, ok }); console.log(`${ok ? 'PASS' : 'FAIL'}  ${name}${detail ? ' - ' + detail : ''}`); };
let failed = null;
try {
  if (EXPECT_CLOSED) {
    await sleep(8000);   // the app needs a few seconds to start; a port that opens at all would have opened by now
    let open = false;
    try { open = (await fetch(`http://127.0.0.1:${PORT}/json/version`)).ok; } catch { /* closed, as wanted */ }
    check('debug port stays closed in a normal start', !open, open ? `port ${PORT} is OPEN` : `port ${PORT} closed`);
    check('app is still running', app.exitCode === null);
    if (results.some((r) => !r.ok)) throw new Error(results.filter((r) => !r.ok).map((r) => r.name).join('; '));
    process.exitCode = 0;
  } else {
  const { browser, page } = await attach();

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

  // P02 bundling: Tabler CSS applied, and both bundled fonts actually loaded from the app's own files (no network).
  const assets = await page.evaluate(async () => {
    await Promise.all([document.fonts.load('400 16px Inter'), document.fonts.load('400 16px "JetBrains Mono"')]);
    const loaded = [...document.fonts].filter((f) => f.status === 'loaded').map((f) => f.family.replace(/"/g, ''));
    return { tabler: getComputedStyle(document.documentElement).getPropertyValue('--tblr-blue').trim() !== '',
      bodyFont: getComputedStyle(document.body).fontFamily, loaded: [...new Set(loaded)] };
  });
  check('Tabler CSS bundled and applied', assets.tabler, assets.tabler ? '--tblr-blue defined' : '--tblr-blue missing');
  check('Inter and JetBrains Mono loaded from bundled files', assets.loaded.includes('Inter') && assets.loaded.includes('JetBrains Mono'), `loaded: ${assets.loaded.join(', ')}; body font: ${assets.bodyFont}`);

  // P02-12 theme engine: choose each theme with the top-bar switcher (palette button -> menu row) in the real window and
  // compare what the browser computed with themes.json.
  const themesCfg = JSON.parse(fs.readFileSync(path.resolve(import.meta.dirname, '../../../design/themes/themes.json'), 'utf8'));
  const settingsFile = path.join(dataFolder, 'settings.json');
  const toggle = 'header.navbar button[aria-label="Theme"]';
  // Blazor re-renders after the click's round trip to .NET, so wait (up to 3 s) for the menu to appear or go, never read at once.
  const menuBecomes = (open) => page.waitForSelector('header.navbar .dropdown-menu.show', { state: open ? 'attached' : 'detached', timeout: 3000 }).then(() => true).catch(() => false);
  const activeRow = () => page.$eval('header.navbar .dropdown-item.active', (e) => e.dataset.themeId).catch(() => null);

  // The switcher is AppDropdown's first real use: it opens, marks the current theme, and Escape / an outside click close it.
  await page.click(toggle);
  const opened = await menuBecomes(true);
  const marked = await activeRow();
  await page.keyboard.press('Escape');
  const escClosed = await menuBecomes(false);
  await page.click(toggle);
  const reopened = await menuBecomes(true);
  await page.mouse.click(683, 600);   // an empty spot below the start screen's content
  const outsideClosed = reopened && await menuBecomes(false);
  check('theme switcher: opens, marks the current theme, Escape and an outside click close it',
    opened && marked === themesCfg.default && escClosed && outsideClosed,
    `opened ${opened}, active row "${marked}", closed by Escape ${escClosed}, by outside click ${outsideClosed}`);

  for (const [id, t] of Object.entries(themesCfg.themes)) {
    await page.click(toggle);
    await page.click(`header.navbar [data-theme-id="${id}"]`);
    await page.mouse.move(1, 1);   // off every button: a hovered button shows Tabler's darker hover colour
    const closedAfterPick = await menuBecomes(false);
    await page.waitForFunction((want) => document.documentElement.getAttribute('data-theme') === want, id, { timeout: 5000 }).catch(() => {});
    await sleep(600);   // Tabler buttons animate colour for 0.15 s; reading earlier gives a half-way colour
    const got = await page.evaluate(() => {
      // Tabler writes colours as oklch(); paint one pixel and read it back to get plain rgb for the comparison.
      const toRgb = (c) => { const x = document.createElement('canvas').getContext('2d', { willReadFrequently: true }); x.fillStyle = c; x.fillRect(0, 0, 1, 1); const [r, g, b] = x.getImageData(0, 0, 1, 1).data; return `rgb(${r}, ${g}, ${b})`; };
      const cs = getComputedStyle(document.documentElement);
      const btn = getComputedStyle(document.getElementById('click'));
      return { theme: document.documentElement.dataset.theme, bs: document.documentElement.dataset.bsTheme,
        primary: cs.getPropertyValue('--tblr-primary').trim(), bodyBg: cs.getPropertyValue('--tblr-body-bg').trim(),
        bodyPaint: getComputedStyle(document.body).backgroundColor, btnBg: toRgb(btn.backgroundColor), btnFg: toRgb(btn.color) };
    });
    const rgb = (hex) => `rgb(${[1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16)).join(', ')})`;
    const saved = fs.existsSync(settingsFile) ? JSON.parse(fs.readFileSync(settingsFile, 'utf8')).themeId ?? JSON.parse(fs.readFileSync(settingsFile, 'utf8')).ThemeId : undefined;
    const ok = closedAfterPick && got.theme === id && got.bs === t.base && got.primary === t.semantic.primary.fill && got.bodyBg === t.vars['--tblr-body-bg']
      && got.bodyPaint === rgb(t.vars['--tblr-body-bg']) && got.btnBg === rgb(t.semantic.primary.fill) && got.btnFg === rgb(t.semantic.primary.fg) && (saved === id || (id === themesCfg.default && saved === undefined));   // the default is never written until another theme is chosen
    check(`theme ${id} (chosen in the top-bar switcher): page colours match themes.json and the choice is saved`, ok,
      `menu closed ${closedAfterPick}, data-theme ${got.theme}/${got.bs}, primary ${got.primary}, body ${got.bodyPaint}, button ${got.btnBg} on ${got.btnFg}, saved "${saved}"`);
  }

  const shot = path.join(outDir, 'app-smoke.png');
  await page.screenshot({ path: shot });
  console.log(`      screenshot: ${shot}`);
  if (VISUAL) {
    // P02-08: the app opened the port itself (we gave it no variable), logged the mode, and switched animations off.
    check('visual-test: log says visual-test mode is on', logText.includes('Visual-test mode on'), 'log line found');
    const anim = await page.evaluate(() => { const b = document.getElementById('click'); b.style.transition = 'color 5s'; const cs = getComputedStyle(b); return [cs.transitionDuration, cs.animationName]; });
    check('visual-test: animations and transitions are off', anim[0] === '0s' && anim[1] === 'none', `transition ${anim[0]}, animation ${anim[1]}`);

    // P02-13: Monaco is bundled and follows the theme. /dev/editor exists only in visual-test mode and has its own theme <select>.
    const external = [];
    // The app's own virtual host is https://0.0.0.N (BlazorWebView); anything else would be the network.
    page.on('request', (r) => { if (!/^(https?:\/\/(0\.0\.0\.\d+|localhost|127\.0\.0\.1)[:/]|data:|blob:)/i.test(r.url())) external.push(r.url()); });
    await page.evaluate(() => window.Blazor.navigateTo('/dev/editor'));
    const loaded = await page.waitForSelector('.adastra-monaco .monaco-editor', { timeout: 20000 }).then(() => true).catch(() => false);
    check('Monaco editor loads from the bundled files', loaded, loaded ? 'editor element drawn' : 'no .monaco-editor appeared in 20 s');
    if (loaded) {
      const typed = await page.evaluate(() => document.querySelector('.adastra-monaco .view-lines')?.textContent ?? '').then((s) => s.replace(/ /g, ' '));   // Monaco draws spaces as non-breaking spaces
      check('Monaco shows the sample code (python)', typed.includes('Hello, Ad Astra'), `text "${typed.trim().slice(0, 40)}"`);
      for (const [id, t] of Object.entries(themesCfg.themes)) {
        await page.selectOption('#dev-theme', id);
        const want = t.monacoTheme;
        const ok = await page.waitForFunction((w) => document.querySelector('.adastra-monaco')?.dataset.monacoReady === w
          && document.querySelector('.adastra-monaco .monaco-editor')?.classList.contains(w), want, { timeout: 5000 }).then(() => true).catch(() => false);
        const cls = await page.evaluate(() => document.querySelector('.adastra-monaco .monaco-editor')?.className ?? '');
        check(`Monaco theme follows ${id} (${want})`, ok, `editor classes: ${cls}`);
      }
    }
    check('Monaco made no network request outside the app', external.length === 0, external.length ? external.slice(0, 3).join(', ') : 'none');
  } else if (!EXPECT_CLOSED) {
    const anim = await page.evaluate(() => { const b = document.getElementById('click'); b.style.transition = 'color 5s'; return getComputedStyle(b).transitionDuration; });
    check('normal mode: transitions are NOT disabled (the check above can fail)', anim === '5s', `transition ${anim}`);
  }
  await browser.close();

  // P02-12: the saved theme survives a restart. Stop this copy, start a new one on the same data folder, and the page
  // must open in the theme settings.json holds (not the default, so the check can fail).
  const savedId = JSON.parse(fs.readFileSync(settingsFile, 'utf8')).themeId ?? JSON.parse(fs.readFileSync(settingsFile, 'utf8')).ThemeId;
  try { execFileSync('taskkill', ['/PID', String(app.pid), '/T', '/F'], { stdio: 'ignore' }); } catch { /* already gone */ }
  for (let i = 0; i < 20; i++) { try { await fetch(`http://127.0.0.1:${PORT}/json/version`); await sleep(500); } catch { break; } }   // wait for the port to close
  app = launch();
  const again = await attach();
  const after = await again.page.waitForFunction((w) => document.documentElement.getAttribute('data-theme') === w, savedId, { timeout: 10000 })
    .then(() => savedId).catch(() => again.page.evaluate(() => document.documentElement.getAttribute('data-theme')));
  check('theme choice survives an app restart', savedId !== themesCfg.default && after === savedId, `saved "${savedId}", after restart "${after}"`);
  await again.browser.close();
  } // end of the attach branch
  if (results.some((r) => !r.ok)) failed = new Error(results.filter((r) => !r.ok).map((r) => r.name).join('; '));
} catch (e) {
  failed = e;
} finally {
  try { execFileSync('taskkill', ['/PID', String(app.pid), '/T', '/F'], { stdio: 'ignore' }); } catch { /* already gone */ }
  for (const d of [profile, dataFolder]) { try { fs.rmSync(d, { recursive: true, force: true }); } catch { /* still locked: harmless temp folder */ } }
}
if (failed) { console.error('APP SMOKE FAILED:', failed.message); process.exit(1); }
console.log('APP SMOKE OK');
