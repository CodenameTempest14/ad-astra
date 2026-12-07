// P04-UI-06 (F-ADM-03): the class-list import wizard in the REAL window. Seeds a throwaway data folder with one administrator
// (tools/seed-account), starts AdAstra.exe, signs in like a person, makes a school year, term, subject and section on Academic structure, then
// drives the whole import: the way in (Sections tab → Import class list), the refusals of step 1 (no section, no file, a file over 5 MB, an .xls),
// a CSV with good and bad rows (preview with the bad rows in red, Back keeps the choices), the import (one-time passwords), Done (the passwords
// are gone), the section's student count, and the same file again (nothing left to import). Files are made in memory: placeholder data only.
// This also proves the DI registration of ClassImportViewModel, IClassListFileReader and ClassListImportService.
// Not done here: Print (it opens the system print dialog, which would block the run).
//
// Build first:  dotnet build AdAstra.slnx        Run (from tests/ui-visual):  npm run app-import
import { chromium } from '@playwright/test';
import { spawn, execFileSync } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { ACCOUNT, seedAccount } from './lib/app-account.mjs';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..', '..');
const exe = path.join(root, 'src', 'AdAstra.Desktop', 'bin', 'Debug', 'net10.0-windows10.0.17763.0', 'AdAstra.exe');
const PORT = 9339;
if (!fs.existsSync(exe)) { console.error(`Build first: ${exe} not found`); process.exit(2); }
const outDir = path.join(os.tmpdir(), 'ad-astra-app-import');
fs.mkdirSync(outDir, { recursive: true });
const profile = fs.mkdtempSync(path.join(os.tmpdir(), 'adastra-wv2-'));
const dataFolder = fs.mkdtempSync(path.join(os.tmpdir(), 'adastra-data-'));
seedAccount(root, dataFolder);

