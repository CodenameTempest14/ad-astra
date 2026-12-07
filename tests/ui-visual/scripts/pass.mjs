// UI-GATE step 2 (D-032, MASTER-PLAN 3.5): the Playwright pass. Starts the REAL app in --visual-test mode, shows each state of
// one element in each theme, captures it at 1366x768 and compares it with the approved target image from `capture-targets`.
// Writes PASS_REPORT.md (one verdict per state and theme) and exits 1 when anything is a Mismatch, so the gate can be scripted.
//
//   npm run pass -- button                         every target state, every theme
//   npm run pass -- button --state default --theme astra-dark
//   npm run pass -- button --session s03           names the capture folder design/captures/phase-02/<date>_s03/button/
//
// Contract with the app (each UI-xx item adds this; the first is `button`):
//   * the element's specimen screen lives at the route  /visual/<id>/<state>  (only reachable in visual-test mode);
//   * when it has finished rendering it carries the attribute  data-pass-ready  somewhere on the page.
// Verdicts: Match (<= 0.5 % of pixels differ), Acceptable deviation (a Mismatch the owner explained in
// design/targets/<id>/deviations.json as { "<state>__<theme>": { "reason": "...", "maxPixels": N } }; above the cap it is a
// Mismatch again, s35), Mismatch (blocks the next element).
// A target the owner has not approved (design/targets/approved.json) is refused unless --allow-unapproved is given;
// such a run is only a rehearsal and is marked as one in the report.
import { chromium } from '@playwright/test';
import { spawn, execFileSync } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { compareImages } from './compare.mjs';
import { repoRoot, targetsDir, VIEWPORT, VIEWPORT_NAME, themes, targetStates, targetImage, readApprovals, takeFlag, takeSwitch, judgeVerdict } from './lib/ui-gate.mjs';

const args = process.argv.slice(2);
const onlyState = takeFlag(args, '--state');
const onlyTheme = takeFlag(args, '--theme');
const session = takeFlag(args, '--session', 'dev');
const routeTemplate = takeFlag(args, '--route', '/visual/{id}/{state}');
const allowUnapproved = takeSwitch(args, '--allow-unapproved');
const minBottomGap = Number(takeFlag(args, '--min-bottom-gap', '32'));   // px a stretched ([data-pass-fill]) element must leave below it
const id = args[0];
if (!id) { console.error('Usage: npm run pass -- <element-id> [--state s] [--theme t] [--session sNN] [--allow-unapproved]'); process.exit(2); }

const exe = path.join(repoRoot, 'src', 'AdAstra.Desktop', 'bin', 'Debug', 'net10.0-windows10.0.17763.0', 'AdAstra.exe');
if (!fs.existsSync(exe)) { console.error(`Build first (dotnet build AdAstra.slnx): ${exe} not found`); process.exit(2); }

const states = targetStates(id).filter((s) => !onlyState || s === onlyState);
const useThemes = themes.filter((t) => !onlyTheme || t.id === onlyTheme);
if (!states.length) { console.error(`No target pages for "${id}" in design/targets/${id}/. Write the target first.`); process.exit(2); }
if (!useThemes.length) { console.error(`Unknown theme "${onlyTheme}". Themes: ${themes.map((t) => t.id).join(', ')}`); process.exit(2); }

const approval = readApprovals()[id];
if (!approval && !allowUnapproved) {
  console.error(`The target for "${id}" is not approved (design/targets/approved.json). The owner approves a target against its template once; until then a pass proves nothing. Use --allow-unapproved only to rehearse.`);
  process.exit(2);
}
const missing = states.flatMap((s) => useThemes.map((t) => targetImage(id, s, t.id))).filter((f) => !fs.existsSync(f));
if (missing.length) { console.error(`Target images missing (run: npm run capture-targets -- ${id}):\n  ${missing.map((f) => path.relative(repoRoot, f)).join('\n  ')}`); process.exit(2); }
const deviationsFile = path.join(targetsDir, id, 'deviations.json');
const deviations = fs.existsSync(deviationsFile) ? JSON.parse(fs.readFileSync(deviationsFile, 'utf8')) : {};

