// P04-UI-02: sign in through the REAL window. Seeds a throwaway data folder with one administrator (tools/seed-account, the real
// PBKDF2 hasher), starts AdAstra.exe (the start-up gate opens /login by itself), and drives the page like a person: an empty submit, three wrong
// passwords (one message, the hint from the third), then the right password. Checks that the shell opens and that the window
// takes the ACCOUNT's theme (seeded as astra-light while the device default is another one, so the check can fail).
//
// Build first:  dotnet build AdAstra.slnx        Run (from tests/ui-visual):  npm run app-login
import { chromium } from '@playwright/test';
import { spawn, execFileSync } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..', '..');
const exe = path.join(root, 'src', 'AdAstra.Desktop', 'bin', 'Debug', 'net10.0-windows10.0.17763.0', 'AdAstra.exe');
const PORT = 9334;
const USER = 'smoke.admin', PASSWORD = 'Smoke-Test-2026!', ACCOUNT_THEME = 'astra-light';
if (!fs.existsSync(exe)) { console.error(`Build first: ${exe} not found`); process.exit(2); }
const outDir = path.join(os.tmpdir(), 'ad-astra-app-login');
fs.mkdirSync(outDir, { recursive: true });
const profile = fs.mkdtempSync(path.join(os.tmpdir(), 'adastra-wv2-'));
const dataFolder = fs.mkdtempSync(path.join(os.tmpdir(), 'adastra-data-'));
const themesCfg = JSON.parse(fs.readFileSync(path.join(root, 'design', 'themes', 'themes.json'), 'utf8'));

execFileSync('dotnet', ['run', '--project', path.join(root, 'tools', 'seed-account'), '--', dataFolder, USER, PASSWORD, ACCOUNT_THEME], { stdio: 'inherit' });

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
    // Since the start-up gate (s46) a signed-out start lands on /login by itself (an account exists), so that is what we wait for.
    for (const p of browser.contexts().flatMap((c) => c.pages())) if (await p.$('#login-username').catch(() => null)) page = p;
    if (!page) await sleep(500);
  }
  if (!page) throw new Error('the sign-in page never rendered (the start-up gate should open it)');

  const theme = () => page.evaluate(() => document.documentElement.getAttribute('data-theme'));
  const before = await theme();
  check('/login draws the sign-in card without the shell', (await page.locator('.navbar-vertical').count()) === 0 && (await page.locator('h2:text-is("Sign in to Ad Astra")').count()) === 1, 'no sidebar, title present');
  check('before sign-in the window uses the device theme, not the account theme', before === themesCfg.default && before !== ACCOUNT_THEME, `device "${before}", account theme "${ACCOUNT_THEME}"`);

  const msg = () => page.locator('.alert-danger').allInnerTexts().then((t) => t.join(' | ').replace(/\s+/g, ' '));
  const hint = () => page.locator('text=Ask your teacher').count();
  const submit = async () => { await page.click('button[type=submit]'); await sleep(900); };   // PBKDF2 takes a moment; Blazor re-renders after the round trip

  await submit();
  check('an empty submit asks for both fields', (await msg()).includes('Enter your username and your password.') && (await hint()) === 0, `"${await msg()}"`);

  await page.fill('#login-username', USER);
  const failures = [];
  for (let i = 1; i <= 3; i++) {
    await page.fill('#login-password', 'Wrong-Password-' + i);
    await submit();
    failures.push({ msg: await msg(), hint: await hint(), pw: await page.inputValue('#login-password'), user: await page.inputValue('#login-username'), type: await page.getAttribute('#login-password', 'type') });
  }
  check('wrong passwords all show the one D-042 message', failures.every((f) => f.msg.includes('Wrong username or password. Check them and try again.')), failures.map((f) => '"' + f.msg + '"').join(' / '));
  check('the "ask your teacher" hint appears only from the third failure', failures.map((f) => f.hint).join(',') === '0,0,1', `hint counts ${failures.map((f) => f.hint).join(',')}`);
  check('after each failure the password field is empty and still hidden, the username stays', failures.every((f) => f.pw === '' && f.type === 'password' && f.user === USER), JSON.stringify(failures.map((f) => [f.pw.length, f.type, f.user])));
  check('three failures leave the window on the device theme (nobody signed in)', (await theme()) === before, `theme "${await theme()}"`);

  await page.fill('#login-password', PASSWORD);
  await page.screenshot({ path: path.join(outDir, 'login-before-submit.png') });
  await page.press('#login-password', 'Enter');   // Enter submits (a real <form>)
  const arrived = await page.waitForSelector('.page-header .page-title', { timeout: 15000 }).then(() => true).catch(() => false);
  check('the right password (Enter key) signs in and opens the shell', arrived && (await page.locator('.navbar-vertical').count()) === 1, `path "${new URL(page.url()).pathname}"`);
  const got = await page.waitForFunction((w) => document.documentElement.getAttribute('data-theme') === w, ACCOUNT_THEME, { timeout: 8000 }).then(() => ACCOUNT_THEME).catch(() => theme());
  check('the window takes the ACCOUNT theme after sign-in', got === ACCOUNT_THEME, `theme "${got}"`);
  await page.screenshot({ path: path.join(outDir, 'after-sign-in.png') });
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
if (failed) { console.error('APP LOGIN FAILED:', failed.message); process.exit(1); }
console.log('APP LOGIN OK');
