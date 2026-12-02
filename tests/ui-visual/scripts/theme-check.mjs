// Applies every theme in design/themes/themes.json to real Tabler template pages, then
//  1. measures the WCAG contrast of every visible piece of text, and the non-text parts (control borders, icons, focus ring; WCAG 1.4.11, 3:1), and
//  2. saves a screenshot per theme × page,
// and writes design/themes/THEME_REPORT.md. Proves "each theme works with the templates" (D-020).
//
// Usage (from tests/ui-visual):  npm run theme-check [-- <theme-id> ...] [--update]
//   Without --update the screenshots and THEME_REPORT.md go to a temp folder, so committed captures in
//   design/themes/ are never overwritten by a normal run (P02-OPEN-09). Pass --update to refresh them.
//   Exit code: 0 only if every page was checked and nothing failed. A contrast failure, a page that could
//   not be checked, or a browser crash/disconnect exits 1.
import { chromium } from '@playwright/test';
import { readFile, writeFile, mkdir } from 'node:fs/promises';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import os from 'node:os';

const repoRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../../..');
const themesDir = path.join(repoRoot, 'design', 'themes');
const cfg = JSON.parse(await readFile(path.join(themesDir, 'themes.json'), 'utf8'));
const args = process.argv.slice(2);
const update = args.includes('--update');
const only = args.filter((a) => !a.startsWith('--'));
const outRoot = update ? themesDir : path.join(os.tmpdir(), 'ad-astra-theme-check');
const themeIds = Object.keys(cfg.themes).filter((id) => !only.length || only.includes(id));
const viewport = { width: 1366, height: 768 };
const HIDE = '.tblr-banner, .btn-floating';

import { scanContrast } from './contrast-scan.mjs';

const browser = await chromium.launch();
let crashed = false, closing = false;
browser.on('disconnected', () => { if (!closing) { crashed = true; console.log('BROWSER CRASHED OR DISCONNECTED: the run cannot pass.'); } });
const results = {};
for (const id of themeIds) {
  const theme = cfg.themes[id];
  // Expand "semantic" entries into --tblr-<name>, --tblr-<name>-rgb and --tblr-<name>-fg.
  const hexToRgb = (hex) => [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16)).join(',');
  const vars = { ...theme.vars };
  for (const [name, { fill, fg }] of Object.entries(theme.semantic)) {
    vars[`--tblr-${name}`] = fill;
    vars[`--tblr-${name}-rgb`] = hexToRgb(fill);
    vars[`--tblr-${name}-fg`] = fg;
  }
  const css = `:root, :root[data-bs-theme] { ${Object.entries(vars).map(([k, v]) => `${k}: ${v} !important;`).join(' ')} }\n${theme.extraCss ?? ''}\n${HIDE} { display: none !important; }
*, *::before, *::after { transition: none !important; animation: none !important; }`;   // no transitions: focus styles are read right after focus()
  const ctx = await browser.newContext({ viewport, colorScheme: theme.base });
  results[id] = [];
  for (const file of cfg.samplePages) {
    const page = await ctx.newPage();
    const name = file.replace('.html', '');
    try {
      const url = `https://preview.tabler.io/${file}?theme=${theme.base}`;
      try {
        await page.goto(url, { waitUntil: 'networkidle', timeout: 45000 });
      } catch {                              // one retry: the demo site occasionally times out
        await page.goto(url, { waitUntil: 'load', timeout: 60000 });
        await page.waitForTimeout(2500);
      }
      await page.addStyleTag({ content: css });
      await page.waitForTimeout(1200);
      const outDir = path.join(outRoot, 'captures', id);
      await mkdir(outDir, { recursive: true });
      await writeFile(path.join(outDir, 'README.md'), `# Theme sweep: ${theme.label}\n\nTabler template pages with the \`${id}\` variables applied (design/themes/themes.json). File names: \`<page>__<theme>__1366x768.png\`. Regenerate: \`npm run theme-check\` in tests/ui-visual. Overwritten on every run; not baselines.\n`);
      await page.screenshot({ path: path.join(outDir, `${name}__${id}__1366x768.png`) });
      const scan = await page.evaluate(scanContrast, { normalMin: cfg.thresholds.normalText, largeMin: cfg.thresholds.largeText, nonTextMin: cfg.thresholds.nonText });
      scan.demo = scan.failures.filter((f) => f.palette);          // Tabler demo palette: informational
      scan.failures = scan.failures.filter((f) => !f.palette);     // semantic colours: must be zero
      results[id].push({ page: name, ...scan });
      console.log(`${id.padEnd(20)} ${name.padEnd(14)} checked ${String(scan.checked).padStart(4)}  failures ${String(scan.failures.length).padStart(3)}   non-text ${String(scan.nonTextChecked).padStart(3)} checked, ${String(scan.nonText.length).padStart(3)} failing   (demo-palette only: ${scan.demo.length})`);
    } catch (error) {
      results[id].push({ page: name, checked: 0, failures: [], nonText: [], nonTextChecked: 0, error: error.message.split('\n')[0] });
      console.log(`${id.padEnd(20)} ${name.padEnd(14)} ERROR ${error.message.split('\n')[0]}`);
    } finally {
      await page.close().catch(() => {});
    }
  }
  await ctx.close().catch(() => {});
}
closing = true;                                  // our own close also fires 'disconnected'; that is not a crash
await browser.close().catch(() => {});

