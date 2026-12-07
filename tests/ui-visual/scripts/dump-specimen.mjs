// UI-GATE helper (s73): writes target pages design/targets/<id>/<state>.html from the app's OWN rendered specimen (/visual/<id>/<state>),
// the way the s57/s71/s72 targets were made by hand-written scratch scripts. Starts the REAL app in --visual-test mode (as `pass` does),
// shows each state in astra-dark, saves a screenshot to look at and the cleaned DOM as the target HTML:
//   * the specimen wrapper ([data-pass-ready]) is unwrapped and <script> elements and Blazor's error bar are dropped;
//   * input values and checked/selected states are written into the attributes (the DOM property is not serialised otherwise);
//   * Blazor's _bl_* reference attributes and its <!--!--> markers are removed;
//   * app paths (_content/AdAstra.UI/..., css/..., img/..., lib/...) point at src/AdAstra.UI/wwwroot/ instead.
// A target taken this way matches the app by construction, so LOOKING at the screenshot against the approved template is the only
// independent check: do that before approving the target and running capture-targets.
//
//   node scripts/dump-specimen.mjs <element-id> <state> [<state> ...] [--out <folder for screenshots>] [--no-write]
import { chromium } from '@playwright/test';
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { repoRoot, targetsDir, VIEWPORT, themes, takeFlag, takeSwitch } from './lib/ui-gate.mjs';

const args = process.argv.slice(2);
const outDir = takeFlag(args, '--out', path.join(os.tmpdir(), 'adastra-dump'));
const noWrite = takeSwitch(args, '--no-write');
const [id, ...states] = args;
if (!id || !states.length) { console.error('Usage: node scripts/dump-specimen.mjs <element-id> <state> [<state> ...] [--out dir] [--no-write]'); process.exit(2); }

const exe = path.join(repoRoot, 'src', 'AdAstra.Desktop', 'bin', 'Debug', 'net10.0-windows10.0.17763.0', 'AdAstra.exe');
if (!fs.existsSync(exe)) { console.error(`Build first (dotnet build AdAstra.slnx): ${exe} not found`); process.exit(2); }
fs.mkdirSync(outDir, { recursive: true });

const theme = themes.find((t) => t.id === 'astra-dark');
const head = (state) => `<!doctype html>
<html lang="en" data-theme="astra-dark" data-bs-theme="dark">
<head>
<meta charset="utf-8">
<title>Target: ${id} / ${state}</title>
<link rel="stylesheet" href="../../../src/AdAstra.UI/wwwroot/lib/tabler/tabler.min.css">
<link rel="stylesheet" href="../../../src/AdAstra.UI/wwwroot/css/fonts.css">
<link rel="stylesheet" href="../../../src/AdAstra.UI/wwwroot/css/typography.css">
<link rel="stylesheet" href="../../../src/AdAstra.UI/wwwroot/css/themes.css">
<link rel="stylesheet" href="../../../src/AdAstra.UI/wwwroot/css/components.css">
<style>html, body { margin: 0; }</style>
</head>
<body>
`;

const PORT = 9336;
const profile = fs.mkdtempSync(path.join(os.tmpdir(), 'adastra-wv2-'));
const dataFolder = fs.mkdtempSync(path.join(os.tmpdir(), 'adastra-data-'));
const env = { ...process.env, ADASTRA_DATA_FOLDER: dataFolder, WEBVIEW2_USER_DATA_FOLDER: profile };
delete env.WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS;
const app = spawn(exe, ['--visual-test', `--cdp-port=${PORT}`], { env, stdio: 'ignore' });
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

