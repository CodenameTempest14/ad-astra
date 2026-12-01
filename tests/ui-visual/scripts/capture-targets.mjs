// UI-GATE step 1 (D-032): renders each target page design/targets/<id>/<state>.html in every theme at 1366x768 and saves
// design/targets/<id>/<state>__<theme>__1366x768.png. These images are what `npm run pass` compares the real app against.
//
//   npm run capture-targets                       all elements, all states, all themes
//   npm run capture-targets -- button             one element
//   npm run capture-targets -- button --state default --theme astra-dark
//
// A target page is plain HTML that links the app's own bundled CSS (Tabler, fonts, themes.css). It must not use the
// network: every request that is not a local file is blocked and reported, so a target can never depend on a CDN.
import { chromium } from '@playwright/test';
import fs from 'node:fs';
import path from 'node:path';
import { pathToFileURL } from 'node:url';
import { targetsDir, VIEWPORT, themes, targetStates, targetImage, takeFlag } from './lib/ui-gate.mjs';

const args = process.argv.slice(2);
const onlyState = takeFlag(args, '--state');
const onlyTheme = takeFlag(args, '--theme');
const ids = args.length ? args : (fs.existsSync(targetsDir) ? fs.readdirSync(targetsDir, { withFileTypes: true }).filter((d) => d.isDirectory()).map((d) => d.name) : []);
if (onlyTheme && !themes.some((t) => t.id === onlyTheme)) { console.error(`Unknown theme "${onlyTheme}". Themes: ${themes.map((t) => t.id).join(', ')}`); process.exit(2); }

// Playwright hides scrollbars by default; the real app shows them (WebView2), so a target must too (found with data-table, s04).
const browser = await chromium.launch({ ignoreDefaultArgs: ['--hide-scrollbars'] });
let written = 0, problems = 0;
try {
  for (const id of ids) {
    const states = targetStates(id).filter((s) => !onlyState || s === onlyState);
    if (!states.length) { console.error(`No target pages for "${id}" (expected design/targets/${id}/<state>.html)`); problems++; continue; }
    for (const theme of themes.filter((t) => !onlyTheme || t.id === onlyTheme)) {
      const context = await browser.newContext({ viewport: VIEWPORT, deviceScaleFactor: 1, colorScheme: theme.base });
      for (const state of states) {
        const page = await context.newPage();
        const blocked = [];
        // Only local files may load; the app is offline and so must a target be.
        await page.route('**/*', (route) => route.request().url().startsWith('file:') ? route.continue() : (blocked.push(route.request().url()), route.abort()));
        try {
          await page.goto(pathToFileURL(path.join(targetsDir, id, `${state}.html`)).href, { waitUntil: 'load' });
          // Same switch the app makes (ThemeHost): data-theme picks the generated block, data-bs-theme the Tabler base.
          await page.evaluate(({ themeId, base }) => { const h = document.documentElement; h.setAttribute('data-theme', themeId); h.setAttribute('data-bs-theme', base); }, { themeId: theme.id, base: theme.base });
          await page.addStyleTag({ content: '*,*::before,*::after{animation:none!important;transition:none!important;caret-color:transparent!important}' });   // same as the app's visual-test mode
          await page.evaluate(() => document.fonts.ready);
          await page.screenshot({ path: targetImage(id, state, theme.id), clip: { x: 0, y: 0, ...VIEWPORT } });
          console.log(`${blocked.length ? 'BLOCKED' : 'ok     '} ${id}/${state} ${theme.id}${blocked.length ? `  (network requests blocked: ${[...new Set(blocked)].join(', ')})` : ''}`);
          written++; if (blocked.length) problems++;
        } catch (e) { console.error(`FAILED  ${id}/${state} ${theme.id}: ${e.message.split('\n')[0]}`); problems++; }
        finally { await page.close(); }
      }
      await context.close();
    }
  }
} finally { await browser.close(); }
console.log(`\n${written} image(s) written, ${problems} problem(s).`);
process.exit(problems ? 1 : 0);