// Report
const lines = [
  '<!-- GENERATED by tests/ui-visual/scripts/theme-check.mjs. Do not edit; run `npm run theme-check`. -->',
  '# Theme Report',
  '',
  `Generated ${new Date().toISOString().slice(0, 10)}. Each theme in \`themes.json\` is applied to ${cfg.samplePages.length} real Tabler pages at 1366×768.`,
  `Every visible text element is measured against WCAG 2.1 AA (normal text ≥ ${cfg.thresholds.normalText}:1, large text ≥ ${cfg.thresholds.largeText}:1). Screenshots: \`captures/<theme>/\`.`,
  '',
  'Ad Astra uses **semantic colours only** (primary, secondary, success, warning, danger, info). Failures on Tabler\'s demo palette',
  '(`btn-yellow`, `text-red`, `bg-azure-lt` …) are counted separately and do not fail the check.',
  '',
  '| Theme | Pages OK | Text elements checked | Contrast failures (semantic) | Non-text checked | Non-text failures | Demo-palette only (not used) |',
  '|---|---|---|---|---|---|---|',
];
for (const id of themeIds) {
  const r = results[id];
  const okPages = r.filter((p) => !p.error && p.failures.length === 0 && p.nonText.length === 0).length;
  lines.push(`| \`${id}\` | ${okPages} / ${r.length} | ${r.reduce((a, p) => a + p.checked, 0)} | **${r.reduce((a, p) => a + p.failures.length, 0)}** | ${r.reduce((a, p) => a + p.nonTextChecked, 0)} | **${r.reduce((a, p) => a + p.nonText.length, 0)}** | ${r.reduce((a, p) => a + (p.demo?.length ?? 0), 0)} |`);
}
for (const id of themeIds) {
  const bad = results[id].filter((p) => p.error || p.failures.length || p.nonText.length);
  if (!bad.length) continue;
  lines.push('', `## ${id}: pages with failures`);
  for (const p of bad) {
    lines.push('', `### ${p.page} — ${p.error ? 'ERROR: ' + p.error : p.failures.length + ' text failing of ' + p.checked + '; ' + p.nonText.length + ' non-text failing of ' + p.nonTextChecked}`);
    if (p.nonText.length) {
      lines.push('', `Non-text (need ≥ ${cfg.thresholds.nonText}:1):`, '| Kind | Element | Ratio | Detail |', '|---|---|---|---|');
      for (const f of p.nonText.slice(0, 12)) lines.push(`| ${f.kind} | \`${f.el}\` | ${f.ratio} | ${f.detail.replace(/\|/g, '/')} |`);
      if (p.nonText.length > 12) lines.push(`| … | ${p.nonText.length - 12} more | | |`);
    }
    if (p.failures.length) {
      lines.push('| Element | Text | Ratio | Needs | Text colour | Background |', '|---|---|---|---|---|---|');
      for (const f of p.failures.slice(0, 12)) lines.push(`| \`${f.el}\` | ${f.text.replace(/\|/g, '/')} | ${f.ratio} | ${f.need} | ${f.fg} | ${f.bg} |`);
      if (p.failures.length > 12) lines.push(`| … | ${p.failures.length - 12} more | | | | |`);
    }
  }
}
await mkdir(outRoot, { recursive: true });
await writeFile(path.join(outRoot, 'THEME_REPORT.md'),lines.join('\n') + '\n');
const total = themeIds.reduce((a, id) => a + results[id].reduce((b, p) => b + p.failures.length + p.nonText.length, 0), 0);
const errored = themeIds.reduce((a, id) => a + results[id].filter((p) => p.error).length, 0);
console.log(`\nTotal contrast failures: ${total}. Pages that could not be checked: ${errored}. Browser crashed: ${crashed}. Report and captures: ${outRoot}${update ? '' : ' (temp folder; pass --update to refresh design/themes)'}`);
process.exitCode = total || errored || crashed ? 1 : 0;   // an unchecked page or a crash is NOT a pass