const date = new Date().toISOString().slice(0, 10);
const outRoot = path.join(repoRoot, 'design', 'captures', 'phase-02', `${date}_${session}`, id);
fs.mkdirSync(outRoot, { recursive: true });

// The app opens the debug port itself in --visual-test mode (P02-08); temp folders keep real settings and data out of it.
const PORT = 9335;
const profile = fs.mkdtempSync(path.join(os.tmpdir(), 'adastra-wv2-'));
const dataFolder = fs.mkdtempSync(path.join(os.tmpdir(), 'adastra-data-'));
const env = { ...process.env, ADASTRA_DATA_FOLDER: dataFolder, WEBVIEW2_USER_DATA_FOLDER: profile };
delete env.WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS;
const app = spawn(exe, ['--visual-test', `--cdp-port=${PORT}`], { env, stdio: 'ignore' });
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

const rows = [];
let browser;
let startEnv = 'not measured';
try {
  let up = false;
  for (let i = 0; i < 60 && !up; i++) { try { up = (await fetch(`http://127.0.0.1:${PORT}/json/version`)).ok; } catch { await sleep(500); } }
  if (!up) throw new Error(`The app's debug port ${PORT} never opened (did the app start in --visual-test mode?)`);
  browser = await chromium.connectOverCDP(`http://127.0.0.1:${PORT}`);
  let page = null;
  for (let i = 0; i < 40 && !page; i++) {
    for (const p of browser.contexts().flatMap((c) => c.pages())) if (await p.evaluate(() => Boolean(window.adAstra && window.Blazor)).catch(() => false)) { page = p; break; }
    if (!page) await sleep(500);
  }
  if (!page) throw new Error('Attached over CDP, but no page has the Blazor runtime (the app never rendered).');
  const cdp = await page.context().newCDPSession(page);
  // Diagnostics for the s35/s36 two-state race (a run either matches exactly or gives the s33 counts, in streaks): record what
  // the page saw at start-up and at each capture, so a bad run carries its own evidence in PASS_REPORT.md.
  const pageEnv = () => page.evaluate(() => `dpr ${devicePixelRatio} · inner ${innerWidth}x${innerHeight} · outer ${outerWidth}x${outerHeight} · screen ${screen.width}x${screen.height} · ${document.visibilityState}${document.hasFocus() ? ' · focused' : ''}`);
  startEnv = await pageEnv();
  // Emulate the capture viewport BEFORE the first navigation (s09). Set only after it, the first specimen was laid out at the
  // window's real scaling (125 %) and then re-laid out at scale 1, which left vertically centred text 1 px low in the first
  // theme only (shell-top-bar astra-dark, 979 px). The same call before each capture below stays.
  await cdp.send('Emulation.setDeviceMetricsOverride', { width: VIEWPORT.width, height: VIEWPORT.height, deviceScaleFactor: 1, mobile: false });
  await sleep(200);

  for (const theme of useThemes) {
    // Appearance only (same call ThemeHost makes); nothing is saved to settings.
    await page.evaluate(({ themeId, base }) => window.adAstra.applyTheme(themeId, base), { themeId: theme.id, base: theme.base });
    for (const state of states) {
      const key = `${state}__${theme.id}`;
      const route = routeTemplate.replace('{id}', id).replace('{state}', state);
      const row = { state, theme: theme.id, route };
      try {
        // The very first navigation after start-up once timed out (s04, card) and worked on a rerun, so ask once more before
        // calling it a failure. This only retries the navigation; the pixel comparison is never loosened.
        // This exact specimen, not any [data-pass-ready]: the previous state's wrapper must not count as ready (s56).
        const readySelector = `[data-pass-ready="${id}/${state}"]`;
        let shot = null;
        // s56: the app's own start-up redirect (the session gate sending an empty database to /first-run) once landed AFTER the first
        // specimen had drawn, so the first capture of every run was the first-run page. A capture now only counts when this specimen is
        // still on screen right after it; otherwise navigate and capture once more. The pixel comparison is never loosened.
        for (let capture = 1; capture <= 2 && !shot; capture++) {
          let ready = false;
          for (let attempt = 1; attempt <= 2 && !ready; attempt++) {
            await page.evaluate((r) => window.Blazor.navigateTo(r), route);
            // 'attached', not the default 'visible': a specimen made only of fixed-position parts (the shell sidebar) leaves the
            // wrapper with zero size, so it never counts as visible. Blazor sets the attribute in the same render as the content.
            ready = await page.waitForSelector(readySelector, { state: 'attached', timeout: 10000 }).then(() => true).catch(() => false);
          }
          if (!ready) throw new Error(`Route ${route} never showed ${readySelector} (is the specimen screen built and reachable in visual-test mode?)`);
          // The fallback "No specimen" page also carries data-pass-ready. A mostly empty target (a top bar) differed from it by
          // only 0.39 %, so a stale build once "matched" (s09). No specimen is never a Match.
          if (await page.$('#unknown-specimen')) throw new Error(`The app has no specimen for ${id}/${state} (stale build? run dotnet build AdAstra.slnx)`);
          await page.evaluate(() => document.fonts.ready);
          // s75 (P05-06): Monaco loads and draws after the specimen has rendered; wait until every editor on the page is ready.
          if (await page.$('.adastra-monaco')) {
            await page.waitForFunction(() => [...document.querySelectorAll('.adastra-monaco')].every((e) => e.dataset.monacoReady && e.querySelector('.view-lines')),
              null, { timeout: 20000 });
            await sleep(700);
          }
          await sleep(300);
          // Capture by CDP viewport emulation, not by window size: at 125 % Windows scaling the window is not 1366x768 (spike finding).
          await cdp.send('Emulation.setDeviceMetricsOverride', { width: VIEWPORT.width, height: VIEWPORT.height, deviceScaleFactor: 1, mobile: false });
          await sleep(200);
          row.env = await pageEnv();
          const taken = await cdp.send('Page.captureScreenshot', { format: 'png', clip: { x: 0, y: 0, width: VIEWPORT.width, height: VIEWPORT.height, scale: 1 } });
          if (await page.$(readySelector)) shot = taken;
          else row.env += ` · capture ${capture} was not the specimen (the app navigated away), taken again`;
        }
        if (!shot) throw new Error(`The app left ${route} twice while it was being captured (start-up redirect?)`);
        // Layout check for elements that stretch to the page height (marked data-pass-fill): they must leave a bottom margin and
        // the page itself must not scroll. A filled card that touches the bottom edge fails even if the pixels happen to match.
        const layout = await page.evaluate((minGap) => {
          const el = document.querySelector('[data-pass-fill]');
          if (!el) return null;
          const gap = Math.round(window.innerHeight - el.getBoundingClientRect().bottom);
          const pageScrolls = document.documentElement.scrollHeight > window.innerHeight;
          return { gap, pageScrolls, problem: gap < minGap ? `touches the bottom: ${gap}px below it, at least ${minGap}px required` : pageScrolls ? 'the page itself scrolls (the element is taller than the window)' : null };
        }, minBottomGap);
        await cdp.send('Emulation.clearDeviceMetricsOverride');
        const actual = path.join(outRoot, `${key}__${VIEWPORT_NAME}.png`);
        fs.writeFileSync(actual, Buffer.from(shot.data, 'base64'));
        const result = await compareImages(targetImage(id, state, theme.id), actual, { outDir: path.join(outRoot, 'compare', key) });
        row.result = result;
        const judged = judgeVerdict(result, deviations[key]);
        row.verdict = judged.verdict;
        if (judged.reason) row.reason = judged.reason;
        if (judged.error) row.error = judged.error; else if (judged.verdict === 'Mismatch' && result.reason) row.error = result.reason;
        if (layout) row.layoutNote = `bottom gap ${layout.gap}px`;
        if (layout?.problem) { row.verdict = 'Mismatch'; row.error = `Layout: ${layout.problem}`; }
      } catch (e) { row.verdict = 'Mismatch'; row.error = e.message.split('\n')[0]; }
      rows.push(row);
      const r = row.result;
      console.log(`${row.verdict.padEnd(21)} ${id}/${state} ${theme.id}  ${row.error ?? (r.sameSize ? `${r.mismatchPixels} px differ (${r.mismatchPct}%)` : `sizes differ (target ${r.templateSize}, app ${r.actualSize})`)}  [${row.env ?? '-'}]`);
    }
  }
} catch (e) {
  console.error(`PASS COULD NOT RUN: ${e.message}`);
  rows.push({ state: '-', theme: '-', verdict: 'Mismatch', error: e.message });
} finally {
  await browser?.close().catch(() => {});
  try { execFileSync('taskkill', ['/PID', String(app.pid), '/T', '/F'], { stdio: 'ignore' }); } catch { /* already gone */ }
  await sleep(1000);
  for (const d of [profile, dataFolder]) { try { fs.rmSync(d, { recursive: true, force: true }); } catch { /* still locked: harmless temp folder */ } }
}

