// P04-UI-02b + 02c: the first-run screen and the start-up gate, through the REAL window. Starts AdAstra.exe on an EMPTY data folder and
// drives it like a person: the gate opens /first-run by itself; wrong input (spaces in the username, mismatching passwords, a weak
// password) is refused with a message; a good form creates the administrator and signs in (sidebar shows the real name and role);
// Sign out goes to /login; while signed out every address bounces to /login; signed in, /login and /first-run bounce home.
// Then the app is closed and started AGAIN on the same folder: now an account exists, so it opens /login, not /first-run.
//
// Build first:  dotnet build AdAstra.slnx        Run (from tests/ui-visual):  npm run app-gate
import { chromium } from '@playwright/test';
import { spawn, execFileSync } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..', '..');
const exe = path.join(root, 'src', 'AdAstra.Desktop', 'bin', 'Debug', 'net10.0-windows10.0.17763.0', 'AdAstra.exe');
const PORT = 9335;
const NAME = 'Gate Admin', USER = 'gate.admin', PASSWORD = 'Gate-Test-2026!';
if (!fs.existsSync(exe)) { console.error(`Build first: ${exe} not found`); process.exit(2); }
const outDir = path.join(os.tmpdir(), 'ad-astra-app-gate');
fs.mkdirSync(outDir, { recursive: true });
const profile = fs.mkdtempSync(path.join(os.tmpdir(), 'adastra-wv2-'));
const dataFolder = fs.mkdtempSync(path.join(os.tmpdir(), 'adastra-data-'));
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const results = [];
const check = (name, ok, detail) => { results.push({ name, ok }); console.log(`${ok ? 'PASS' : 'FAIL'}  ${name}${detail ? ' - ' + detail : ''}`); };

async function start() {
  const env = { ...process.env, ADASTRA_DATA_FOLDER: dataFolder, WEBVIEW2_USER_DATA_FOLDER: profile, WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS: `--remote-debugging-port=${PORT}` };
  const app = spawn(exe, [], { env, stdio: 'ignore' });
  let up = false;
  for (let i = 0; i < 60 && !up; i++) { try { up = (await fetch(`http://127.0.0.1:${PORT}/json/version`)).ok; } catch { await sleep(500); } }
  if (!up) throw new Error('the debug port never opened');
  const browser = await chromium.connectOverCDP(`http://127.0.0.1:${PORT}`);
  let page = null;
  for (let i = 0; i < 60 && !page; i++) {
    for (const p of browser.contexts().flatMap((c) => c.pages())) if (await p.$('input').catch(() => null)) page = p;
    if (!page) await sleep(500);
  }
  if (!page) throw new Error('no page with a form ever rendered (the gate should open /first-run or /login)');
  const stop = async () => {
    await browser.close().catch(() => {});
    try { execFileSync('taskkill', ['/PID', String(app.pid), '/T', '/F'], { stdio: 'ignore' }); } catch { /* already gone */ }
    await sleep(2000);
  };
  return { page, stop };
}

