// P04-UI-03: the account-management screen in the REAL window. Seeds a throwaway data folder with one administrator (tools/seed-account),
// starts AdAstra.exe, signs in like a person, opens Accounts from the sidebar and drives the screen: the list, create (and the
// one-time temporary password), a refused duplicate, the filters, reset password, deactivate and reactivate, edit, the "not yourself"
// protections and Escape, and finally the forced change of a temporary password (sign out, sign in with it, the dialog that cannot be closed, the new password). This is what proves the DI registration of AccountManagementViewModel (the container is not validated at build time).
//
// Build first:  dotnet build AdAstra.slnx        Run (from tests/ui-visual):  npm run app-accounts
import { chromium } from '@playwright/test';
import { spawn, execFileSync } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { ACCOUNT, seedAccount } from './lib/app-account.mjs';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..', '..');
const exe = path.join(root, 'src', 'AdAstra.Desktop', 'bin', 'Debug', 'net10.0-windows10.0.17763.0', 'AdAstra.exe');
const PORT = 9336;
if (!fs.existsSync(exe)) { console.error(`Build first: ${exe} not found`); process.exit(2); }
const outDir = path.join(os.tmpdir(), 'ad-astra-app-accounts');
fs.mkdirSync(outDir, { recursive: true });
const profile = fs.mkdtempSync(path.join(os.tmpdir(), 'adastra-wv2-'));
const dataFolder = fs.mkdtempSync(path.join(os.tmpdir(), 'adastra-data-'));
seedAccount(root, dataFolder);