let browser;
let failed = false;
try {
  let up = false;
  for (let i = 0; i < 60 && !up; i++) { try { up = (await fetch(`http://127.0.0.1:${PORT}/json/version`)).ok; } catch { await sleep(500); } }
  if (!up) throw new Error(`The app's debug port ${PORT} never opened`);
  browser = await chromium.connectOverCDP(`http://127.0.0.1:${PORT}`);
  let page = null;
  for (let i = 0; i < 40 && !page; i++) {
    for (const p of browser.contexts().flatMap((c) => c.pages())) if (await p.evaluate(() => Boolean(window.adAstra && window.Blazor)).catch(() => false)) { page = p; break; }
    if (!page) await sleep(500);
  }
  if (!page) throw new Error('No page has the Blazor runtime');
  const cdp = await page.context().newCDPSession(page);
  await cdp.send('Emulation.setDeviceMetricsOverride', { width: VIEWPORT.width, height: VIEWPORT.height, deviceScaleFactor: 1, mobile: false });
  await page.evaluate(({ themeId, base }) => window.adAstra.applyTheme(themeId, base), { themeId: theme.id, base: theme.base });
  await sleep(1500);   // s72: the start-up redirect (/first-run) can land after the first draw; let it happen before the first state

  for (const state of states) {
    const ready = `[data-pass-ready="${id}/${state}"]`;
    let shown = false;
    for (let attempt = 1; attempt <= 3 && !shown; attempt++) {
      await page.evaluate((r) => window.Blazor.navigateTo(r), `/visual/${id}/${state}`);
      shown = await page.waitForSelector(ready, { state: 'attached', timeout: 10000 }).then(() => true).catch(() => false);
      if (shown) { await page.evaluate(() => document.fonts.ready); await sleep(500); shown = Boolean(await page.$(ready)); }
    }
    if (!shown) throw new Error(`/visual/${id}/${state} never showed ${ready}`);
    if (await page.$('#unknown-specimen')) throw new Error(`No specimen for ${id}/${state} (stale build?)`);
    // s75 (P05-06): Monaco draws after the specimen; wait for every editor, then keep its styles (editor.main.css and the <style>
    // elements Monaco adds to <head>) so the static target draws the same editor.
    let monacoHead = '';
    if (await page.$('.adastra-monaco')) {
      await page.waitForFunction(() => [...document.querySelectorAll('.adastra-monaco')].every((e) => e.dataset.monacoReady && e.querySelector('.view-lines')),
        null, { timeout: 20000 });
      await sleep(1000);
      monacoHead = await page.evaluate(() => [...document.head.querySelectorAll('link[rel=stylesheet], style')]
        .filter((e) => (e.tagName === 'LINK' && e.href.includes('/lib/monaco/')) || (e.tagName === 'STYLE' && /monaco|mtk|codicon/.test(e.className + e.textContent)))
        .map((e) => e.tagName === 'LINK'
          ? `<link rel="stylesheet" href="../../../src/AdAstra.UI/wwwroot/${new URL(e.href).pathname.replace(/^\/(?:_content\/AdAstra\.UI\/)?/, '')}">`
          : `<style>${e.textContent}</style>`)
        .join('\n'));
    }

    const shot = await cdp.send('Page.captureScreenshot', { format: 'png', clip: { x: 0, y: 0, width: VIEWPORT.width, height: VIEWPORT.height, scale: 1 } });
    const png = path.join(outDir, `${id}__${state}__astra-dark.png`);
    fs.writeFileSync(png, Buffer.from(shot.data, 'base64'));

    const scroll = await page.evaluate(() => [...document.querySelectorAll('.table-responsive, .table-scroll')]
      .filter((e) => e.scrollWidth > e.clientWidth + 1).length);

    const body = await page.evaluate((sel) => {
      const clone = document.body.cloneNode(true);
      // Values live in DOM properties, which outerHTML does not write: copy them from the live page into the clone's attributes.
      const live = document.body.querySelectorAll('input, textarea, select');
      const copy = clone.querySelectorAll('input, textarea, select');
      live.forEach((el, i) => {
        const c = copy[i];
        if (el.tagName === 'SELECT') { [...c.options].forEach((o, j) => { if (el.options[j].selected) o.setAttribute('selected', ''); else o.removeAttribute('selected'); }); }
        else if (el.type === 'checkbox' || el.type === 'radio') { if (el.checked) c.setAttribute('checked', ''); else c.removeAttribute('checked'); }
        else if (el.tagName === 'TEXTAREA') c.textContent = el.value;
        else c.setAttribute('value', el.value);
      });
      clone.querySelectorAll('script, #blazor-error-ui').forEach((e) => e.remove());
      const wrapper = clone.querySelector(sel);
      if (wrapper) wrapper.replaceWith(...wrapper.childNodes);
      clone.querySelectorAll('*').forEach((e) => [...e.attributes].filter((a) => a.name.startsWith('_bl_')).forEach((a) => e.removeAttribute(a.name)));
      return clone.innerHTML;
    }, ready);

    const html = head(state).replace('</head>', monacoHead ? `${monacoHead}\n</head>` : '</head>') + body
      .replace(/<!--!-->/g, '')
      .replace(/<!--[\s\S]*?-->/g, '')
      .replace(/(src|href)="(?:_content\/AdAstra\.UI\/)?((?:css|img|lib|fonts)\/[^"]*)"/g, '$1="../../../src/AdAstra.UI/wwwroot/$2"')
      .trim() + '\n</body>\n</html>\n';

    if (!noWrite) {
      fs.mkdirSync(path.join(targetsDir, id), { recursive: true });
      fs.writeFileSync(path.join(targetsDir, id, `${state}.html`), html);
    }
    console.log(`${id}/${state}: screenshot ${png}${noWrite ? '' : `, target design/targets/${id}/${state}.html`}${scroll ? `  WARNING: ${scroll} table(s) scroll sideways` : ''}`);
  }
} catch (e) {
  console.error(`DUMP FAILED: ${e.message}`);
  failed = true;
} finally {
  await browser?.close().catch(() => {});
  app.kill();
}
process.exit(failed ? 1 : 0);
