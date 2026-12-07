// P04-UI-04: the backup & restore screen in the REAL window. Seeds a throwaway data folder with one administrator (tools/seed-account),
// starts AdAstra.exe, signs in like a person and drives the whole journey: the scheduled backup made at the first start (P04-F04, s59), the sidebar row, the empty list, Back up now (a real file appears),
// a change made AFTER the backup (a new account), a damaged file refused (the live data is untouched), the typed-word confirmation (locked
// until RESTORE is typed; Cancel and Escape do nothing), the real restore (signed out, the new account is gone, the old administrator still
// signs in, a "Safety copy" row appeared). This also proves the DI registration of BackupRestoreViewModel (the container is not validated at build time).
//
// Build first:  dotnet build AdAstra.slnx        Run (from tests/ui-visual):  npm run app-backup
import { chromium } from '@playwright/test';
import { spawn, execFileSync } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { ACCOUNT, seedAccount } from './lib/app-account.mjs';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..', '..');
const exe = path.join(root, 'src', 'AdAstra.Desktop', 'bin', 'Debug', 'net10.0-windows10.0.17763.0', 'AdAstra.exe');
const PORT = 9337;
if (!fs.existsSync(exe)) { console.error(`Build first: ${exe} not found`); process.exit(2); }
const outDir = path.join(os.tmpdir(), 'ad-astra-app-backup');
fs.mkdirSync(outDir, { recursive: true });
const profile = fs.mkdtempSync(path.join(os.tmpdir(), 'adastra-wv2-'));
const dataFolder = fs.mkdtempSync(path.join(os.tmpdir(), 'adastra-data-'));
const backupFolder = path.join(dataFolder, 'backups');
seedAccount(root, dataFolder);