const count = (v) => rows.filter((r) => r.verdict === v).length;
const overall = rows.length && count('Mismatch') === 0 ? 'No Mismatch' : 'MISMATCH';
const rel = (p) => path.relative(outRoot, p).replaceAll('\\', '/');
const report = `# PASS_REPORT — ${id} — ${date} (${session})

${allowUnapproved && !approval ? '> **Rehearsal: the target is NOT approved by the owner. This run does not count for the UI-GATE.**\n\n' : ''}**Result: ${overall}** — ${count('Match')} Match, ${count('Acceptable deviation')} Acceptable deviation, ${count('Mismatch')} Mismatch.
Target approval: ${approval ? `${approval.approvedBy}, ${approval.date}` : 'none'} · viewport ${VIEWPORT_NAME} · allowed difference 0.5 % of pixels (D-032).
Page at start-up (before viewport emulation): ${startEnv}.

| State | Theme | Verdict | Differing pixels | Page at capture | Evidence |
|---|---|---|---|---|---|
${rows.map((r) => {
    const res = r.result;
    const detail = r.error ? r.error : res.sameSize ? `${res.mismatchPixels} (${res.mismatchPct} %)` : `sizes differ (${res.templateSize} vs ${res.actualSize})`;
    const evidence = res ? `[side-by-side](${rel(path.join(res.outDir, 'side-by-side.png'))})` : '—';
    return `| ${r.state} | ${r.theme} | **${r.verdict}**${r.reason ? ` — ${r.reason}` : ''} | ${detail} | ${r.env ?? '—'} | ${evidence} |`;
  }).join('\n')}

Review checklist (MASTER-PLAN 3.5 step 5) is done by looking at the side-by-side images; a Match only says the pixels agree with the approved target.
`;
fs.writeFileSync(path.join(outRoot, 'PASS_REPORT.md'), report);
// The registry's "Last visual pass" column reads this file.
fs.mkdirSync(path.join(targetsDir, id), { recursive: true });
fs.writeFileSync(path.join(targetsDir, id, 'last-pass.json'), JSON.stringify({
  date, session, result: overall, rehearsal: Boolean(allowUnapproved && !approval), report: path.relative(repoRoot, path.join(outRoot, 'PASS_REPORT.md')).replaceAll('\\', '/'),
  counts: { match: count('Match'), acceptable: count('Acceptable deviation'), mismatch: count('Mismatch') } }, null, 2) + '\n');
console.log(`\n${overall}. Report: ${path.relative(repoRoot, path.join(outRoot, 'PASS_REPORT.md'))}`);
process.exit(overall === 'No Mismatch' ? 0 : 1);
