// P04-UI-07: the System settings screen in the REAL window. Seeds a throwaway data folder with one administrator (tools/seed-account),
// starts AdAstra.exe, signs in like a person and drives the page: the sidebar row, the saved values, Save disabled until something changes,
// a length of 7 refused beside its field (nothing saved), a 101-character name refused, a good save ("Settings saved."), the values kept after
// leaving the page and coming back, and Discard; P05-F12 (s85): the Assessment defaults group (built-in values, a refused default brings its
// group back, a good save) and a new Exam assessment offered the saved defaults in the editor. This also proves the DI registration of SystemSettingsService and SystemSettingsViewModel
// (the container is not validated at build time).
//
// Build first:  dotnet build AdAstra.slnx        Run (from tests/ui-visual):  npm run app-settings
import { chromium } from '@playwright/test';
import { spawn, execFileSync } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { ACCOUNT, seedAccount } from './lib/app-account.mjs';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..', '..');
const exe = path.join(root, 'src', 'AdAstra.Desktop', 'bin', 'Debug', 'net10.0-windows10.0.17763.0', 'AdAstra.exe');
const PORT = 9338;
if (!fs.existsSync(exe)) { console.error(`Build first: ${exe} not found`); process.exit(2); }
const outDir = path.join(os.tmpdir(), 'ad-astra-app-settings');
fs.mkdirSync(outDir, { recursive: true });
const profile = fs.mkdtempSync(path.join(os.tmpdir(), 'adastra-wv2-'));
const dataFolder = fs.mkdtempSync(path.join(os.tmpdir(), 'adastra-data-'));
seedAccount(root, dataFolder);
const HOST_PORT = 47811;   // not the default 47443, so a copy of the app already open on this PC does not make the host's port busy
fs.writeFileSync(path.join(dataFolder, 'settings.json'), JSON.stringify({ HostPort: HOST_PORT }));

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

  const openSettings = async () => {
    await page.locator('.navbar-vertical a.nav-link', { hasText: 'Settings' }).click();
    await page.waitForSelector('#settings-form', { timeout: 10000 });
  };
  const saveDisabled = () => page.locator('#settings-save').isDisabled();

  const row = page.locator('.navbar-vertical a.nav-link', { hasText: 'Settings' });
  check('the Administrator sees the Settings row in the sidebar', (await row.count()) === 1, (await page.locator('.navbar-vertical .nav-link-title').allInnerTexts()).join(', '));
  await openSettings();
  check('/settings opens (DI resolved the service and the view model) and the row is highlighted',
    (await page.locator('.navbar-vertical .nav-item.active .nav-link-title').innerText()) === 'Settings' && (await page.locator('.page-title').innerText()) === 'System settings');
  check('a fresh database shows an empty name and the lowest length, 8',
    (await page.inputValue('#settings-school-name')) === '' && (await page.inputValue('#settings-minimum-length')) === '8');
  check('Save and Discard are disabled while nothing has changed', (await saveDisabled()) && (await page.locator('#settings-discard').isDisabled()));
  check('the page does not scroll sideways at the window size', await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth + 1));

  // ---- a refusal beside the field ----
  await page.fill('#settings-school-name', 'Sample High School');
  await page.fill('#settings-minimum-length', '7');
  check('typing enables Save', !(await saveDisabled()));
  await page.click('#settings-save');
  await page.waitForSelector('#settings-minimum-length.is-invalid', { timeout: 10000 });
  check('a length of 7 is explained beside its field and nothing is saved',
    (await page.locator('#settings-minimum-length ~ .invalid-feedback').innerText()) === 'The shortest allowed is 8 characters.' && (await page.locator('#settings-message').count()) === 0);
  await page.fill('#settings-minimum-length', 'abc');
  await page.click('#settings-save');
  await page.waitForFunction(() => document.querySelector('#settings-minimum-length ~ .invalid-feedback')?.textContent === 'Enter a whole number from 8 to 64.', null, { timeout: 10000 });
  check('text that is not a number is explained in words', true);
  await page.fill('#settings-school-name', 'A'.repeat(101));
  await page.fill('#settings-minimum-length', '12');
  await page.click('#settings-save');
  await page.waitForSelector('#settings-school-name.is-invalid', { timeout: 10000 });
  check('a 101-character name is refused beside its field', (await page.locator('#settings-school-name ~ .invalid-feedback').innerText()) === 'Use 100 characters or fewer.');
  await page.screenshot({ path: path.join(outDir, 'settings-errors.png') });

  // ---- a good save, kept after leaving the page ----
  await page.fill('#settings-school-name', 'Sample High School');
  await page.click('#settings-save');
  await page.waitForSelector('#settings-message', { timeout: 10000 });
  check('a good save says "Settings saved." and disables Save again', (await page.locator('#settings-message').innerText()).includes('Settings saved.') && (await saveDisabled()));
  await page.screenshot({ path: path.join(outDir, 'settings-saved.png') });
  await page.locator('.navbar-vertical a.nav-link', { hasText: 'Accounts' }).click();
  // Wait for the Accounts page itself: the Settings page has a .page-title too, so waiting for any title raced the navigation (s85).
  await page.waitForFunction(() => document.querySelector('.page-header .page-title')?.textContent.trim() !== 'System settings' && !document.querySelector('#settings-form'), null, { timeout: 10000 });
  await openSettings();
  check('the saved values are still there after leaving the page and coming back',
    (await page.inputValue('#settings-school-name')) === 'Sample High School' && (await page.inputValue('#settings-minimum-length')) === '12');

  // ---- Discard ----
  await page.fill('#settings-minimum-length', '20');
  await page.waitForFunction(() => !document.querySelector('#settings-discard').disabled, null, { timeout: 10000 });
  await page.click('#settings-discard');
  await page.waitForFunction(() => document.querySelector('#settings-minimum-length').value === '12', null, { timeout: 10000 }).catch(() => {});
  check('Discard puts the saved values back', (await page.inputValue('#settings-minimum-length')) === '12' && (await saveDisabled()), `value now ${await page.inputValue('#settings-minimum-length')}`);

  // ---- P05-F12: Assessment defaults (s85) ----
  await page.click('#settings-group-defaults');
  await page.waitForSelector('#settings-defaults', { timeout: 10000 });
  check('the Assessment defaults group shows the built-in values (Exam: 3, 0, After it closes) and hides the School card',
    (await page.inputValue('#settings-exam-submissions')) === '3' && (await page.inputValue('#settings-exam-penalty')) === '0'
      && (await page.inputValue('#settings-exam-feedback')) === 'AfterClose' && (await page.inputValue('#settings-practice-submissions')) === ''
      && (await page.locator('#settings-school-name').count()) === 0);
  await page.fill('#settings-exam-submissions', '0');
  await page.click('#settings-group-general');
  await page.waitForSelector('#settings-school-name', { timeout: 10000 });
  await page.click('#settings-save');
  await page.waitForSelector('#settings-exam-submissions.is-invalid', { timeout: 10000 });
  check('a refused default brings its group back with the message beside the field',
    (await page.locator('#settings-exam-submissions ~ .invalid-feedback').innerText()).startsWith('Allow a whole number from 1 to 100')
      && (await page.locator('#settings-group-defaults.active').count()) === 1);
  await page.fill('#settings-exam-submissions', '5');
  await page.fill('#settings-exam-penalty', '10');
  await page.selectOption('#settings-exam-feedback', 'Never');
  await page.click('#settings-save');
  await page.waitForSelector('#settings-message', { timeout: 10000 });
  check('good defaults are saved ("Settings saved.")', (await page.locator('#settings-message').innerText()).includes('Settings saved.') && (await saveDisabled()));
  await page.screenshot({ path: path.join(outDir, 'settings-defaults-saved.png') });

  // P06-UI-03 (s111): the Classroom network group, read from the REAL running host: this PC's port and connection code, the firewall answer,
  // the lab PC count, and no Save bar on a read-only group.
  await page.click('#settings-group-network');
  await page.waitForSelector('#settings-firewall-status .badge', { timeout: 15000 });
  const portText = (await page.locator('#settings-network-port .datagrid-content').innerText()).trim();
  check(`Classroom network: the port is the one the host listens on (${HOST_PORT})`, portText === String(HOST_PORT), portText);
  const codeText = (await page.locator('#settings-network-code code').innerText()).trim();
  check('Classroom network: the connection code is shown as four groups of four', /^[0-9A-Z]{4}(-[0-9A-Z]{4}){3}$/.test(codeText), codeText);
  const labsText = (await page.locator('#settings-network-labs .datagrid-content').innerText()).trim();
  check('Classroom network: no lab PC is signed in yet ("0")', labsText === '0', labsText);
  const addressText = (await page.locator('#settings-network-address .datagrid-content').innerText()).trim();
  check('Classroom network: an address is listed or the note says to join the network', /^\d+\.\d+\.\d+\.\d+/.test(addressText) || addressText.startsWith('No network address was found'), addressText);
  const fw = (await page.locator('#settings-firewall-status .badge').innerText()).trim();
  check('Classroom network: the firewall check gave one of its answers', ['Open', 'Not set up', 'Wrong port', 'Turned off', 'Not checked'].includes(fw), fw);
  check('Classroom network: a read-only group has no Save or Discard', (await page.locator('#settings-save').count()) === 0 && (await page.locator('#settings-discard').count()) === 0);
  check('Classroom network: the "Settings saved." note of the earlier save is not shown on a group that saves nothing', (await page.locator('#settings-message').count()) === 0);
  await page.evaluate(() => { document.querySelector('#settings-firewall-status .badge').dataset.old = '1'; });   // marks the answer on screen: a new badge element proves the page read again
  await page.click('#settings-firewall-check');
  await page.waitForFunction(() => { const b = document.querySelector('#settings-firewall-status .badge'); return !!b && !b.dataset.old; }, null, { timeout: 15000 });
  check('Classroom network: "Check again" reads the firewall again and shows an answer', ['Open', 'Not set up', 'Wrong port', 'Turned off', 'Not checked'].includes((await page.locator('#settings-firewall-status .badge').innerText()).trim()));
  await page.screenshot({ path: path.join(outDir, 'settings-network.png') });

  // The teacher side: a new assessment in Exam mode is offered the saved defaults (the seeded administrator also teaches).
  await page.locator('.navbar-vertical a.nav-link', { hasText: 'Assessments' }).click();
  await page.waitForSelector('#assessments-new-empty', { timeout: 10000 });
  await page.click('#assessments-new-empty');
  await page.waitForSelector('#editor-title', { timeout: 10000 });
  await page.click('#editor-mode [data-value="Exam"]');
  await page.click('#editor-form [data-tab="rules"]');
  await page.waitForSelector('#editor-max-submissions', { timeout: 10000 });
  const offered = [await page.inputValue('#editor-max-submissions'), await page.inputValue('#editor-penalty'),
    await page.locator('#editor-feedback .nav-link.active').getAttribute('data-value')].join('/');
  check('the assessment editor offers the saved Exam defaults (5 / 10.0 / Never)', offered === '5/10.0/Never', offered);   // the editor's penalty box steps by 0.5, so it shows one decimal
  await page.screenshot({ path: path.join(outDir, 'editor-exam-defaults.png') });

  check('no page error or console error', errors.length === 0, errors.join(' | ').slice(0, 300));
} catch (e) {
  failed = e;
  console.error(`SCRIPT ERROR: ${e.message}`);
} finally {
  try { execFileSync('taskkill', ['/PID', String(app.pid), '/T', '/F'], { stdio: 'ignore' }); } catch { /* already gone */ }
  await sleep(1000);
  for (const d of [profile, dataFolder]) { try { fs.rmSync(d, { recursive: true, force: true }); } catch { /* still locked: harmless temp folder */ } }
}
const bad = results.filter((r) => !r.ok).length;
console.log(`\n${results.length - bad}/${results.length} checks passed${failed ? ' (script error)' : ''}. Screenshots: ${outDir}`);
process.exit(failed || bad ? 1 : 0);