let failed = null, session = null;
try {
  // ---- first start: empty database ----
  session = await start();
  let { page } = session;
  const where = () => new URL(page.url()).pathname;
  const waitPath = (p, ms = 10000) => page.waitForFunction((x) => location.pathname === x, p, { timeout: ms }).then(() => true).catch(() => false);
  const go = async (p) => { await page.evaluate((x) => window.Blazor.navigateTo(x), p); await sleep(900); };
  const alertText = () => page.locator('.alert-danger').allInnerTexts().then((t) => t.join(' | ').replace(/\s+/g, ' '));
  const press = async () => { await page.click('button[type=submit]'); await sleep(1200); };

  check('an empty database opens the first-run screen by itself', where() === '/first-run' && (await page.locator('h2:text-is("Create the administrator account")').count()) === 1, `path "${where()}"`);
  check('first-run has no sidebar (no shell around it)', (await page.locator('.navbar-vertical').count()) === 0);
  await go('/assessments');
  check('with no account every other address bounces to first-run', where() === '/first-run', `asked /assessments, got "${where()}"`);
  await go('/login');
  check('the sign-in page is not reachable before an account exists', where() === '/first-run', `asked /login, got "${where()}"`);

  await page.fill('#first-run-display-name', NAME);
  await page.fill('#first-run-username', 'gate admin');
  await page.fill('#first-run-password', PASSWORD);
  await page.fill('#first-run-confirm', PASSWORD);
  await press();
  check('a username with a space is refused with its rule', (await alertText()).includes('no spaces'), `"${await alertText()}"`);
  check('the refusal keeps the page (no account made)', where() === '/first-run');

  await page.fill('#first-run-username', USER);
  await page.fill('#first-run-password', PASSWORD);
  await page.fill('#first-run-confirm', 'Other-Test-2026!');
  await press();
  const afterMismatch = { msg: await alertText(), pw: await page.inputValue('#first-run-password'), confirm: await page.inputValue('#first-run-confirm'), user: await page.inputValue('#first-run-username') };
  check('two different passwords are refused, both fields cleared, names kept', afterMismatch.msg.includes('not the same') && afterMismatch.pw === '' && afterMismatch.confirm === '' && afterMismatch.user === USER, JSON.stringify({ ...afterMismatch, pw: afterMismatch.pw.length, confirm: afterMismatch.confirm.length }));

  await page.fill('#first-run-password', 'abc');
  const rulesWhileTyping = await page.locator('[data-met="true"]').count();
  check('the rule checklist ticks while typing ("abc" meets one rule)', rulesWhileTyping === 1, `${rulesWhileTyping} ticked`);
  await page.fill('#first-run-confirm', 'abc');
  await press();
  const weak = await alertText();
  check('a weak password lists the rules still unmet and never echoes the password', weak.includes('stronger password') && weak.includes('uppercase') && !weak.includes('abc'), `"${weak}"`);

  await page.fill('#first-run-password', PASSWORD);
  const allTicked = await page.locator('[data-met="true"]').count();
  check('a password meeting every rule ticks all five', allTicked === 5, `${allTicked} ticked`);
  await page.fill('#first-run-confirm', PASSWORD);
  await page.screenshot({ path: path.join(outDir, 'first-run-filled.png') });
  await press();
  const home = await page.waitForSelector('.navbar-vertical', { timeout: 15000 }).then(() => true).catch(() => false);
  check('a good form creates the administrator, signs in and opens the shell', home && where() === '/', `path "${where()}"`);
  const sidebar = await page.locator('.navbar-vertical').innerText();
  check('the sidebar shows the real name and role, not the placeholder', sidebar.includes(NAME) && sidebar.includes('Administrator') && !sidebar.includes('Sample Teacher'), sidebar.replace(/\s+/g, ' ').slice(-60));
  await page.screenshot({ path: path.join(outDir, 'signed-in.png') });

  await go('/first-run');
  check('signed in, /first-run goes home', where() === '/', `got "${where()}"`);
  await go('/login');
  check('signed in, /login goes home', where() === '/', `got "${where()}"`);

  await page.click('button[aria-label="Sign out"]');
  const out = await waitPath('/login');
  check('Sign out leaves the shell and opens the sign-in page', out && (await page.locator('.navbar-vertical').count()) === 0, `path "${where()}"`);
  await go('/assessments');
  check('signed out, a gated address bounces to /login', where() === '/login', `asked /assessments, got "${where()}"`);
  await go('/first-run');
  check('signed out with an account, /first-run goes to /login (no second administrator screen)', where() === '/login', `got "${where()}"`);
  await session.stop();

  // ---- second start: same folder, an account exists ----
  session = await start();
  page = session.page;
  check('a restart with an account opens /login, not first-run', where() === '/login' && (await page.locator('#login-username').count()) === 1, `path "${where()}"`);
  await page.fill('#login-username', USER);
  await page.fill('#login-password', PASSWORD);
  await page.press('#login-password', 'Enter');
  const back = await page.waitForSelector('.navbar-vertical', { timeout: 15000 }).then(() => true).catch(() => false);
  check('the account made on first run signs in after a restart (it survived)', back && where() === '/', `path "${where()}"`);
  console.log(`      screenshots: ${outDir}`);
  await session.stop();
  session = null;
  if (results.some((r) => !r.ok)) failed = new Error(results.filter((r) => !r.ok).map((r) => r.name).join('; '));
} catch (e) {
  failed = e;
} finally {
  if (session) await session.stop();
  for (const d of [profile, dataFolder]) { try { fs.rmSync(d, { recursive: true, force: true }); } catch { /* still locked: harmless temp folder */ } }
}
if (failed) { console.error('APP GATE FAILED:', failed.message); process.exit(1); }
console.log('APP GATE OK');