const env = { ...process.env, ADASTRA_DATA_FOLDER: dataFolder, WEBVIEW2_USER_DATA_FOLDER: profile, WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS: `--remote-debugging-port=${PORT}` };
const app = spawn(exe, [], { env, stdio: 'ignore' });
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const results = [];
const check = (name, ok, detail) => { results.push({ name, ok }); console.log(`${ok ? 'PASS' : 'FAIL'}  ${name}${detail ? ' - ' + detail : ''}`); };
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

  await page.fill('#login-username', ACCOUNT.user);
  await page.fill('#login-password', ACCOUNT.password);
  await page.press('#login-password', 'Enter');
  await page.waitForSelector('.page-header .page-title', { timeout: 20000 });

  // ---- sidebar row and the list ----
  const row = page.locator('.navbar-vertical a.nav-link', { hasText: 'Accounts' });
  check('the Administrator sees the Accounts row in the sidebar', (await row.count()) === 1, `rows: ${(await page.locator('.navbar-vertical .nav-link-title').allInnerTexts()).join(', ')}`);
  await row.click();
  await page.waitForSelector('#accounts-table', { timeout: 10000 });
  const rows = () => page.locator('#accounts-table tbody tr');
  check('/accounts opens (DI resolved the view model) and the sidebar row is highlighted',
    (await page.locator('.navbar-vertical .nav-item.active .nav-link-title').innerText()) === 'Accounts' && (await page.locator('.page-title').innerText()) === 'Accounts');
  check('the list shows the one seeded administrator, marked "(you)", with the Administrator and Teacher roles and Active',
    (await rows().count()) === 1 && (await rows().first().innerText()).includes('(you)') && (await rows().first().innerText()).includes('Administrator') && (await rows().first().innerText()).includes('Teacher') && (await rows().first().innerText()).includes('Active'),
    (await rows().first().innerText()).replace(/\s+/g, ' '));
  check('the count says "1 account"', (await page.locator('#accounts-count').innerText()) === '1 account');
  check('the page does not scroll sideways at the window size', await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth + 1), await page.evaluate(() => `${document.documentElement.scrollWidth} vs ${document.documentElement.clientWidth}`));

  // ---- the "not yourself" protections ----
  await rows().first().locator('[aria-label="More actions"]').click();
  await page.waitForSelector('.dropdown-menu.show');
  const menuItems = await page.locator('.dropdown-menu.show .dropdown-item').allInnerTexts();
  check('your own row offers Reset password but not Deactivate', menuItems.some((t) => t.includes('Reset')) && !menuItems.some((t) => t.includes('Deactivate')), menuItems.join(' | '));
  await page.keyboard.press('Escape');
  await rows().first().locator('[data-action=edit]').click();
  await page.waitForSelector('#account-form');
  check('editing yourself locks the three role choices and says why', (await page.locator('input[name=account-role]:disabled').count()) === 3 && (await page.locator('.modal').innerText()).includes('Ask another administrator'));
  check('the username is read-only in Edit', await page.locator('#account-username').getAttribute('readonly') !== null);
  await page.keyboard.press('Escape');
  await sleep(300);
  check('Escape closes the dialog', (await page.locator('.modal').count()) === 0);

  // ---- create ----
  await page.click('#accounts-new');
  await page.waitForSelector('#account-form');
  check('New account has no password box, three roles, the temporary-password hint', (await page.locator('#account-form input[type=password]').count()) === 0 && (await page.locator('input[name=account-role]').count()) === 3 && (await page.locator('.modal').innerText()).includes('temporary password'));
  await page.click('#account-form-submit');
  await sleep(600);
  check('an empty form is refused inside the dialog', (await page.locator('#account-form-error').count()) === 1, (await page.locator('#account-form-error').allInnerTexts()).join(''));
  await page.fill('#account-name', 'Sample Teacher One');
  await page.fill('#account-username', 'teacher.one');
  await page.locator('input[name=account-role]').nth(1).check();   // Student, Teacher, Teacher and Administrator
  await page.press('#account-username', 'Enter');   // Enter submits the real <form>
  await page.waitForSelector('#account-temp-password', { timeout: 15000 });
  const temp = await page.inputValue('#account-temp-password');
  check('creating shows the temporary password once, in a read-only box', temp.length >= 12 && (await page.getAttribute('#account-temp-password', 'readonly')) !== null, `${temp.length} characters`);
  check('the password is nowhere in the visible text of the page', !(await page.evaluate(() => document.body.innerText)).includes(temp));
  await page.screenshot({ path: path.join(outDir, 'temporary-password.png') });
  await page.click('#account-temp-done');
  await sleep(300);
  check('Done closes it and the new account is in the list as "Must change password"', (await page.locator('.modal').count()) === 0 && (await rows().count()) === 2 && (await page.locator('tr:has-text("teacher.one")').innerText()).includes('Must change password'));
  check('after Done the password is gone from the whole page (DOM included)', !(await page.evaluate(() => document.documentElement.outerHTML)).includes(temp));

  // ---- a duplicate ----
  await page.click('#accounts-new');
  await page.waitForSelector('#account-form');
  await page.fill('#account-name', 'Someone Else');
  await page.fill('#account-username', 'TEACHER.ONE');
  await page.click('#account-form-submit');
  await page.waitForSelector('#account-form-error', { timeout: 10000 });
  check('a duplicate username (any letter case) is refused in the dialog, which stays open', (await page.locator('#account-form-error').innerText()).includes('already used') && (await rows().count()) === 2);
  await page.click('#account-form-cancel');

  // ---- filters ----
  await page.fill('#accounts-search', 'teacher.one');
  await page.waitForFunction(() => document.querySelector('#accounts-count')?.textContent === '1 account matches', null, { timeout: 8000 }).catch(() => {});
  check('searching narrows the list and the count says "matches"', (await rows().count()) === 1 && (await page.locator('#accounts-count').innerText()) === '1 account matches', await page.locator('#accounts-count').innerText());
  check('Clear filters appears while a filter is set', (await page.locator('#accounts-clear').count()) === 1);
  await page.click('#accounts-clear');
  await page.waitForFunction(() => document.querySelectorAll('#accounts-table tbody tr').length === 2, null, { timeout: 8000 }).catch(() => {});
  check('Clear filters brings both accounts back and the button goes away', (await rows().count()) === 2 && (await page.locator('#accounts-clear').count()) === 0);
  await page.selectOption('#accounts-role', 'Student');
  await page.waitForSelector('text=No accounts match', { timeout: 8000 }).catch(() => {});
  check('a filter with no result shows the empty state', (await page.locator('.empty-title').innerText().catch(() => '')) === 'No accounts match');
  await page.selectOption('#accounts-role', '');
  await page.waitForFunction(() => document.querySelectorAll('#accounts-table tbody tr').length === 2, null, { timeout: 8000 }).catch(() => {});

  // ---- reset ----
  const teacher = () => page.locator('tr:has-text("teacher.one")');
  await teacher().locator('[aria-label="More actions"]').click();
  await page.locator('.dropdown-item[data-action=reset]').click();
  await page.waitForSelector('#account-confirm-submit');
  check('Reset password asks first, names the person and explains', (await page.locator('.modal').innerText()).includes('Sample Teacher One') && (await page.locator('.modal').innerText()).includes('old password stops working'));
  await page.click('#account-confirm-submit');
  await page.waitForSelector('#account-temp-password', { timeout: 15000 });
  const temp2 = await page.inputValue('#account-temp-password');
  check('a reset shows a NEW temporary password', temp2.length >= 12 && temp2 !== temp);
  await page.click('#account-temp-done');
  await sleep(300);

  // ---- deactivate / reactivate ----
  await teacher().locator('[aria-label="More actions"]').click();
  await page.locator('.dropdown-item[data-action=deactivate]').click();
  await page.waitForSelector('#account-confirm-submit');
  check('Deactivate is a red confirm button', (await page.locator('#account-confirm-submit').getAttribute('class')).includes('btn-danger'));
  await page.click('#account-confirm-submit');
  await page.waitForSelector('#accounts-message', { timeout: 10000 });
  check('after Deactivate the row says Deactivated and a message confirms it', (await teacher().innerText()).includes('Deactivated') && (await page.locator('#accounts-message').innerText()).includes('was deactivated'));
  await teacher().locator('[aria-label="More actions"]').click();
  await page.waitForSelector('.dropdown-menu.show');
  const deact = await page.locator('.dropdown-menu.show .dropdown-item').allInnerTexts();
  check('a deactivated row offers Reactivate and no Reset password', deact.some((t) => t.includes('Reactivate')) && !deact.some((t) => t.includes('Reset')), deact.join(' | '));
  await page.locator('.dropdown-item[data-action=reactivate]').click();
  await page.waitForSelector('#account-confirm-submit');
  await page.click('#account-confirm-submit');
  await page.waitForFunction(() => document.querySelector('#accounts-message')?.textContent.includes('reactivated'), null, { timeout: 10000 }).catch(() => {});
  check('Reactivate brings it back (Must change password again, the reset set it)', (await teacher().innerText()).includes('Must change password'));

  // ---- edit ----
  await teacher().locator('[data-action=edit]').click();
  await page.waitForSelector('#account-form');
  await page.fill('#account-name', 'Sample Teacher Uno');
  await page.locator('input[name=account-role]').nth(2).check();
  await page.click('#account-form-submit');
  await page.waitForFunction(() => document.querySelector('#accounts-message')?.textContent.includes('was updated'), null, { timeout: 10000 }).catch(() => {});
  const edited = (await teacher().innerText()).replace(/\s+/g, ' ');
  check('Edit renames the person and changes the role (now Administrator + Teacher)', edited.includes('Sample Teacher Uno') && edited.includes('Administrator'), edited);
  await page.screenshot({ path: path.join(outDir, 'accounts-list.png') });

  // ---- the forced change of a temporary password (dialog change-password-dialog, cannot be closed) ----
  const signOut = async () => { await page.click('button[aria-label="Sign out"]'); await page.waitForSelector('#login-username', { timeout: 10000 }); };
  const signIn = async (user, password) => { await page.fill('#login-username', user); await page.fill('#login-password', password); await page.press('#login-password', 'Enter'); };
  const NEW_PASSWORD = 'Orbit-2026-Nova!';
  await signOut();
  await signIn('teacher.one', temp2);
  await page.waitForSelector('#change-password-new', { timeout: 20000 });
  check('signing in with the temporary password opens the forced dialog over the shell', (await page.locator('.modal-title').innerText()) === 'Choose a new password' && (await page.locator('.navbar-vertical').count()) === 1);
  check('the dialog has no close button and offers Sign out', (await page.locator('.modal .btn-close').count()) === 0 && (await page.locator('#change-password-signout').count()) === 1);
  await page.keyboard.press('Escape');
  await sleep(300);
  check('Escape does NOT close it', (await page.locator('#change-password-new').count()) === 1);
  const save = page.locator('#change-password-save');
  check('Save is disabled while the field is empty', await save.isDisabled());
  await page.fill('#change-password-new', 'orbit');
  check('typing a weak password keeps Save disabled and shows what is missing (5 so far)', (await save.isDisabled()) && (await page.locator('li[data-rule=TooShort]').innerText()).includes('5 so far') && (await page.locator('li[data-met=true]').count()) === 1, await page.locator('ul[aria-label="Password rules"]').innerText().then((t) => t.replace(/\s+/g, ' ')));
  await page.fill('#change-password-new', NEW_PASSWORD);
  await page.waitForFunction(() => !document.querySelector('#change-password-save').disabled, null, { timeout: 5000 }).catch(() => {});
  check('a password that meets every rule enables Save (all five rules ticked)', !(await save.isDisabled()) && (await page.locator('li[data-met=true]').count()) === 5);
  await page.fill('#change-password-confirm', 'Orbit-2026-Other!');
  await page.press('#change-password-confirm', 'Enter');   // Enter submits the real <form>
  await page.waitForFunction(() => document.body.innerText.includes('The two passwords are different'), null, { timeout: 5000 }).catch(() => {});
  check('a different confirmation is refused under the field and the dialog stays', (await page.locator('.invalid-feedback').innerText()).includes('different') && (await page.locator('#change-password-new').count()) === 1);
  await page.fill('#change-password-new', temp2);
  await page.fill('#change-password-confirm', temp2);
  await page.press('#change-password-confirm', 'Enter');
  await page.waitForSelector('#change-password-error', { timeout: 10000 }).catch(() => {});
  check('choosing the temporary password again is refused in an alert and the dialog stays', (await page.locator('#change-password-error').innerText().catch(() => '')).includes('different from the temporary one'), await page.locator('#change-password-error').innerText().catch(() => 'no alert'));
  check('the fields were emptied after the refusal (a password is not kept)', (await page.inputValue('#change-password-new')) === '' && (await page.inputValue('#change-password-confirm')) === '');
  await page.screenshot({ path: path.join(outDir, 'change-password-forced.png') });
  await page.fill('#change-password-new', NEW_PASSWORD);
  await page.fill('#change-password-confirm', NEW_PASSWORD);
  await page.press('#change-password-confirm', 'Enter');
  await page.waitForFunction(() => !document.querySelector('#change-password-new'), null, { timeout: 15000 }).catch(() => {});
  check('a good new password closes the dialog and the person stays signed in', (await page.locator('#change-password-new').count()) === 0 && (await page.locator('.navbar-vertical').count()) === 1);
  check('the new password is nowhere in the DOM', !(await page.evaluate(() => document.documentElement.outerHTML)).includes(NEW_PASSWORD));
  await signOut();
  await signIn('teacher.one', temp2);
  await page.waitForFunction(() => document.body.innerText.includes('Wrong username or password'), null, { timeout: 10000 }).catch(() => {});
  check('the old temporary password no longer signs in', (await page.locator('#login-username').count()) === 1 && (await page.innerText('body')).includes('Wrong username or password'));
  await signIn('teacher.one', NEW_PASSWORD);
  await page.waitForSelector('.navbar-vertical', { timeout: 20000 });
  check('the new password signs in and no dialog appears this time', (await page.locator('#change-password-new').count()) === 0);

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
if (failed) { console.error('APP ACCOUNTS FAILED:', failed.message); process.exit(1); }
console.log('APP ACCOUNTS OK');
