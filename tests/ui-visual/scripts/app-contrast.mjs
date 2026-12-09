// P02-14: the contrast scanner (shared with theme-check) run against Ad Astra's OWN pages in the real app over CDP.
// For every theme in themes.json, at 1366x768, it visits each route and state below and measures text (WCAG 1.4.3)
// and non-text parts (WCAG 1.4.11). Unlike theme-check there is NO exemption for Tabler demo colours: every failure counts.
//
// Build first: dotnet build AdAstra.slnx      Run (from tests/ui-visual): npm run app-contrast [-- --inject-fault]
//   --inject-fault  proves the scanner can fail: makes one element's text nearly the same colour as its background
//                   and expects the run to report it (exit 0 only if the fault IS found; the real scan is skipped).
// Exit code: 0 only if every state was checked and nothing failed.
import { chromium } from '@playwright/test';
import { spawn, execFileSync } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { scanContrast } from './contrast-scan.mjs';
import { seedAccount, signInIfAsked } from './lib/app-account.mjs';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..', '..');
const exe = path.join(root, 'src', 'AdAstra.Desktop', 'bin', 'Debug', 'net10.0-windows10.0.17763.0', 'AdAstra.exe');
const cfg = JSON.parse(fs.readFileSync(path.join(root, 'design', 'themes', 'themes.json'), 'utf8'));
const FAULT = process.argv.includes('--inject-fault');
const PORT = 9333;
const TOGGLE = 'header.navbar button[aria-label="Theme"]';
if (!fs.existsSync(exe)) { console.error(`Build first: ${exe} not found`); process.exit(2); }
const profile = fs.mkdtempSync(path.join(os.tmpdir(), 'adastra-wv2-'));
const dataFolder = fs.mkdtempSync(path.join(os.tmpdir(), 'adastra-data-'));
seedAccount(root, dataFolder);   // the start-up gate opens /login; sign in with a seeded placeholder account
const env = { ...process.env, ADASTRA_DATA_FOLDER: dataFolder, WEBVIEW2_USER_DATA_FOLDER: profile };
delete env.WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS;
const app = spawn(exe, ['--visual-test'], { env, stdio: 'ignore' });   // the app itself opens the debug port in visual-test mode
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