const env = { ...process.env, ADASTRA_DATA_FOLDER: dataFolder, WEBVIEW2_USER_DATA_FOLDER: profile, WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS: `--remote-debugging-port=${PORT}` };
const app = spawn(exe, [], { env, stdio: 'ignore' });
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const results = [];
const check = (name, ok, detail) => { results.push({ name, ok }); console.log(`${ok ? 'PASS' : 'FAIL'}  ${name}${detail ? ' - ' + detail : ''}`); };
const LIST = 'Student number,Name\r\n2026001,Sample Student One\r\nbad number,Sample Bad Row\r\n2026002,Sample Student Two\r\n2026001,Sample Student One Again\r\n';
let failed = null;
try {
  let up = false;
  for (let i = 0; i < 60 && !up; i++) { try { up = (await fetch(`http://127.0.0.1:${PORT}/json/version`)).ok; } catch { await sleep(500); } }
  if (!up) throw new Error('the debug port never opened');
  const browser = await chromium.connectOverCDP(`http://127.0.0.1:${PORT}`);
  let page = null;
  for (let i = 0; i < 40 && !page; i++) {
    for (const p of browser.contexts().flatMap((c) => c.pages())) if (await p.$('#login-username').catch(() => null)) page = p;
    if (!page) await sleep(500);
  }
  if (!page) throw new Error('the sign-in page never rendered');
  const errors = [];
  page.on('pageerror', (e) => errors.push(String(e)));
  page.on('console', (m) => { if (m.type() === 'error') errors.push(m.text()); });

  const text = async (sel) => (await page.locator(sel).first().innerText()).replace(/\s+/g, ' ').trim();
  const dialogClosed = () => page.waitForSelector('.modal', { state: 'detached', timeout: 10000 });
  const submitForm = async () => { await page.click('#academic-form-submit'); await dialogClosed(); };
  const step = (name) => page.waitForSelector(`#import-wizard[data-step=${name}]`, { timeout: 10000 });
  const chooseFile = async (name, buffer, waitFor) => {
    await page.setInputFiles('#import-file', { name, mimeType: 'application/octet-stream', buffer });
    await page.waitForSelector(waitFor, { timeout: 15000 });
  };

  await page.fill('#login-username', ACCOUNT.user);
  await page.fill('#login-password', ACCOUNT.password);
  await page.press('#login-password', 'Enter');
  await page.waitForSelector('.page-header .page-title', { timeout: 20000 });

  // ---- a section to import into (Academic structure) ----
  await page.locator('.navbar-vertical a.nav-link', { hasText: 'Academic structure' }).click();
  await page.waitForSelector('#academic-new', { timeout: 10000 });
  await page.click('#academic-new');
  await page.fill('#academic-name', '2026-2027');
  await page.fill('#academic-starts', '2026-08-01');
  await page.fill('#academic-ends', '2027-05-31');
  await submitForm();
  await page.locator('[data-year] [data-action=new-term]').click();
  await page.waitForSelector('#academic-year');
  await page.fill('#academic-name', '1st Semester');
  await page.fill('#academic-starts', '2026-08-01');
  await page.fill('#academic-ends', '2026-12-20');
  await submitForm();
  await page.click('#academic-tabs a[data-tab=subjects]');
  await page.click('#academic-new');
  await page.fill('#academic-code', 'CS101');
  await page.fill('#academic-name', 'Introduction to Programming');
  await submitForm();
  await page.click('#academic-tabs a[data-tab=sections]');
  await page.click('#academic-new');
  await page.selectOption('#academic-term', { index: 1 });
  await page.selectOption('#academic-subject', { index: 1 });
  await page.fill('#academic-name', 'BSCS 1-A');
  await submitForm();
  await page.waitForSelector('tr[data-section]');

  // ---- the way in ----
  check('the Sections tab has an "Import class list" button', (await text('#academic-import')) === 'Import class list');
  await page.click('#academic-import');
  await step('choose');
  check('/import opens on step 1 (DI resolved the view model), with the right title and breadcrumb',
    (await text('.page-title')) === 'Import a class list' && (await page.locator('.breadcrumb-item').allInnerTexts()).join(' / ') === 'Administration / Import a class list' && (await text('.hr-text')).toUpperCase() === 'STEP 1 OF 3',
    await text('.breadcrumb'));
  check('no sidebar row is highlighted (the page has no row of its own)', (await page.locator('.navbar-vertical .nav-item.active').count()) === 0);
  const options = await page.locator('#import-section option').allInnerTexts();
  check('the section list offers the active term\'s section in words', options.length === 2 && options[1] === 'CS101 · BSCS 1-A (2026-2027 · 1st Semester)', options.join(' | '));
  await page.focus('#import-section');
  await page.keyboard.press('Tab');
  check('the hidden file input still takes keyboard focus (Tab from the section list)', await page.evaluate(() => document.activeElement?.id === 'import-file'));

  // ---- step 1 refusals ----
  await page.click('#import-next');
  await page.waitForSelector('#import-error');
  check('Next with nothing chosen asks for a section', (await text('#import-error')) === 'Choose a section.', await text('#import-error'));
  await page.selectOption('#import-section', { index: 1 });
  await page.click('#import-next');
  await page.waitForFunction(() => document.querySelector('#import-error')?.innerText.includes('file'), null, { timeout: 10000 });
  check('Next without a file asks for one', (await text('#import-error')) === 'Choose a class-list file.', await text('#import-error'));

  await chooseFile('everyone.csv', Buffer.alloc(5 * 1024 * 1024 + 10, 0x41), '#import-file-problem');
  check('a file over 5 MB gets the reader\'s own words, not a Blazor error', (await text('#import-file-problem')).startsWith('The file is too big. A class-list file can be at most 5 MB.'), await text('#import-file-problem'));
  check('the chosen file\'s name is shown next to the button', (await text('#import-file-name')) === 'everyone.csv');
  await chooseFile('old.xls', Buffer.from([0xd0, 0xcf, 0x11, 0xe0]), '#import-file-problem >> text=Save As');
  check('an .xls file is refused with a Save As fix', (await text('#import-file-problem')).includes('Save As'), await text('#import-file-problem'));

  // ---- a good file with bad rows ----
  await chooseFile('bscs-1a.csv', Buffer.from(LIST, 'utf8'), '#import-file-summary');
  check('a CSV is read at once and says how many students it holds', (await text('#import-file-summary')) === '4 students found in bscs-1a.csv.', await text('#import-file-summary'));
  check('the old file\'s problem is gone', (await page.locator('#import-file-problem').count()) === 0);
  await page.click('#import-next');
  await step('preview');
  const rows = page.locator('#import-preview tbody tr');
  check('step 2 lists every row of the file with its row number', (await rows.count()) === 4 && (await text('#import-preview tbody tr:nth-child(2) td:first-child')) === '3');
  check('the two bad rows are marked Skipped with their reasons in red',
    (await page.locator('#import-preview .text-danger').count()) === 2
      && (await text('#import-preview tbody tr:nth-child(2)')).includes('Not a valid student number')
      && (await text('#import-preview tbody tr:nth-child(4)')).includes('earlier row'),
    await text('#import-preview tbody'));
  check('the counts and the Import button say what will happen', (await text('#import-counts')) === '2 new accounts 0 to enrol 0 already in section 2 skipped' && (await text('#import-confirm')) === 'Import 2 students', await text('#import-counts'));
  await page.screenshot({ path: path.join(outDir, 'preview.png') });

  await page.click('#import-back');
  await step('choose');
  check('Back keeps the section and the file', (await page.inputValue('#import-section')) !== '' && (await text('#import-file-summary')) === '4 students found in bscs-1a.csv.');
  await page.click('#import-next');
  await step('preview');

  // ---- import, the one-time passwords, Done ----
  await page.click('#import-confirm');
  await step('done');
  const passwords = await page.locator('#import-passwords tbody tr td.font-monospace').allInnerTexts();
  check('step 3: the summary, and one temporary password per new account',
    (await text('#import-result')) === '2 accounts made, 2 students enrolled, 2 rows skipped.' && passwords.length === 2 && passwords.every((p) => p.length >= 8),
    await text('#import-result'));
  check('Print and Done are offered', (await page.locator('#import-print').count()) === 1 && (await page.locator('#import-done').count()) === 1);
  await page.screenshot({ path: path.join(outDir, 'done.png') });
  await page.click('#import-done');
  await step('choose');
  const body = await page.locator('body').innerText();
  check('Done goes back to step 1 and the passwords are no longer on the page', passwords.every((p) => !body.includes(p)) && (await page.inputValue('#import-section')) === '');

  // ---- what was saved ----
  await page.locator('.navbar-vertical a.nav-link', { hasText: 'Academic structure' }).click();
  await page.click('#academic-tabs a[data-tab=sections]');
  await page.waitForSelector('tr[data-section]');
  check('the section now has 2 students', (await text('tr[data-section] td:nth-child(5)')) === '2', await text('tr[data-section]'));

  // ---- the same file again ----
  await page.click('#academic-import');
  await step('choose');
  await page.selectOption('#import-section', { index: 1 });
  await chooseFile('bscs-1a.csv', Buffer.from(LIST, 'utf8'), '#import-file-summary');
  await page.click('#import-next');
  await step('preview');
  check('importing the same list again: the two students are already in the section and Import is disabled',
    (await page.locator('#import-preview .badge', { hasText: 'Already in section' }).count()) === 2 && (await page.locator('#import-confirm').isDisabled()),
    await text('#import-counts'));

  check('the page does not scroll sideways at the window size', await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth + 1));
  check('no page or console errors during the whole run', errors.length === 0, errors.slice(0, 3).join(' | '));
  console.log(`      screenshots: ${outDir}`);
  await browser.close();
  if (results.some((r) => !r.ok)) failed = new Error(results.filter((r) => !r.ok).map((r) => r.name).join('; '));
} catch (e) {
  failed = e;
} finally {
  try { execFileSync('taskkill', ['/PID', String(app.pid), '/T', '/F'], { stdio: 'ignore' }); } catch { /* already gone */ }
  await sleep(1500);
  for (const d of [profile, dataFolder]) { try { fs.rmSync(d, { recursive: true, force: true }); } catch { /* still locked: harmless temp folder */ } }
}
if (failed) { console.error('APP IMPORT FAILED:', failed.message); process.exit(1); }
console.log('APP IMPORT OK');