const env = { ...process.env, ADASTRA_DATA_FOLDER: dataFolder, WEBVIEW2_USER_DATA_FOLDER: profile, WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS: `--remote-debugging-port=${PORT}` };
const app = spawn(exe, [], { env, stdio: 'ignore' });
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const results = [];
const check = (name, ok, detail) => { results.push({ name, ok }); console.log(`${ok ? 'PASS' : 'FAIL'}  ${name}${detail ? ' - ' + detail : ''}`); };
const filesOnDisk = () => (fs.existsSync(backupFolder) ? fs.readdirSync(backupFolder).filter((f) => f.endsWith('.db')) : []);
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

  const signIn = async () => {
    await page.fill('#login-username', ACCOUNT.user);
    await page.fill('#login-password', ACCOUNT.password);
    await page.press('#login-password', 'Enter');
    await page.waitForSelector('.page-header .page-title', { timeout: 20000 });
  };
  const openFromSidebar = async (label, waitFor) => {
    await page.locator('.navbar-vertical a.nav-link', { hasText: label }).click();
    await page.waitForSelector(waitFor, { timeout: 10000 });
  };
  await signIn();

  // ---- sidebar row and the empty list ----
  const rowLink = page.locator('.navbar-vertical a.nav-link', { hasText: 'Backup and restore' });
  check('the Administrator sees the Backup and restore row in the sidebar', (await rowLink.count()) === 1, (await page.locator('.navbar-vertical .nav-link-title').allInnerTexts()).join(', '));
  // P04-F04 (s59): a database that was never backed up gets its scheduled backup at start, off the start-up thread.
  for (let i = 0; i < 40 && !filesOnDisk().some((f) => f.endsWith('-scheduled.db')); i++) await sleep(250);
  const scheduled = filesOnDisk();
  check('the first start made one scheduled backup by itself (never backed up = due now)', scheduled.length === 1 && /^adastra-\d{8}T\d{6}Z-scheduled\.db$/.test(scheduled[0] ?? ''), scheduled.join(', '));
  await rowLink.click();
  await page.waitForSelector('#backup-create', { timeout: 10000 });
  check('/backup opens (DI resolved the view model) and the sidebar row is highlighted',
    (await page.locator('.navbar-vertical .nav-item.active .nav-link-title').innerText()) === 'Backup and restore' && (await page.locator('.page-title').innerText()) === 'Backup and restore');
  const scheduledRow = (await page.locator('#backups-table tbody tr').allInnerTexts()).map((t) => t.replace(/\s+/g, ' '));
  check('the scheduled backup is listed like any backup (kind "Backup")', scheduledRow.length === 1 && scheduledRow[0].includes(scheduled[0]) && scheduledRow[0].includes('Backup') && !scheduledRow[0].includes('Safety copy'), scheduledRow.join(' | '));
  // The rest of the journey counts files from an empty folder, as before s59: remove the scheduled one and reopen the page.
  fs.rmSync(path.join(backupFolder, scheduled[0]));
  await openFromSidebar('Accounts', '#accounts-new');
  await openFromSidebar('Backup and restore', '#backup-create');
  check('a fresh database has no backups: the empty state says so', (await page.locator('#backups-table').count()) === 0 && (await page.locator('.empty-title').innerText()) === 'No backups yet');
  check('the page does not scroll sideways at the window size', await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth + 1));

  // ---- Back up now ----
  await page.click('#backup-create');
  await page.waitForSelector('#backups-table', { timeout: 15000 });
  const firstFile = filesOnDisk()[0];
  check('Back up now writes a real file to the backup folder', filesOnDisk().length === 1 && /^adastra-\d{8}T\d{6}Z\.db$/.test(firstFile ?? ''), filesOnDisk().join(', '));
  check('the success note names the file and the list shows it as a "Backup"',
    (await page.locator('#backup-message').innerText()).includes(firstFile) && (await page.locator('#backups-table tbody tr').count()) === 1 && (await page.locator('#backups-table tbody tr').innerText()).includes('Backup'),
    (await page.locator('#backups-table tbody tr').innerText()).replace(/\s+/g, ' '));
  await page.screenshot({ path: path.join(outDir, 'backup-list.png') });

  // ---- a change AFTER the backup: a new account ----
  await openFromSidebar('Accounts', '#accounts-new');
  await page.click('#accounts-new');
  await page.waitForSelector('#account-form');
  await page.fill('#account-name', 'Added After Backup');
  await page.fill('#account-username', 'after.backup');
  await page.press('#account-username', 'Enter');
  await page.waitForSelector('#account-temp-done', { timeout: 15000 });
  await page.click('#account-temp-done');
  await sleep(300);
  check('a second account now exists (made after the backup)', (await page.locator('#accounts-table tbody tr').count()) === 2);

  // ---- a damaged file is refused and nothing changes ----
  fs.writeFileSync(path.join(backupFolder, 'adastra-20200101T000000Z.db'), 'this is not a database');
  await openFromSidebar('Backup and restore', '#backups-table');
  check('the list now has two files (the damaged one is listed: it is only a file name)', (await page.locator('#backups-table tbody tr').count()) === 2);
  await page.locator('tr[data-backup="adastra-20200101T000000Z.db"] [data-action=restore]').click();
  await page.waitForSelector('#restore-confirm');
  await page.fill('#restore-confirm', 'RESTORE');
  await page.click('#restore-submit');
  await page.waitForSelector('#restore-problem', { timeout: 15000 });
  const problem = (await page.locator('#restore-problem').innerText()).replace(/\s+/g, ' ');
  check('a damaged file is refused inside the dialog with what / why / fix, and the dialog stays open', problem.includes('cannot be restored') && (await page.locator('#restore-confirm').count()) === 1, problem);
  check('the person is still signed in and no safety copy was made', (await page.locator('.navbar-vertical').count()) === 1 && !filesOnDisk().some((f) => f.includes('before-restore')));
  await page.click('#restore-cancel');
  await sleep(300);
  check('Cancel closes the dialog and the refusal is gone from the page', (await page.locator('.modal').count()) === 0 && (await page.locator('#backup-problem').count()) === 0);
  fs.rmSync(path.join(backupFolder, 'adastra-20200101T000000Z.db'));

  // ---- the typed-word confirmation ----
  await openFromSidebar('Backup and restore', '#backups-table');
  await page.locator(`tr[data-backup="${firstFile}"] [data-action=restore]`).click();
  await page.waitForSelector('#restore-confirm');
  check('the dialog names the file and the red Restore button starts disabled',
    (await page.locator('.modal').innerText()).includes(firstFile) && (await page.locator('#restore-submit').isDisabled()));
  await page.fill('#restore-confirm', 'restor');
  check('a partial word keeps Restore disabled', await page.locator('#restore-submit').isDisabled());
  await page.keyboard.press('Escape');
  await sleep(300);
  check('Escape closes it and nothing was restored (the second account is still there)', (await page.locator('.modal').count()) === 0 && !filesOnDisk().some((f) => f.includes('before-restore')));
  await page.locator(`tr[data-backup="${firstFile}"] [data-action=restore]`).click();
  await page.waitForSelector('#restore-confirm');
  check('reopening does not remember the earlier word', (await page.inputValue('#restore-confirm')) === '' && (await page.locator('#restore-submit').isDisabled()));
  await page.fill('#restore-confirm', ' restore ');
  await page.waitForFunction(() => !document.querySelector('#restore-submit').disabled, null, { timeout: 5000 }).catch(() => {});
  check('the word is accepted in any letter case, spaces ignored', !(await page.locator('#restore-submit').isDisabled()));
  await page.screenshot({ path: path.join(outDir, 'restore-confirm.png') });

  // ---- the real restore ----
  await page.click('#restore-submit');
  await page.waitForSelector('#login-username', { timeout: 30000 });
  check('after the restore the person is signed out (the sign-in page is shown)', (await page.locator('.navbar-vertical').count()) === 0);
  check('the previous data was kept as a safety copy file', filesOnDisk().some((f) => f.endsWith('-before-restore.db')), filesOnDisk().join(', '));
  await signIn();
  await openFromSidebar('Accounts', '#accounts-table');
  check('the old administrator still signs in, and the account made after the backup is GONE',
    (await page.locator('#accounts-table tbody tr').count()) === 1 && !(await page.locator('#accounts-table').innerText()).includes('after.backup'));
  await openFromSidebar('Backup and restore', '#backups-table');
  const afterRows = (await page.locator('#backups-table tbody tr').allInnerTexts()).map((t) => t.replace(/\s+/g, ' '));
  check('the list now shows the backup and the Safety copy', afterRows.length === 2 && afterRows.some((t) => t.includes('Safety copy')) && afterRows.some((t) => t.includes(firstFile)), afterRows.join(' | '));
  await page.screenshot({ path: path.join(outDir, 'after-restore.png') });

  // ---- the safety copy can undo the restore ----
  const safety = filesOnDisk().find((f) => f.endsWith('-before-restore.db'));
  await page.locator(`tr[data-backup="${safety}"] [data-action=restore]`).click();
  await page.waitForSelector('#restore-confirm');
  await page.fill('#restore-confirm', 'RESTORE');
  await page.click('#restore-submit');
  await page.waitForSelector('#login-username', { timeout: 30000 });
  await signIn();
  await openFromSidebar('Accounts', '#accounts-table');
  check('restoring the safety copy brings the account back (a restore can be undone)', (await page.locator('#accounts-table tbody tr').count()) === 2 && (await page.locator('#accounts-table').innerText()).includes('after.backup'));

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
if (failed) { console.error('APP BACKUP FAILED:', failed.message); process.exit(1); }
console.log('APP BACKUP OK');