let browser, exitCode = 1;
try {
  for (let i = 0, up = false; i < 60 && !up; i++) { try { up = (await fetch(`http://127.0.0.1:${PORT}/json/version`)).ok; } catch { await sleep(500); } if (i === 59 && !up) throw new Error('debug port never opened'); }
  browser = await chromium.connectOverCDP(`http://127.0.0.1:${PORT}`);
  let page;
  for (let i = 0; i < 40 && !page; i++) {
    for (const p of browser.contexts().flatMap((c) => c.pages())) if (await p.$('.page-header .page-title').catch(() => null) || await signInIfAsked(p).catch(() => false)) page = p;
    if (!page) await sleep(500);
  }
  if (!page) throw new Error('the shell never rendered');
  const size = await page.evaluate(() => ({ w: innerWidth, h: innerHeight }));
  console.log(`window content area ${size.w}x${size.h} (target 1366x768)`);

  const nav = async (route, ready) => {
    await page.evaluate((r) => window.Blazor.navigateTo(r), route);
    await page.waitForSelector(ready, { timeout: 10000 });
    await sleep(300);   // Blazor re-renders after the round trip
  };
  const openMenu = async () => { if (!(await page.locator('header.navbar [data-theme-id]').count())) await page.click(TOGGLE); await page.waitForSelector('header.navbar [data-theme-id]'); };
  const gone = (sel) => page.waitForSelector(sel, { state: 'detached', timeout: 3000 }).catch(() => {});
  // Each state: route, a selector proving it is drawn, an optional step that puts the page in the state, an optional cleanup.
  const states = [
    { name: 'Dashboard', route: '/', ready: '.page-header .page-title' },
    { name: 'Assessments', route: '/assessments', ready: '.page-header .page-title' },
    { name: 'Question bank', route: '/question-bank', ready: '.page-header .page-title' },
    { name: 'Gradebook', route: '/gradebook', ready: '.page-header .page-title' },
    { name: 'Clarifications', route: '/clarifications', ready: '.page-header .page-title' },
    { name: 'Toolchains', route: '/toolchains', ready: '#toolchains-check' },
    { name: 'Not found', route: '/no-such-page', ready: '.empty-title' },
    // The sign-in and first-run screens are not reachable while signed in (the start-up gate), so their specimens are scanned (P04-UI-02/02b).
    { name: 'Sign in (error + hint)', route: '/visual/shared-login/locked', ready: '[data-pass-ready]' },
    { name: 'First run (all rules ticked)', route: '/visual/shared-login/first-run', ready: '[data-pass-ready]' },
    { name: 'First run (message)', route: '/visual/shared-login/first-run-error', ready: '[data-pass-ready]' },
    // Backup and restore (P04-UI-04): the history card, and the destructive dialog with a refusal inside it.
    { name: 'Backup and restore (history)', route: '/visual/teacher-backup-restore/default', ready: '[data-pass-ready]' },
    { name: 'Backup and restore (restore dialog + refusal)', route: '/visual/teacher-backup-restore/restore-refused', ready: '[data-pass-ready]' },
    // Accounts list (P04-UI-03): role and status badges (s51: found failing in s50, now scanned).
    { name: 'Accounts (list with every badge)', route: '/visual/teacher-account-management/default', ready: '[data-pass-ready]' },
    { name: 'Academic structure (terms with Active and Archived badges)', route: '/visual/admin-academic-structure/default', ready: '[data-pass-ready]' },
    { name: 'Academic structure (sections, Archived term badge)', route: '/visual/admin-academic-structure/sections', ready: '[data-pass-ready]' },
    { name: 'Academic structure (people dialog, read-only, Deactivated badge)', route: '/visual/admin-academic-structure/people-readonly', ready: '[data-pass-ready]' },
    { name: 'Academic structure (form dialog with a refusal)', route: '/visual/admin-academic-structure/year-form', ready: '[data-pass-ready]' },
    { name: 'Teacher dashboard (Open now / Upcoming badges, small secondary text)', route: '/visual/teacher-dashboard/default', ready: '[data-pass-ready]' },
    { name: 'Teacher dashboard (empty states)', route: '/visual/teacher-dashboard/empty', ready: '[data-pass-ready]' },
    { name: 'Teacher dashboard (student placeholder, s87)', route: '/visual/teacher-dashboard/student', ready: '[data-pass-ready]' },
    { name: 'Assessment list (Draft / Published / Closed badges, small secondary text, Open links)', route: '/visual/teacher-assessment-list/default', ready: '[data-pass-ready]' },
    { name: 'Assessment list (empty state)', route: '/visual/teacher-assessment-list/empty', ready: '[data-pass-ready]' },
    { name: 'Assessment list (filtered: Clear filters link)', route: '/visual/teacher-assessment-list/filtered', ready: '[data-pass-ready]' },
    { name: 'Assessment list (delete dialog)', route: '/visual/teacher-assessment-list/delete', ready: '[data-pass-ready]' },
    { name: 'Assessment editor (new: Save the draft first)', route: '/visual/teacher-assessment-editor/new', ready: '[data-pass-ready]' },
    { name: 'Assessment editor (draft: Not ready badge, points boxes, remove buttons)', route: '/visual/teacher-assessment-editor/default', ready: '[data-pass-ready]' },
    { name: 'Assessment editor (invalid: field messages, marked tabs)', route: '/visual/teacher-assessment-editor/invalid', ready: '[data-pass-ready]' },
    { name: 'Assessment editor (Submission rules tab with a refused penalty)', route: '/visual/teacher-assessment-editor/rules', ready: '[data-pass-ready]' },
    { name: 'Assessment editor (publish dialog: crosses and checks)', route: '/visual/teacher-assessment-editor/publish', ready: '[data-pass-ready]' },
    { name: 'Assessment editor (read-only: disabled fields, info note)', route: '/visual/teacher-assessment-editor/published', ready: '[data-pass-ready]' },
    { name: 'Assessment editor (Classes and schedule: hint, check boxes, date-time fields, Save schedule)', route: '/visual/teacher-assessment-editor/schedule', ready: '[data-pass-ready]' },
    { name: 'Assessment editor (Classes and schedule refused: message under Closes, marked tab)', route: '/visual/teacher-assessment-editor/schedule-invalid', ready: '[data-pass-ready]' },
    { name: 'Assessment editor (Accommodations: hint, student picker, No longer in class badge, locked row, Save accommodations)', route: '/visual/teacher-assessment-editor/accommodations', ready: '[data-pass-ready]' },
    { name: 'Assessment editor (Accommodations refused: message under Own closing, marked tab)', route: '/visual/teacher-assessment-editor/accommodations-invalid', ready: '[data-pass-ready]' },
    { name: 'Question editor (new: empty form, No tests badge)', route: '/visual/teacher-question-editor/new', ready: '[data-pass-ready]' },
    { name: 'Question editor (details: Not checked badge, share switch, segmented controls)', route: '/visual/teacher-question-editor/default', ready: '[data-pass-ready]' },
    { name: 'Question editor (invalid: field message, marked tab)', route: '/visual/teacher-question-editor/invalid', ready: '[data-pass-ready]' },
    { name: 'Question editor (statement: Markdown box and counter)', route: '/visual/teacher-question-editor/statement', ready: '[data-pass-ready]' },
    { name: 'Question editor (preview: rendered statement)', route: '/visual/teacher-question-editor/preview', ready: '[data-pass-ready]' },
    { name: 'Question editor (code: language, Teacher only badge, Monaco)', route: '/visual/teacher-question-editor/code', ready: '[data-pass-ready]' },
    { name: 'Question editor (tests: check result, Visible / Hidden badges, Edit buttons)', route: '/visual/teacher-question-editor/tests', ready: '[data-pass-ready]' },
    { name: 'Question editor (test dialog: comparison radios, tolerances)', route: '/visual/teacher-question-editor/test-dialog', ready: '[data-pass-ready]' },
    { name: 'Assessment preview (default: banner, top bar, statement, Monaco, test samples, hidden count)', route: '/visual/teacher-assessment-preview/default', ready: '[data-pass-ready]' },
    { name: 'Assessment preview (last: cut title, list in the statement, Next off)', route: '/visual/teacher-assessment-preview/last', ready: '[data-pass-ready]' },
    { name: 'Assessment preview (empty: no questions)', route: '/visual/teacher-assessment-preview/empty', ready: '[data-pass-ready]' },
    { name: 'Question bank (default: filter column, seven cards, every readiness badge)', route: '/visual/teacher-question-bank/default', ready: '[data-pass-ready]' },
    { name: 'Question bank (empty: no questions)', route: '/visual/teacher-question-bank/empty', ready: '[data-pass-ready]' },
    { name: 'Question bank (filtered: scope, radio and check box chosen, Clear filters)', route: '/visual/teacher-question-bank/filtered', ready: '[data-pass-ready]' },
    { name: 'Question bank (delete dialog)', route: '/visual/teacher-question-bank/delete', ready: '[data-pass-ready]' },
    { name: 'Class-list import (file refused)', route: '/visual/admin-class-import/file-problem', ready: '[data-pass-ready]' },
    { name: 'Class-list import (preview: badges, error rows in red)', route: '/visual/admin-class-import/preview', ready: '[data-pass-ready]' },
    { name: 'Class-list import (done: success note, passwords)', route: '/visual/admin-class-import/done', ready: '[data-pass-ready]' },
    { name: 'System settings (saved values, success note)', route: '/visual/admin-system-settings/saved', ready: '[data-pass-ready]' },
    { name: 'System settings (errors beside the fields)', route: '/visual/admin-system-settings/errors', ready: '[data-pass-ready]' },
    { name: 'System settings (assessment defaults, P05-F12)', route: '/visual/admin-system-settings/defaults', ready: '[data-pass-ready]' },
    { name: 'System settings (assessment defaults refused beside the fields)', route: '/visual/admin-system-settings/defaults-errors', ready: '[data-pass-ready]' },
    { name: 'Components', route: '/dev/components', ready: '#dev-toast-error' },
    { name: 'Components + toasts', route: '/dev/components', ready: '#dev-toast-error',
      before: async () => { for (const id of ['error', 'success', 'info']) await page.click(`#dev-toast-${id}`); await page.waitForSelector('.toast-container .toast'); await sleep(300); },
      after: async () => { while (await page.locator('.toast-container .btn-close').count()) { await page.locator('.toast-container .btn-close').first().click(); await sleep(150); } } },
    { name: 'Components + modal', route: '/dev/components', ready: '#dev-toast-error',
      before: async () => { await page.click('#dev-modal-open'); await page.waitForSelector('.modal[role=dialog]'); await sleep(300); },
      after: async () => { await page.click('#dev-modal-ok'); await gone('.modal[role=dialog]'); } },
    { name: 'Theme menu open', route: '/', ready: '.page-header .page-title',
      before: async () => { await openMenu(); await sleep(300); },
      after: async () => { await page.keyboard.press('Escape'); await sleep(200); if (await page.locator('header.navbar [data-theme-id]').count()) { await page.mouse.click(683, 600); await sleep(200); } } },
  ];

  const all = [];
  for (const [themeId, t] of Object.entries(cfg.themes)) {
    // choose the theme the way a person does: top-bar switcher (opens the menu, picks the row)
    await openMenu();
    await page.click(`header.navbar [data-theme-id="${themeId}"]`);
    await page.waitForFunction((want) => document.documentElement.getAttribute('data-theme') === want, themeId, { timeout: 5000 });
    await sleep(300);
    for (const s of states) {
      await nav(s.route, s.ready);
      if (s.before) await s.before();
      if (FAULT && s.name === 'Dashboard') await page.evaluate(() => {   // deliberately unreadable text, to prove the scanner can fail
        const el = document.querySelector('.page-header .page-title');
        el.style.color = getComputedStyle(el.closest('.page-header') ?? document.body).backgroundColor === 'rgba(0, 0, 0, 0)' ? getComputedStyle(document.body).backgroundColor : getComputedStyle(el.closest('.page-header')).backgroundColor;
      });
      const scan = await page.evaluate(scanContrast, { normalMin: cfg.thresholds.normalText, largeMin: cfg.thresholds.largeText, nonTextMin: cfg.thresholds.nonText });
      if (s.after) await s.after();
      const bad = scan.failures.length + scan.nonText.length;
      all.push({ themeId, state: s.name, bad, scan });
      console.log(`${themeId.padEnd(20)} ${s.name.padEnd(20)} text ${String(scan.checked).padStart(3)} checked, ${scan.failures.length} failing; non-text ${String(scan.nonTextChecked).padStart(3)} checked, ${scan.nonText.length} failing`);
    }
  }

  const total = all.reduce((a, r) => a + r.bad, 0);
  for (const r of all.filter((x) => x.bad)) {
    console.log(`\n== ${r.themeId} / ${r.state}`);
    for (const f of r.scan.failures) console.log(`  text   ${f.ratio}<${f.need}  ${f.el}  "${f.text}"  fg ${f.fg} on ${f.bg}`);
    for (const f of r.scan.nonText) console.log(`  ${f.kind.padEnd(7)}${f.ratio}<${f.need}  ${f.el}  ${f.detail}`);
  }
  console.log(`\n${all.length} theme x state combinations checked. Total failures: ${total}.`);
  if (FAULT) { console.log(total > 0 ? 'FAULT INJECTION: the scanner reported the broken colour, as it must.' : 'FAULT INJECTION FAILED: the scanner did not notice unreadable text.'); exitCode = total > 0 ? 0 : 1; }
  else exitCode = total === 0 ? 0 : 1;
} catch (e) {
  console.error('ERROR: ' + e.message);
} finally {
  await browser?.close().catch(() => {});
  try { execFileSync('taskkill', ['/PID', String(app.pid), '/T', '/F'], { stdio: 'ignore' }); } catch { /* already gone */ }
  process.exitCode = exitCode;
}
