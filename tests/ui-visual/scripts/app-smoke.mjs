// P02-02 smoke check on the REAL app (not the spike): start AdAstra.exe, attach Playwright to its WebView2 over CDP,
// check that the Blazor root rendered, that a click reaches the C# handler, and that the window has the right title.
// Becomes the base of the UI-GATE `pass` script later in Phase 2.
//
// Build first:  dotnet build AdAstra.slnx          Run (from tests/ui-visual):  npm run app-smoke
//
// The debug port is opened only for this run through the environment variable below, on localhost only. The
// product never sets it. The script starts its own copy of the app with its own WebView2 profile folder, and
// stops only that copy (by process id).
import { chromium } from '@playwright/test';
import { spawn, execFileSync } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import http from 'node:http';
import { DatabaseSync } from 'node:sqlite';
import { ACCOUNT, seedAccount, signInIfAsked } from './lib/app-account.mjs';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..', '..');
const exe = path.join(root, 'src', 'AdAstra.Desktop', 'bin', 'Debug', 'net10.0-windows10.0.17763.0', 'AdAstra.exe');
const outDir = path.join(os.tmpdir(), 'ad-astra-app-smoke');
const PORT = 9333;
if (!fs.existsSync(exe)) { console.error(`Build first: ${exe} not found`); process.exit(2); }
fs.mkdirSync(outDir, { recursive: true });
const profile = fs.mkdtempSync(path.join(os.tmpdir(), 'adastra-wv2-'));
const dataFolder = fs.mkdtempSync(path.join(os.tmpdir(), 'adastra-data-'));   // the app's logs and settings go here, not into the real profile

// Modes:  (none) the script opens the debug port itself through the environment variable;
//         --visual-test  starts the app with its own --visual-test flag and NO variable, so the APP must open the port (P02-08);
//         --broken-db  (use with --visual-test) the data folder holds a text file as the database: the window must open on the error page;
//         --expect-closed  normal start without the flag or variable: the debug port must stay closed (a product never opens one);
//         --lab-pc  the data folder's settings.json says Role Student (P06-13): the window shows the lab screen, and the PROCESS has no
//                   database file, never loads SQLite and listens on no port (P06-11). The default run checks the opposite as a control.
//                   Since s104 (P06-UI-01) the lab window's connect screen is driven against a second copy of the app in Host role
//                   (refused fields, a port with nobody, the wrong code, the right code), and the process checks run after that.
const VISUAL = process.argv.includes('--visual-test');
const EXPECT_CLOSED = process.argv.includes('--expect-closed');
const BROKEN = process.argv.includes('--broken-db');   // with --visual-test: the database file is text, so start-up must show the error page (P02-21 / UI-15)
const BROKEN_PATH = process.argv.includes('--broken-db-path');
const LAB_PC = process.argv.includes('--lab-pc');
if (LAB_PC) fs.writeFileSync(path.join(dataFolder, 'settings.json'), JSON.stringify({ Role: 'Student' }));
// P06-13 (s104): a lab PC sweeps its drafts folder at start-up. Plant what a crash or tampering leaves: a half-written temporary file
// and a draft whose header cannot be read. Both must be gone (keeping a good draft is LabDraftStoreTests' job: it needs a real key).
const labDraftDir = path.join(dataFolder, 'drafts', '0123456789abcdef', '7');
if (LAB_PC) {
  fs.mkdirSync(labDraftDir, { recursive: true });
  fs.writeFileSync(path.join(labDraftDir, '1.draft.tmp'), 'half');
  fs.writeFileSync(path.join(labDraftDir, '2.draft'), 'bad');
}
// --broken-db-path: the database path is a FOLDER, so the file cannot be opened at all (P02-21)
if (BROKEN_PATH) fs.mkdirSync(path.join(dataFolder, 'adastra.db'));
else if (BROKEN) fs.writeFileSync(path.join(dataFolder, 'adastra.db'), 'this is not a database');
// P03-02: plant one run folder a "crash" left two hours ago and one that is fresh; start-up must sweep only the old one.
const runsFolder = path.join(dataFolder, 'runs');
const oldRun = path.join(runsFolder, 'leftover-old');
const freshRun = path.join(runsFolder, 'leftover-fresh');
fs.mkdirSync(oldRun, { recursive: true });
fs.mkdirSync(freshRun, { recursive: true });
fs.writeFileSync(path.join(oldRun, 'main.c'), 'int main(void){return 0;}');
const twoHoursAgo = new Date(Date.now() - 2 * 3600 * 1000);
fs.utimesSync(oldRun, twoHoursAgo, twoHoursAgo);
// The start-up gate opens /login: every mode that needs the shell seeds a placeholder administrator and signs in (scripts/lib/app-account.mjs).
if (!BROKEN && !BROKEN_PATH && !EXPECT_CLOSED && !LAB_PC) seedAccount(root, dataFolder);   // a lab PC has no database to seed
const env = { ...process.env, ADASTRA_DATA_FOLDER: dataFolder, WEBVIEW2_USER_DATA_FOLDER: profile };
delete env.WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS;
if (!VISUAL && !EXPECT_CLOSED) env.WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS = `--remote-debugging-port=${PORT}`;
const HIDE_JAVA = process.argv.includes('--hide-java');   // with --visual-test: start with a PATH that has no java.exe, so the Toolchains page must report Java missing (P02-22)
if (HIDE_JAVA) env.PATH = (env.PATH ?? env.Path ?? '').split(path.delimiter).filter((d) => d && !fs.existsSync(path.join(d, 'java.exe'))).join(path.delimiter);
const launch = () => spawn(exe, VISUAL ? ['--visual-test'] : [], { env, stdio: 'ignore' });
let app = launch();   // replaced once by the restart check (P02-12: the theme choice survives a restart)
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
// Wait for the debug port, attach over CDP and return the page that shows the shell (the page header's title).
const SHELL_TITLE = '.page-header .page-title';
async function attach(readySelector = SHELL_TITLE) {
  let up = false;
  for (let i = 0; i < 60 && !up; i++) {
    try { up = (await fetch(`http://127.0.0.1:${PORT}/json/version`)).ok; } catch { await sleep(500); }
  }
  if (!up) throw new Error(`WebView2 debug port ${PORT} never opened (did the app start? is it already crashed?)`);
  const browser = await chromium.connectOverCDP(`http://127.0.0.1:${PORT}`);
  for (let i = 0; i < 40; i++) {
    for (const p of browser.contexts().flatMap((c) => c.pages())) {
      if (await p.$(readySelector).catch(() => null)) return { browser, page: p };
      if (readySelector === SHELL_TITLE && await signInIfAsked(p).catch(() => false)) return { browser, page: p };
    }
    await sleep(500);
  }
  throw new Error(`attached over CDP, but no page shows ${readySelector === SHELL_TITLE ? 'the page title of the shell' : readySelector} (the Blazor root never rendered)`);
}
const results = [];
const check = (name, ok, detail) => { results.push({ name, ok }); console.log(`${ok ? 'PASS' : 'FAIL'}  ${name}${detail ? ' - ' + detail : ''}`); };
// P06-13 / P06-11 (s102): what the app's own process has loaded and where it listens, read from Windows, not from the app's word.
// tasklist lists the process only when the module is loaded in it; netstat's last column is the owning process id.
const loadsModule = (pid, dll) => {
  try { return execFileSync('tasklist', ['/m', dll, '/fi', `PID eq ${pid}`, '/fo', 'csv', '/nh'], { encoding: 'utf8' }).includes(`"${pid}"`); } catch { return false; }
};
const listeningPorts = (pid) => execFileSync('netstat', ['-ano', '-p', 'tcp'], { encoding: 'utf8' }).split(/\r?\n/)
  .map((l) => l.trim().split(/\s+/)).filter((c) => c[3] === 'LISTENING' && c[4] === String(pid)).map((c) => c[1]);
// P06-UI-01 (s104, --lab-pc): a second copy of the app in Host role is the "teacher's PC" the lab window connects to.
let hostCopy = null;
const freePort = () => new Promise((resolve, reject) => {
  const s = http.createServer();
  s.listen(0, '127.0.0.1', () => { const { port } = s.address(); s.close(() => resolve(port)); });
  s.on('error', reject);
});
const CROCKFORD = '0123456789ABCDEFGHJKMNPQRSTVWXYZ';
/** The connection code (D-046) from the colon-separated SHA-256 fingerprint Node gives: first 10 bytes, base32, 4 groups of 4. */
const codeFromFingerprint = (fp256) => {
  const bytes = fp256.split(':').slice(0, 10).map((h) => parseInt(h, 16));
  let bits = '';
  for (const b of bytes) bits += b.toString(2).padStart(8, '0');
  const plain = bits.match(/.{5}/g).map((five) => CROCKFORD[parseInt(five, 2)]).join('');
  return plain.match(/.{4}/g).join('-');
};
async function startHostCopy() {
  const hostData = fs.mkdtempSync(path.join(os.tmpdir(), 'adastra-host-'));
  const hostProfile = fs.mkdtempSync(path.join(os.tmpdir(), 'adastra-wv2-host-'));
  const port = await freePort();
  seedAccount(root, hostData);
  fs.writeFileSync(path.join(hostData, 'settings.json'), JSON.stringify({ HostPort: port }));
  const henv = { ...process.env, ADASTRA_DATA_FOLDER: hostData, WEBVIEW2_USER_DATA_FOLDER: hostProfile };
  delete henv.WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS;   // no debug port on the host copy
  const proc = spawn(exe, [], { env: henv, stdio: 'ignore' });
  const copy = { proc, port, dataFolder: hostData, profile: hostProfile, code: null };
  const logDir = path.join(hostData, 'logs');
  for (let i = 0; i < 120; i++) {
    const f = fs.existsSync(logDir) ? fs.readdirSync(logDir).find((n) => n.startsWith('adastra-')) : undefined;
    if (f && fs.readFileSync(path.join(logDir, f), 'utf8').includes(`Classroom host listening on port ${port}`)) break;
    await sleep(500);
  }
  const https = await import('node:https');
  const fp = await new Promise((resolve) => {
    const req = https.get({ host: '127.0.0.1', port, path: '/api/ping', rejectUnauthorized: false, timeout: 5000 }, (res) => {
      const f = res.socket.getPeerCertificate().fingerprint256; res.resume(); res.on('end', () => resolve(f));
    });
    req.on('error', () => resolve(null));
    req.on('timeout', () => { req.destroy(); resolve(null); });
  });
  if (!fp) throw new Error(`the host copy never answered on port ${port} (see ${logDir})`);
  copy.code = codeFromFingerprint(fp);
  console.log(`      host copy: pid ${proc.pid}, port ${port}, code ${copy.code}`);
  return copy;
}
let failed = null;
try {
  if (HIDE_JAVA) {
    const { browser, page } = await attach();
    await page.evaluate(() => window.Blazor.navigateTo('/toolchains'));
    await page.waitForFunction(() => document.querySelectorAll('tr[data-language]').length === 5, null, { timeout: 60000 });
    const rows = Object.fromEntries(await page.$$eval('tr[data-language]', (els) => els.map((e) => [e.getAttribute('data-language'), e.innerText.replace(/\s+/g, ' ').trim()])));
    const javaKey = Object.keys(rows).find((k) => /java$/i.test(k) || /^java/i.test(k) && !/script/i.test(k));
    check('Hidden Java: its row says Missing', /Missing/.test(rows[javaKey] ?? ''), `Java row "${rows[javaKey]}"`);
    check('Hidden Java: the row says what is wrong and what to do', /install|add|path/i.test(rows[javaKey] ?? '') && !/Exception|\bat [A-Z][\w.]+\(/.test(rows[javaKey] ?? ''), `Java row "${rows[javaKey]}"`);
    const others = Object.entries(rows).filter(([k]) => k !== javaKey).map(([k, v]) => k + ': ' + (/Ready/.test(v) ? 'Ready' : /Missing/.test(v) ? 'Missing' : '?'));
    check('Hidden Java: the other four languages are still reported on their own', others.length === 4 && others.every((o) => /Ready|Missing/.test(o)), others.join(', '));
    await page.screenshot({ path: path.join(outDir, 'hidden-java.png') });
    console.log(`      screenshot: ${path.join(outDir, 'hidden-java.png')}`);
    await browser.close();
  } else if (BROKEN_PATH) {
    const { browser, page } = await attach('.empty-title');
    const body = await page.$eval('.empty', (e) => e.innerText.replace(/\s+/g, ' ').trim()).catch(() => '');
    check('Broken database path: the window opens on the error page, in plain words, no stack trace', /database/i.test(body) && /What to do:/.test(body) && !/\bat [A-Z][\w.]+\(|Exception/.test(body), `text "${body.slice(0, 260)}"`);
    check('Broken database path: the app shell is not shown and the app is still running', (await page.locator('.navbar-vertical').count()) === 0 && app.exitCode === null, 'no sidebar, process alive');
    await page.screenshot({ path: path.join(outDir, 'broken-db-path.png') });
    console.log(`      screenshot: ${path.join(outDir, 'broken-db-path.png')}`);
    await browser.close();
  } else if (BROKEN) {
    const { browser, page } = await attach('.empty-title');
    const t = (sel) => page.$eval(sel, (e) => e.innerText.replace(/\s+/g, ' ').trim()).catch(() => '');
    const title = await t('.empty-title');
    check('Broken database: the window opens on the error page with what happened', /database/i.test(title), `title "${title}"`);
    const body = await t('.empty');
    check('Broken database: why, what to do and the log folder are shown', /What to do:/.test(body) && body.includes(path.join(dataFolder, 'logs')), `text "${body.slice(0, 160)}"`);
    check('Broken database: the app shell is not shown', (await page.locator('.navbar-vertical').count()) === 0, 'no sidebar');
    check('Broken database: the file was not changed or deleted', fs.readFileSync(path.join(dataFolder, 'adastra.db'), 'utf8') === 'this is not a database', 'adastra.db still holds the same text');
    check('Broken database: the app is still running', app.exitCode === null, 'process alive');
    await page.screenshot({ path: path.join(outDir, 'broken-db.png') });
    console.log(`      screenshot: ${path.join(outDir, 'broken-db.png')}`);
    await browser.close();
  } else if (LAB_PC) {
    const { browser, page } = await attach('[data-lab-pc="connect"]');
    await sleep(4000);   // start-up's background work has run by now: a host would be listening, a database would exist
    const title = await page.$eval('[data-lab-pc] .card-title', (e) => e.textContent.trim()).catch(() => '');
    check('Lab PC: the window shows the connect screen (P06-UI-01), not the shell, the sign-in page or an error page',
      title === "Connect to the teacher's PC" && (await page.locator('.navbar-vertical, #login-username, #first-run-username, [role="alert"]').count()) === 0 && app.exitCode === null,
      `title "${title}", process ${app.exitCode === null ? 'alive' : 'EXITED ' + app.exitCode}`);

    // P06-UI-01 (s104): connect from the lab window to a REAL host: a second copy of the app in Host role (its own data folder,
    // a free port, no debug port). The code is worked out here from the certificate the host serves (SHA-256, first 10 bytes,
    // Crockford base32, D-046), not read from the app, so a wrong pin in the app cannot agree with itself.
    hostCopy = await startHostCopy();
    const closedPort = await freePort();   // nothing listens there: the "did not answer" case
    // What the screen says after a try: the connected title, the alert heading, or the field messages. The last try's words stay
    // on screen until Blazor redraws (s57 lesson; the first run of this check read them), so wait for words that DIFFER from what
    // was shown before the click. Each try below is chosen to end differently from the one before it.
    const shown = () => page.evaluate(() => {
      const s = (sel) => document.querySelector(sel)?.textContent.trim();
      return s('[data-lab-pc="connected"] .card-title') ?? s('[data-lab-pc] .alert-danger .alert-heading')
        ?? ([...document.querySelectorAll('[data-lab-pc] .invalid-feedback')].map((e) => e.textContent.trim()).join(' | ') || null);
    });
    const tryConnect = async (address, code) => {
      await page.waitForSelector('#lab-host-address', { timeout: 8000 });
      const before = await shown();
      await page.fill('#lab-host-address', address);
      await page.fill('#lab-code-0', code);   // the whole code into the first box, as a paste: the screen spreads it
      await page.click('[data-lab-pc] button[type="submit"]');
      for (let i = 0; i < 60; i++) {
        const now = await shown().catch(() => null);
        if (now !== null && now !== before) return now;
        await sleep(500);
      }
      return `(nothing new after 30 s; still "${before}")`;
    };
    const boxes = () => page.$$eval('[id^="lab-code-"]', (els) => els.map((e) => e.value).join('-'));

    const refused = await tryConnect('http://127.0.0.1', 'abc');
    check('Lab PC connect: an http:// address and a short code are refused under their fields, nothing sent',
      refused === 'Type an address like 192.168.1.10 or 192.168.1.10:47443. | The code has 16 letters and digits. Check it on the teacher\'s PC.', `"${refused}"`);
    const silent = await tryConnect(`127.0.0.1:${closedPort}`, hostCopy.code.toLowerCase().replaceAll('-', ' '));
    check('Lab PC connect: a code pasted in lower case with spaces fills the four boxes in capitals', (await boxes()) === hostCopy.code, `boxes "${await boxes()}", code ${hostCopy.code}`);
    check('Lab PC connect: a port where nothing listens shows "did not answer"', silent === "The teacher's PC did not answer", `"${silent}"`);
    const wrong = await tryConnect(`127.0.0.1:${hostCopy.port}`, hostCopy.code.startsWith('0') ? '1111-1111-1111-1111' : '0000-0000-0000-0000');
    check('Lab PC connect: the real host with another code is refused as the wrong PC (the pin, D-046)', wrong === "This is not the teacher's PC for that code", `"${wrong}"`);
    const right = await tryConnect(`127.0.0.1:${hostCopy.port}`, hostCopy.code);
    const said = await page.$eval('[data-lab-pc="connected"] p', (e) => e.textContent.trim()).catch(() => '');
    check('Lab PC connect: the real host with its own code connects and names the address',
      right === "Connected to the teacher's PC" && said.includes(`127.0.0.1:${hostCopy.port}`), `"${right}", "${said}"`);
    await page.screenshot({ path: path.join(outDir, 'lab-pc-connected.png') });
    await page.click('[data-lab-pc="connected"] button');
    const back = await page.waitForSelector('#lab-host-address', { timeout: 8000 }).then(() => page.$eval('#lab-host-address', (e) => e.value)).catch(() => null);
    check('Lab PC connect: Connect to another PC goes back to the form with the fields kept',
      back === `127.0.0.1:${hostCopy.port}` && (await boxes()) === hostCopy.code && (await page.locator('[data-lab-pc] .alert-danger').count()) === 0, `address "${back}", boxes "${await boxes()}"`);
    const labSettings = fs.readFileSync(path.join(dataFolder, 'settings.json'), 'utf8');
    check('Lab PC connect: nothing about the host was written to the lab PC\'s settings (P06-13)', !labSettings.includes('127.0.0.1') && !labSettings.includes(hostCopy.code), labSettings);
    const dbFiles = fs.readdirSync(dataFolder).filter((f) => /^adastra\.db/i.test(f));
    check('Lab PC: no database file in the data folder (P06-11)', dbFiles.length === 0, dbFiles.join(', ') || 'none');
    check('Lab PC: the process never loaded SQLite, e_sqlite3.dll (P06-11)', !loadsModule(app.pid, 'e_sqlite3.dll'), `pid ${app.pid}`);
    const ports = listeningPorts(app.pid);
    check('Lab PC: the process listens on no port (no classroom host on a lab PC)', ports.length === 0, ports.join(', ') || 'none');
    const logDir = path.join(dataFolder, 'logs');
    const logFile = fs.existsSync(logDir) ? fs.readdirSync(logDir).find((f) => f.startsWith('adastra-')) : undefined;
    const logText = logFile ? fs.readFileSync(path.join(logDir, logFile), 'utf8') : '';
    check('Lab PC: the log says lab PC mode and nothing about a database or a host',
      logText.includes('Lab PC mode (Student role)') && !/Database ready|Classroom host|backup/i.test(logText), logFile ?? 'no log file');
    check('Lab PC: start-up still swept the old run folder (Run works on a lab PC, P06-15)', !fs.existsSync(oldRun) && fs.existsSync(freshRun),
      `old ${fs.existsSync(oldRun) ? 'STILL THERE' : 'gone'}, fresh ${fs.existsSync(freshRun) ? 'kept' : 'GONE'}`);
    const draftsLeft = fs.existsSync(path.join(dataFolder, 'drafts')) ? fs.readdirSync(path.join(dataFolder, 'drafts'), { recursive: true }) : [];
    check('Lab PC: start-up swept the drafts folder (a leftover temporary file and an unreadable draft are gone, P06-13)',
      !fs.existsSync(path.join(labDraftDir, '1.draft.tmp')) && !fs.existsSync(path.join(labDraftDir, '2.draft')) && /Removed 2 expired or unreadable draft file/.test(logText),
      `left: ${draftsLeft.join(', ') || 'nothing'}; log ${/Removed \d+ expired or unreadable draft file/.exec(logText)?.[0] ?? 'has no sweep line'}`);
    await page.screenshot({ path: path.join(outDir, 'lab-pc.png') });
    console.log(`      screenshot: ${path.join(outDir, 'lab-pc.png')}`);
    await browser.close();
  } else if (EXPECT_CLOSED) {
    await sleep(8000);   // the app needs a few seconds to start; a port that opens at all would have opened by now
    let open = false;
    try { open = (await fetch(`http://127.0.0.1:${PORT}/json/version`)).ok; } catch { /* closed, as wanted */ }
    check('debug port stays closed in a normal start', !open, open ? `port ${PORT} is OPEN` : `port ${PORT} closed`);
    check('app is still running', app.exitCode === null);
    if (results.some((r) => !r.ok)) throw new Error(results.filter((r) => !r.ok).map((r) => r.name).join('; '));
    process.exitCode = 0;
  } else {
  const { browser, page } = await attach();

  // Blazor root + shell: the sidebar brand, the Dashboard page and its breadcrumb are drawn (UI-12, replaces the old start screen).
  const text = (sel) => page.$eval(sel, (e) => e.textContent.trim()).catch(() => null);
  const crumb = () => page.$$eval('header.navbar .breadcrumb-item', (els) => els.map((e) => e.textContent.trim()).join(' / ')).catch(() => '');
  const activeNav = () => page.$$eval('.navbar-vertical .nav-item.active .nav-link-title', (els) => els.map((e) => e.textContent.trim()).join(',')).catch(() => '');
  const brand = await text('.navbar-vertical .navbar-brand');
  check('Blazor root rendered: shell with sidebar brand, Dashboard title, breadcrumb',
    brand === 'Ad Astra' && (await text('.page-header .page-title')) === 'Dashboard' && (await crumb()) === 'Teaching / Dashboard' && (await activeNav()) === 'Dashboard',
    `brand "${brand}", title "${await text('.page-header .page-title')}", breadcrumb "${await crumb()}", active row "${await activeNav()}"`);

  // P05-UI-02 / F-TCH-01: the Dashboard is the real page, fed by the real service through DI (not the placeholder). The seeded smoke
  // administrator teaches nothing and owns nothing, so it must say so honestly: no made-up numbers. Wait for Blazor's render (s57).
  {
    const ready = await page.waitForSelector('[data-dashboard="figures"]', { timeout: 8000 }).then(() => true).catch(() => false);
    const sidebarName = await text('.navbar-vertical .border-top .ms-2 > div:first-child');
    const greeting = await text('[data-dashboard="figures"] .card-title');
    check('Dashboard: the real page greets the signed-in person by the name in the sidebar',
      ready && !!sidebarName && greeting === `Welcome back, ${sidebarName}` && (await page.locator('.alert-danger').count()) === 0,
      `ready ${ready}, greeting "${greeting}", sidebar name "${sidebarName}"`);
    const figures = await page.$$eval('[data-figure]', (els) => els.map((e) => `${e.dataset.figure}=${e.textContent.trim()}`).join(' '));
    const summary = await text('[data-dashboard="figures"] p.text-secondary');
    check('Dashboard: an account with no classes or assessments shows zeros and "No assessments yet."',
      figures === 'open=0 upcoming=0 classes=0 review=None yet' && summary === 'No assessments yet.', `figures "${figures}", summary "${summary}"`);
    const empties = await page.$$eval('[data-dashboard] .empty-title', (els) => els.map((e) => e.textContent.trim()).join(' | '));
    check('Dashboard: both tables show their empty state', empties === 'Nothing open or coming up | No classes this term', `empty states "${empties}"`);
  }

  // P05-UI-03 / P05-UI-04: Assessments is the real list, fed by AssessmentService through DI. The smoke account owns nothing, so it shows
  // the empty state; "New assessment" opens the real editor, where a draft is made, refused, saved, discarded and reopened (s74); the
  // list then shows that draft and deletes it. The throwaway database is only read, to see what the screen claims is really there.
  {
    // Wait for the LIST itself (its table or its own New assessment action), not any .empty-title: the Dashboard's empty states
    // are still on screen until Blazor re-renders (s57 lesson; the first version of this check read the Dashboard's).
    const openAssessments = async () => {
      await page.click('.navbar-vertical .nav-link:has(.nav-link-title:text-is("Assessments"))');
      return page.waitForFunction(() => document.querySelector('.page-header .page-title')?.textContent.trim() === 'Assessments'
        && !!document.querySelector('#assessments-table tbody tr, #assessments-new-empty'), null, { timeout: 8000 }).then(() => true).catch(() => false);
    };
    const db = new DatabaseSync(path.join(dataFolder, 'adastra.db'));
    const listReady = await openAssessments();
    const emptyTitle = await text('.empty-title');
    check('Assessments: the real list shows "No assessments yet" and New assessment for an account with none, without a filter bar',
      listReady && emptyTitle === 'No assessments yet' && (await page.locator('#assessments-new, #assessments-new-empty').count()) === 2
        && (await page.locator('#assessments-search').count()) === 0 && (await page.locator('.alert-danger').count()) === 0,
      `ready ${listReady}, empty title "${emptyTitle}"`);

    // P05-UI-04: the real editor (no more stand-in). Every step goes through the real view model and service in the real window.
    const title = () => page.evaluate(() => document.querySelector('.page-header .page-title')?.textContent.trim() ?? '');
    const waitTitle = (want) => page.waitForFunction((w) => document.querySelector('.page-header .page-title')?.textContent.trim() === w, want, { timeout: 6000 }).then(() => true).catch(() => false);
    await page.click('#assessments-new-empty');
    const editorNew = await waitTitle('New assessment') && await page.waitForSelector('#editor-title', { timeout: 4000 }).then(() => true).catch(() => false);
    const saveFirst = await text('#editor-questions .empty-title');
    check('Editor: New assessment opens the real editor with an empty form and "Save the draft first"',
      editorNew && saveFirst === 'Save the draft first' && (await page.inputValue('#editor-title')) === '' && (await page.locator('#editor-publish').count()) === 0,
      `editor ${editorNew}, questions "${saveFirst}"`);

    await page.click('#editor-save');
    const refused = await page.waitForSelector('#editor-message .alert-danger', { timeout: 6000 }).then(() => true).catch(() => false);
    const titleError = await text('#editor-details .invalid-feedback');
    check('Editor: saving with no title is refused, with the message beside the title and nothing saved',
      refused && titleError === 'Give the assessment a title.' && (await text('#editor-message .alert-heading')) === 'Nothing was saved. Fix the fields marked in red.'
        && db.prepare('SELECT COUNT(*) AS n FROM Assessments').get().n === 0,
      `refused ${refused}, title message "${titleError}"`);

    await page.fill('#editor-title', 'Smoke draft');
    await page.click('#editor-mode [data-value="Exam"]');
    await page.click('#editor-save');
    const created = await waitTitle('Edit assessment') && await page.waitForSelector('#editor-message .alert-success', { timeout: 6000 }).then(() => true).catch(() => false);
    const stored = db.prepare("SELECT Title, Mode, Status FROM Assessments").all().map((r) => `${r.Title}/${r.Mode}/${r.Status}`).join(',');
    check('Editor: Save draft creates the draft in the database, the page becomes "Edit assessment" and says so',
      created && stored === 'Smoke draft/Exam/Draft' && (await text('#editor-message .alert-heading')) === 'Draft saved. You can now add questions from your bank.'
        && page.url().match(/assessments\/\d+$/) !== null,
      `created ${created}, stored "${stored}", url ${page.url()}`);

    // A refused rule opens its own tab: set one submission with a 5 % penalty on the Submission rules tab, then save.
    await page.click('#editor-form [data-tab="rules"]');
    await page.waitForSelector('#editor-max-submissions', { timeout: 4000 });
    await page.fill('#editor-max-submissions', '1');
    await page.press('#editor-max-submissions', 'Tab');
    await page.fill('#editor-penalty', '5');
    await page.press('#editor-penalty', 'Tab');
    await page.waitForFunction(() => document.querySelector('#assessment-editor')?.dataset.changed === 'true', null, { timeout: 4000 }).catch(() => {});
    await page.click('#editor-form [data-tab="details"]');
    await page.click('#editor-save');
    const penaltyShown = await page.waitForSelector('#editor-rules .invalid-feedback', { timeout: 6000 }).then((e) => e.textContent()).catch(() => null);
    check('Editor: a refused penalty opens the Submission rules tab with its message, and nothing is saved',
      penaltyShown?.trim() === 'A penalty needs more than one submission allowed; set it to 0 or allow more submissions.'
        && db.prepare('SELECT MaxSubmissions FROM Assessments').get().MaxSubmissions === 3,   // the Exam suggestion (P05-F06) saved with the first draft
      `message "${penaltyShown?.trim()}"`);

    await page.click('#editor-discard');
    const discarded = await page.waitForFunction(() => document.querySelector('#assessment-editor')?.dataset.changed === 'false'
      && document.querySelector('#editor-max-submissions')?.value === '3', null, { timeout: 4000 }).then(() => true).catch(() => false);
    check('Editor: Discard changes puts the saved values back', discarded, `discarded ${discarded}`);

    // F-TCH-11b (s81): a run limit typed on the Submission rules tab is saved with the draft.
    await page.click('#editor-form [data-tab="rules"]');
    await page.waitForSelector('#editor-max-runs', { timeout: 4000 });
    await page.fill('#editor-max-runs', '12');
    await page.press('#editor-max-runs', 'Tab');
    await page.waitForFunction(() => document.querySelector('#assessment-editor')?.dataset.changed === 'true', null, { timeout: 4000 }).catch(() => {});
    await page.click('#editor-save');
    const runsSaved = await page.waitForFunction(() => document.querySelector('#assessment-editor')?.dataset.changed === 'false', null, { timeout: 6000 })
      .then(() => true).catch(() => false);
    const storedRuns = db.prepare('SELECT MaxRunsPerQuestion FROM Assessments').get().MaxRunsPerQuestion;
    check('Editor (F-TCH-11b): a run limit typed on the rules tab is saved with the draft', runsSaved && storedRuns === 12,
      `saved ${runsSaved}, stored ${storedRuns}`);
    await page.click('#editor-form [data-tab="details"]');

    await page.click('#editor-publish');
    const blocked = await page.waitForSelector('.modal.d-block #publish-checks', { timeout: 4000 }).then(() => true).catch(() => false);
    const modalTitle = await text('.modal.d-block .modal-title');
    const firstCheck = await text('#publish-checks li[data-passed="false"]');
    check('Editor: Publish with no questions shows "Cannot publish yet" with the reason, and Publish is off',
      blocked && modalTitle === 'Cannot publish yet' && firstCheck === 'Add at least one question' && await page.isDisabled('#publish-submit'),
      `dialog "${modalTitle}", first failed check "${firstCheck}"`);
    await page.click('#publish-cancel');
    await page.waitForSelector('.modal.d-block', { state: 'detached', timeout: 4000 }).catch(() => {});

    await page.click('#editor-back');
    await page.waitForFunction(() => !!document.querySelector('#assessments-table tbody tr'), null, { timeout: 8000 }).catch(() => {});
    await page.click('#assessments-table [data-action="open"]');
    const reopened = await waitTitle('Edit assessment') && await page.waitForFunction(() => document.querySelector('#editor-title')?.value === 'Smoke draft', null, { timeout: 6000 }).then(() => true).catch(() => false);
    const reopenMode = await text('#editor-mode .nav-link.active');
    check('Editor: Open on the list reopens the saved draft with its title and mode', reopened && reopenMode === 'Exam', `reopened ${reopened}, mode "${reopenMode}", title now "${await title()}"`);

    // P05-F07 editor half (s80): Classes and schedule in the real window. The smoke account gets one class written straight into
    // this run's throwaway database (no screen makes classes for it yet), then the editor is opened again so the tab reads it.
    // Times are typed in the PC's own zone; the database must hold the same instant in UTC (worked out here in Node, same zone).
    const me = db.prepare("SELECT Id FROM Users WHERE Username = 'smoke.admin'").get().Id;
    const yearId = db.prepare("INSERT INTO SchoolYears (Name, StartsOn, EndsOn) VALUES ('2026-2027', '2026-06-01', '2027-05-31')").run().lastInsertRowid;
    const termId = db.prepare("INSERT INTO Terms (SchoolYearId, Name, StartsOn, EndsOn, Status) VALUES (?, '1st Semester', '2026-08-01', '2026-12-20', 'Active')").run(yearId).lastInsertRowid;
    const subjectId = db.prepare("INSERT INTO Subjects (Code, Name) VALUES ('CS101', 'Programming 1')").run().lastInsertRowid;
    const sectionId = Number(db.prepare("INSERT INTO Sections (TermId, SubjectId, Name) VALUES (?, ?, 'Smoke 1-A')").run(termId, subjectId).lastInsertRowid);
    db.prepare('INSERT INTO SectionTeachers (SectionId, TeacherUserId) VALUES (?, ?)').run(sectionId, me);
    await page.reload();
    await page.waitForFunction(() => document.querySelector('#editor-title')?.value === 'Smoke draft', null, { timeout: 8000 }).catch(() => {});
    await page.click('#editor-form [data-tab="schedule"]');
    const rowShown = await page.waitForSelector(`[data-schedule-given="${sectionId}"]`, { timeout: 6000 }).then(() => true).catch(() => false);
    const rowText = (await text(`[data-schedule-row="${sectionId}"] .form-check-label`)) ?? '';
    await page.check(`[data-schedule-given="${sectionId}"]`);
    await page.waitForSelector(`[data-schedule-opens="${sectionId}"]`, { timeout: 4000 }).catch(() => {});
    await page.fill(`[data-schedule-opens="${sectionId}"]`, '2026-12-10T08:00');
    await page.fill(`[data-schedule-closes="${sectionId}"]`, '2026-12-10T07:00');
    await page.click('#editor-schedule-save');
    const windowError = await page.waitForSelector('#editor-schedule .invalid-feedback', { timeout: 6000 }).then((e) => e.textContent()).catch(() => null);
    const nothingStored = db.prepare('SELECT COUNT(*) AS n FROM AssessmentSections').get().n === 0;
    check('Schedule: the Classes and schedule tab lists the teacher\'s class; a closing time before the opening time is refused beside it and nothing is stored',
      rowShown && rowText === 'CS101 · Smoke 1-A · 1st Semester' && windowError?.trim() === 'The closing time must be after the opening time.' && nothingStored,
      `row ${rowShown} "${rowText}", message "${windowError}", nothing stored ${nothingStored}`);

    await page.fill(`[data-schedule-closes="${sectionId}"]`, '2026-12-10T10:00');
    await page.fill(`[data-schedule-limit="${sectionId}"]`, '90');
    await page.press(`[data-schedule-limit="${sectionId}"]`, 'Tab');
    await page.click('#editor-schedule-save');
    const scheduleSaved = await page.waitForFunction(() => document.querySelector('#editor-message .alert-heading')?.textContent.trim() === 'Schedule saved.', null, { timeout: 6000 }).then(() => true).catch(() => false);
    const asUtc = (v) => (v ? new Date(String(v).replace(' ', 'T') + 'Z').toISOString() : null);
    const storedWindow = db.prepare('SELECT SectionId, OpensUtc, ClosesUtc, TimeLimitMinutes FROM AssessmentSections').all()
      .map((r) => `${r.SectionId}/${asUtc(r.OpensUtc)}/${asUtc(r.ClosesUtc)}/${r.TimeLimitMinutes}`).join(',');
    const wantWindow = `${sectionId}/${new Date(2026, 11, 10, 8, 0).toISOString()}/${new Date(2026, 11, 10, 10, 0).toISOString()}/90`;
    check('Schedule: Save schedule stores the class with its local times as UTC and its time limit',
      scheduleSaved && storedWindow === wantWindow, `saved ${scheduleSaved}, stored "${storedWindow}", wanted "${wantWindow}"`);

    await page.reload();
    await page.waitForFunction(() => document.querySelector('#editor-title')?.value === 'Smoke draft', null, { timeout: 8000 }).catch(() => {});
    await page.click('#editor-form [data-tab="schedule"]');
    const reread = await page.waitForSelector(`[data-schedule-opens="${sectionId}"]`, { timeout: 6000 }).then(() => true).catch(() => false);
    const shownOpens = reread ? await page.inputValue(`[data-schedule-opens="${sectionId}"]`) : '';
    const shownLimit = reread ? await page.inputValue(`[data-schedule-limit="${sectionId}"]`) : '';
    check('Schedule: reopening the editor shows the stored class in local time again', shownOpens === '2026-12-10T08:00' && shownLimit === '90',
      `opens "${shownOpens}", limit "${shownLimit}"`);

    // P05-F08 editor half (s83): Accommodations in the real window. A made-up student is written into this run's throwaway
    // database and enrolled in the class the draft is now given to; the tab must offer them, refuse an own window that closes
    // before it opens (beside the student, nothing stored), then store extra minutes and the own closing time in UTC.
    const studentId = Number(db.prepare("INSERT INTO Users (Username, DisplayName, PasswordHash, MustChangePassword, Status, FailedSignIns, CreatedUtc) VALUES ('smoke.student', 'Smoke Student', 'not-a-hash', 0, 'Active', 0, '2026-12-01 00:00:00')").run().lastInsertRowid);
    db.prepare("INSERT INTO Enrolments (SectionId, StudentUserId, EnrolledUtc) VALUES (?, ?, '2026-12-01 00:00:00')").run(sectionId, studentId);
    await page.reload();
    await page.waitForFunction(() => document.querySelector('#editor-title')?.value === 'Smoke draft', null, { timeout: 8000 }).catch(() => {});
    await page.click('#editor-form [data-tab="accommodations"]');
    const offered = await page.waitForSelector(`#editor-add-student option[value="${studentId}"]`, { state: 'attached', timeout: 6000 }).then((e) => e.textContent()).catch(() => null);
    await page.selectOption('#editor-add-student', String(studentId)).catch(() => {});
    await page.click('#editor-add-student-submit').catch(() => {});
    const added = await page.waitForSelector(`[data-accommodation-row="${studentId}"]`, { timeout: 4000 }).then(() => true).catch(() => false);
    if (added) {
      await page.fill(`[data-accommodation-opens="${studentId}"]`, '2026-12-11T13:00');
      await page.fill(`[data-accommodation-closes="${studentId}"]`, '2026-12-11T12:00');
      await page.click('#editor-accommodations-save');
    }
    const ownWindowError = added ? await page.waitForSelector('#editor-accommodations .invalid-feedback', { timeout: 6000 }).then((e) => e.textContent()).catch(() => null) : null;
    const noneStored = db.prepare('SELECT COUNT(*) AS n FROM Accommodations').get().n === 0;
    check('Accommodations: the tab offers a student of the given class; an own closing time before the opening time is refused beside them and nothing is stored',
      offered?.trim() === 'Smoke Student · smoke.student' && added && ownWindowError?.trim() === 'The closing time must be after the opening time.' && noneStored,
      `offered "${offered}", row ${added}, message "${ownWindowError}", nothing stored ${noneStored}`);

    if (added) {
      await page.fill(`[data-accommodation-opens="${studentId}"]`, '');
      await page.fill(`[data-accommodation-closes="${studentId}"]`, '2026-12-11T15:00');
      await page.fill(`[data-accommodation-extra="${studentId}"]`, '30');
      await page.press(`[data-accommodation-extra="${studentId}"]`, 'Tab');
      await page.click('#editor-accommodations-save');
    }
    const accommodationsSaved = await page.waitForFunction(() => document.querySelector('#editor-message .alert-heading')?.textContent.trim() === 'Accommodations saved.', null, { timeout: 6000 }).then(() => true).catch(() => false);
    const storedAccommodation = db.prepare('SELECT StudentUserId, ExtraMinutes, OpensUtc, ClosesUtc FROM Accommodations').all()
      .map((r) => `${r.StudentUserId}/${r.ExtraMinutes}/${asUtc(r.OpensUtc)}/${asUtc(r.ClosesUtc)}`).join(',');
    const wantAccommodation = `${studentId}/30/null/${new Date(2026, 11, 11, 15, 0).toISOString()}`;
    check('Accommodations: Save accommodations stores the extra minutes and the own closing time (local) as UTC',
      accommodationsSaved && storedAccommodation === wantAccommodation, `saved ${accommodationsSaved}, stored "${storedAccommodation}", wanted "${wantAccommodation}"`);

    await page.reload();
    await page.waitForFunction(() => document.querySelector('#editor-title')?.value === 'Smoke draft', null, { timeout: 8000 }).catch(() => {});
    await page.click('#editor-form [data-tab="accommodations"]');
    const rereadAccommodation = await page.waitForSelector(`[data-accommodation-closes="${studentId}"]`, { timeout: 6000 }).then(() => true).catch(() => false);
    const shownCloses = rereadAccommodation ? await page.inputValue(`[data-accommodation-closes="${studentId}"]`) : '';
    const shownExtra = rereadAccommodation ? await page.inputValue(`[data-accommodation-extra="${studentId}"]`) : '';
    check('Accommodations: reopening the editor shows the stored student in local time again', shownCloses === '2026-12-11T15:00' && shownExtra === '30',
      `closes "${shownCloses}", extra "${shownExtra}"`);
    await page.click('#editor-back');
    await page.waitForFunction(() => !!document.querySelector('#assessments-table tbody tr'), null, { timeout: 8000 }).catch(() => {});
    const row = await page.$eval('#assessments-table tbody tr', (r) => [...r.cells].slice(0, 5).map((c) => c.innerText.replace(/\s+/g, ' ').trim()).join(' | ')).catch(() => '');
    const count = await text('#assessments-count');
    check('Assessments: a draft in the database is listed with its mode, languages, status and counts',
      row === 'Smoke draft Exam | None yet | Draft | 0 | 0' && count === '1 assessment', `row "${row}", count "${count}"`);

    await page.click('#assessments-table [aria-label="More actions"]');
    await page.click('[data-action="delete"]');
    const dialogTitle = await page.waitForSelector('.modal .fw-medium', { timeout: 4000 }).then((e) => e.textContent()).catch(() => null);
    await page.click('#assessment-delete-submit');
    const deleted = await page.waitForSelector('#assessments-message', { timeout: 6000 }).then(() => true).catch(() => false);
    const note = await text('#assessments-message .alert-heading');
    const left = db.prepare('SELECT COUNT(*) AS n FROM Assessments').get().n;
    db.close();
    check('Assessments: Delete asks first (names the draft), then removes it from the list and the database and says so',
      dialogTitle === 'Smoke draft' && deleted && note === '“Smoke draft” was deleted.' && left === 0
        && (await text('.empty-title')) === 'No assessments yet' && (await page.locator('.modal.d-block').count()) === 0,
      `dialog "${dialogTitle}", note "${note}", rows left ${left}`);
    await page.click('.navbar-vertical .nav-link:has(.nav-link-title:text-is("Dashboard"))');
    await page.waitForSelector('[data-dashboard="figures"]', { timeout: 8000 }).catch(() => {});
  }

  // P05-UI-05 / P05-06: the question editor in the real window, reached from the question bank (P05-UI-07; the s75 stand-in is gone). A question is refused, saved
  // with code typed into Monaco (starter code and reference solution), Discard puts Monaco's saved text back, a test is added in the
  // dialog, and the question is reopened from the bank. The throwaway database is only read, to see what the screen claims is there.
  {
    const db = new DatabaseSync(path.join(dataFolder, 'adastra.db'));
    const waitTitle = (want) => page.waitForFunction((w) => document.querySelector('.page-header .page-title')?.textContent.trim() === w, want, { timeout: 6000 }).then(() => true).catch(() => false);
    const monacoText = (id) => page.evaluate((sel) => document.querySelector(`${sel} .view-lines`)?.innerText.replace(/ /g, ' ').trim() ?? null, id);
    const changed = (value) => page.waitForFunction((v) => document.querySelector('#question-editor')?.dataset.changed === v, value, { timeout: 4000 }).then(() => true).catch(() => false);
    const typeInto = async (sel, chars) => {
      await page.waitForSelector(`${sel} .monaco-editor .view-lines`, { timeout: 20000 });
      await page.click(`${sel} .view-lines`);
      await page.keyboard.press('Control+End');
      await page.keyboard.type(chars, { delay: 20 });
    };

    await page.click('.navbar-vertical .nav-link:has(.nav-link-title:text-is("Question bank"))');
    const bank = await page.waitForSelector('#bank-new', { timeout: 8000 }).then(() => true).catch(() => false);
    check('Question bank (P05-UI-07): a new account sees the empty state with New question and no filter column',
      bank && (await text('.empty-title')) === 'No questions yet' && (await page.locator('#bank-new-empty').count()) === 1
        && (await page.locator('#bank-filters').count()) === 0, `ready ${bank}, empty title "${await text('.empty-title')}"`);

    await page.click('#bank-new');
    const opened = await waitTitle('New question') && await page.waitForSelector('#question-title', { timeout: 4000 }).then(() => true).catch(() => false);
    await page.click('#question-form [data-tab="tests"]');
    const saveFirst = await page.waitForSelector('#question-tests .empty-title', { timeout: 4000 }).then((e) => e.textContent()).catch(() => null);
    check('Question editor: New question opens an empty form; Test cases says "Save the question first"',
      opened && saveFirst === 'Save the question first' && (await page.locator('#question-add-test').count()) === 0, `opened ${opened}, tests "${saveFirst}"`);

    await page.click('#question-form [data-tab="details"]');
    await page.waitForSelector('#question-title', { timeout: 4000 });
    await page.click('#question-save');
    const titleError = await page.waitForSelector('#question-details .invalid-feedback', { timeout: 6000 }).then((e) => e.textContent()).catch(() => null);
    check('Question editor: Save with no title is refused beside the field and nothing is saved',
      titleError === 'Give the question a title.' && (await text('#question-message .alert-heading')) === 'Nothing was saved. Fix the fields marked in red.'
        && db.prepare('SELECT COUNT(*) AS n FROM Questions').get().n === 0, `message "${titleError}"`);

    await page.fill('#question-title', 'Smoke question');
    await page.click('#question-form [data-tab="code"]');
    await typeInto('#question-starter-editor', 'x = 1');
    await page.click('#question-code-view [data-value="solution"]');
    await typeInto('#question-solution-editor', 'y = 2');
    const typed = await changed('true');
    await page.click('#question-save');
    const created = await waitTitle('Edit question') && await page.waitForSelector('#question-message .alert-success', { timeout: 6000 }).then(() => true).catch(() => false);
    const stored = db.prepare('SELECT Title, StarterCode, ReferenceSolution FROM Questions').all().map((r) => `${r.Title}/${r.StarterCode}/${r.ReferenceSolution}`).join(' | ');
    check('Question editor (P05-06): code typed into Monaco is saved: starter code and reference solution reach the database',
      typed && created && stored === 'Smoke question/x = 1/y = 2' && /\/question-bank\/\d+$/.test(page.url()), `stored "${stored}", address ${page.url()}`);

    await typeInto('#question-solution-editor', ' + 3');
    const dirty = await changed('true');
    await page.click('#question-discard');
    const clean = await changed('false');
    const afterDiscard = await monacoText('#question-solution-editor');
    check('Question editor (P05-06): Discard puts the saved code back into Monaco', dirty && clean && afterDiscard === 'y = 2', `dirty ${dirty}, clean ${clean}, editor "${afterDiscard}"`);

    await page.click('#question-form [data-tab="tests"]');
    await page.click('#question-add-test');
    await page.waitForSelector('#test-input', { timeout: 4000 });
    await page.fill('#test-input', '1 2');
    await page.fill('#test-expected', '3');
    await page.click('#test-save');
    const added = await page.waitForSelector('#question-test-table [data-test-row]', { timeout: 6000 }).then(() => true).catch(() => false);
    const tests = db.prepare('SELECT Input, ExpectedOutput, IsHidden FROM TestCases').all().map((r) => `${r.Input}/${r.ExpectedOutput}/${r.IsHidden}`).join(' | ');
    check('Question editor: a test added in the dialog is listed and stored, and the dialog closes',
      added && tests === '1 2/3/0' && (await page.locator('.modal.d-block').count()) === 0
        && (await text('#question-message .alert-heading')) === 'Test 1 added. Run the check again before publishing.', `tests "${tests}"`);

    await page.click('#question-back');
    await page.waitForSelector('#bank-cards [data-question-id] [data-action="open"]', { timeout: 8000 }).catch(() => {});
    await page.click('#bank-cards [data-question-id] [data-action="open"]');
    const reopened = await waitTitle('Edit question') && await page.waitForFunction(() => document.querySelector('#question-title')?.value === 'Smoke question', null, { timeout: 6000 }).then(() => true).catch(() => false);
    await page.click('#question-form [data-tab="code"]');
    await page.waitForSelector('#question-starter-editor .view-lines', { timeout: 20000 }).catch(() => {});
    const starter = await monacoText('#question-starter-editor');
    check('Question editor: the bank reopens the question with its title, and Monaco shows its starter code', reopened && starter === 'x = 1', `reopened ${reopened}, starter "${starter}"`);
    db.close();
    await page.click('.navbar-vertical .nav-link:has(.nav-link-title:text-is("Dashboard"))');
    await page.waitForSelector('[data-dashboard="figures"]', { timeout: 8000 }).catch(() => {});
  }

  // P05-UI-06 / P05-20: create, save, reopen, edit and PREVIEW an assessment in the real window. The smoke question (above) gets a
  // hidden test through the screen; a draft is made with it; Preview is off while there are unsaved changes; the preview shows the
  // saved question (statement card, starter code in a read-only Monaco, the visible test's sample, the hidden test only as a count:
  // its text appears nowhere on the page), and Exit preview reopens the editor.
  {
    const db = new DatabaseSync(path.join(dataFolder, 'adastra.db'));
    const waitTitle = (want) => page.waitForFunction((w) => document.querySelector('.page-header .page-title')?.textContent.trim() === w, want, { timeout: 6000 }).then(() => true).catch(() => false);

    await page.click('.navbar-vertical .nav-link:has(.nav-link-title:text-is("Question bank"))');
    await page.waitForSelector('#bank-cards [data-question-id] [data-action="open"]', { timeout: 8000 }).catch(() => {});
    await page.click('#bank-cards [data-question-id] [data-action="open"]');
    await waitTitle('Edit question');
    await page.click('#question-form [data-tab="tests"]');
    await page.click('#question-add-test');
    await page.waitForSelector('#test-input', { timeout: 4000 });
    await page.fill('#test-input', 'SMOKE-HIDDEN-IN');
    await page.fill('#test-expected', 'SMOKE-HIDDEN-OUT');
    await page.click('#test-visibility button:has-text("Hidden")');
    await page.click('#test-save');
    await page.waitForFunction(() => document.querySelectorAll('#question-test-table [data-test-row]').length === 2, null, { timeout: 6000 }).catch(() => {});
    const hiddenStored = db.prepare('SELECT COUNT(*) AS n FROM TestCases WHERE IsHidden = 1').get().n;

    await page.click('.navbar-vertical .nav-link:has(.nav-link-title:text-is("Assessments"))');
    await page.waitForSelector('#assessments-new-empty, #assessments-new', { timeout: 8000 });
    await page.click('#assessments-new-empty, #assessments-new >> nth=0');
    await waitTitle('New assessment');
    const noPreviewWhenNew = (await page.locator('#editor-preview').count()) === 0;
    await page.fill('#editor-title', 'Smoke preview');
    await page.click('#editor-save');
    const created = await waitTitle('Edit assessment');
    await page.waitForSelector('#editor-add-question', { timeout: 6000 });
    await page.selectOption('#editor-add-question', { index: 1 });
    await page.click('#editor-add-submit');
    const added = await page.waitForSelector('#editor-question-table tbody tr', { timeout: 6000 }).then(() => true).catch(() => false);
    check('Editor (P05-20): a saved draft gets a bank question and offers Preview (none before the first save)',
      noPreviewWhenNew && created && added && hiddenStored === 1 && !(await page.isDisabled('#editor-preview')),
      `no preview when new ${noPreviewWhenNew}, created ${created}, question added ${added}, hidden tests stored ${hiddenStored}`);

    await page.fill('#editor-title', 'Smoke preview edited');
    const offWhenChanged = await page.waitForFunction(() => document.querySelector('#editor-preview')?.disabled === true, null, { timeout: 4000 }).then(() => true).catch(() => false);
    const hint = await page.getAttribute('#editor-preview', 'title');
    await page.click('#editor-save');
    // Wait for THIS save's own words: the success alert of the first save is still on screen until Blazor re-renders.
    await page.waitForFunction(() => document.querySelector('#editor-message .alert-heading')?.textContent.trim() === 'Changes saved.', null, { timeout: 6000 }).catch(() => {});
    const savedTitle = db.prepare('SELECT Title FROM Assessments').get()?.Title;
    const onAgain = await page.waitForFunction(() => document.querySelector('#editor-preview')?.disabled === false, null, { timeout: 4000 }).then(() => true).catch(() => false);
    check('Editor (P05-20): Preview is off with unsaved changes (and says why), and on again once the edit is saved',
      offWhenChanged && hint === 'Save your changes first: the preview shows what is saved.' && savedTitle === 'Smoke preview edited' && onAgain,
      `off ${offWhenChanged}, hint "${hint}", stored title "${savedTitle}", on again ${onAgain}`);

    await page.click('#editor-preview');
    const shown = await page.waitForSelector('#assessment-preview #preview-code-editor .view-lines', { timeout: 20000 }).then(() => true).catch(() => false);
    const banner = await text('#preview-banner .me-auto');
    const codeNow = () => page.evaluate(() => document.querySelector('#preview-code-editor .view-lines')?.innerText.replace(/ /g, ' ').trim() ?? null);
    const code = await codeNow();
    // Read-only by behaviour: typing into the preview's editor must change nothing.
    await page.click('#preview-code-editor .view-lines');
    await page.keyboard.press('Control+End');
    await page.keyboard.type('zz', { delay: 20 });
    const afterTyping = await codeNow();
    const parts = [await text('#preview-title'), await text('#preview-position'), await text('#preview-question-title'), await text('#preview-language'),
      await text('.preview-visible-test .preview-sample'), await text('#preview-hidden .me-auto')].join(' | ');
    check('Preview (P05-UI-06): opens from the editor and shows the saved question as a student sees it, Monaco read-only',
      shown && /\/assessments\/\d+\/preview$/.test(page.url())
        && banner === 'Preview: this is what a student sees. Run and Submit are off, and nothing here is saved or scored.'
        && parts === 'Smoke preview edited | Question 1 of 1 | Smoke question | Python | 1 2\n→ 3 | 1 hidden test'
        && code === 'x = 1' && afterTyping === 'x = 1',
      `shown ${shown}, address ${page.url()}, parts ${JSON.stringify(parts)}, code "${code}", after typing "${afterTyping}"`);

    const html = await page.content();
    check('Preview (P05-UI-06): the hidden test\'s input and output appear nowhere on the page; Run, Submit, Previous and Next are off',
      !html.includes('SMOKE-HIDDEN') && await page.isDisabled('#preview-run') && await page.isDisabled('#preview-submit')
        && await page.isDisabled('#preview-previous') && await page.isDisabled('#preview-next'),
      `hidden text on page ${html.includes('SMOKE-HIDDEN')}`);

    await page.click('#preview-exit');
    const back = await waitTitle('Edit assessment') && await page.waitForFunction(() => document.querySelector('#editor-title')?.value === 'Smoke preview edited', null, { timeout: 6000 }).then(() => true).catch(() => false);
    check('Preview: Exit preview reopens the editor with the saved assessment', back && /\/assessments\/\d+$/.test(page.url()), `back ${back}, address ${page.url()}`);
    db.close();
    await page.click('.navbar-vertical .nav-link:has(.nav-link-title:text-is("Dashboard"))');
    await page.waitForSelector('[data-dashboard="figures"]', { timeout: 8000 }).catch(() => {});
  }

  // P05-UI-07 / F-TCH-03: the real question bank. The smoke question (above) is now used by the "Smoke preview" draft. Clone makes a
  // private copy with its tests, listed first with a note; the search narrows and Clear filters brings everything back; Delete on the
  // question an assessment uses is refused inside the dialog; Delete on the copy removes it. The throwaway database is only read.
  {
    const db = new DatabaseSync(path.join(dataFolder, 'adastra.db'));
    const cards = () => page.$$eval('#bank-cards [data-question-id] .fw-medium', (els) => els.map((e) => e.textContent.trim()));
    const cardsAre = (want) => page.waitForFunction((w) => [...document.querySelectorAll('#bank-cards [data-question-id] .fw-medium')].map((e) => e.textContent.trim()).join('|') === w, want, { timeout: 6000 }).then(() => true).catch(() => false);
    const scopeCounts = () => page.$$eval('#bank-filters [data-scope] small', (els) => els.map((e) => e.textContent.trim()).join('/'));

    await page.click('.navbar-vertical .nav-link:has(.nav-link-title:text-is("Question bank"))');
    const listed = await cardsAre('Smoke question');
    const about = await text('#bank-cards [data-question-id] .small');
    check('Question bank (P05-UI-07): the real page lists the smoke question as a card with its counts, language and difficulty',
      listed && (await text('#bank-count')) === '1 question' && (await scopeCounts()) === '1/1/0' && about === 'Python · Easy',
      `cards ${JSON.stringify(await cards())}, count "${await text('#bank-count')}", scopes ${await scopeCounts()}, about "${about}"`);

    await page.click('#bank-cards [data-question-id] [data-action="clone"]');
    const cloned = await cardsAre('Smoke question (copy)|Smoke question');
    const note = await text('#bank-message .alert-heading');
    const copy = db.prepare("SELECT Id, IsShared FROM Questions WHERE Title = 'Smoke question (copy)'").get();
    const copyTests = copy ? db.prepare('SELECT COUNT(*) AS n FROM TestCases WHERE QuestionId = ?').get(copy.Id).n : -1;
    check('Question bank: Clone makes a private copy with its tests, listed first, and a note names it',
      cloned && note === 'Copy made: “Smoke question (copy)”. It is private until you share it.' && copy?.IsShared === 0 && copyTests === 2,
      `cards ${JSON.stringify(await cards())}, note "${note}", copy ${JSON.stringify(copy)}, its tests ${copyTests}`);

    await page.fill('#bank-search', 'COPY');
    const narrowed = await cardsAre('Smoke question (copy)');
    const narrowedCount = await text('#bank-count');
    await page.click('#bank-clear');
    const cleared = await cardsAre('Smoke question (copy)|Smoke question');
    check('Question bank: the search narrows the cards ("1 of 2 questions") and Clear filters brings them back',
      narrowed && narrowedCount === '1 of 2 questions' && cleared && (await page.inputValue('#bank-search')) === '' && (await page.locator('#bank-clear').count()) === 0,
      `narrowed ${narrowed} "${narrowedCount}", cleared ${cleared}`);

    await page.click('#bank-cards [data-question-id]:has(.fw-medium:text-is("Smoke question")) [data-action="delete"]');
    await page.waitForSelector('#question-delete-submit', { timeout: 4000 });
    await page.click('#question-delete-submit');
    const inUse = await page.waitForSelector('#question-delete-error .alert-title', { timeout: 6000 }).then((e) => e.textContent()).catch(() => null);
    const stillThere = db.prepare("SELECT COUNT(*) AS n FROM Questions WHERE Title = 'Smoke question'").get().n;
    if (await page.locator('#question-delete-cancel').count()) await page.click('#question-delete-cancel');   // a broken screen may have closed it already: let the check below say so
    const closed = await page.waitForFunction(() => !document.querySelector('.modal.d-block'), null, { timeout: 4000 }).then(() => true).catch(() => false);
    check('Question bank: Delete on a question an assessment uses is refused inside the dialog and nothing is removed',
      inUse === "An assessment uses this question, so it can't be deleted. Remove it from the assessment first, or clone it to make a changed copy."
        && stillThere === 1 && closed, `dialog says "${inUse}", still stored ${stillThere}, closed ${closed}`);

    await page.click('#bank-cards [data-question-id]:has(.fw-medium:text-is("Smoke question (copy)")) [data-action="delete"]');
    await page.waitForSelector('#question-delete-submit', { timeout: 4000 });
    await page.click('#question-delete-submit');
    const removed = await cardsAre('Smoke question');
    const deletedNote = await page.waitForFunction(() => document.querySelector('#bank-message .alert-heading')?.textContent.trim() === '“Smoke question (copy)” was deleted.', null, { timeout: 6000 }).then(() => true).catch(() => false);
    const left = db.prepare('SELECT COUNT(*) AS n FROM Questions').get().n;
    const copyTestsLeft = copy ? db.prepare('SELECT COUNT(*) AS n FROM TestCases WHERE QuestionId = ?').get(copy.Id).n : -1;
    check('Question bank: Delete on the unused copy removes it and its tests, with a note',
      removed && deletedNote && left === 1 && copyTestsLeft === 0, `removed ${removed}, note ${deletedNote}, questions left ${left}, copy tests left ${copyTestsLeft}`);
    db.close();
    await page.click('.navbar-vertical .nav-link:has(.nav-link-title:text-is("Dashboard"))');
    await page.waitForSelector('[data-dashboard="figures"]', { timeout: 8000 }).catch(() => {});
  }

  // Routing (page -> .NET -> page): click each other sidebar row; the active row, breadcrumb and page title must follow the
  // route, with exactly one active row at a time. Blazor re-renders after the round trip, so wait for the title, never read at once.
  const rows = await page.$$eval('.navbar-vertical .nav-link', (els) => els.map((e) => e.querySelector('.nav-link-title').textContent.trim()));
  const sectionOf = { Dashboard: 'Teaching', Assessments: 'Teaching', 'Question bank': 'Teaching', Gradebook: 'Results', Clarifications: 'Results', Accounts: 'Administration', 'Academic structure': 'Administration', 'Backup and restore': 'Administration', Settings: 'Administration' };
  // A row's page title is the row's own words, except Settings, whose page is titled "System settings" (s57, confirmed by the owner; this check was stale until s59).
  const titleOf = { Settings: 'System settings' };
  // The smoke account is an administrator (seeded), so it sees the five teacher rows plus Accounts (P04-UI-03, s48), Backup and restore (P04-UI-04, s50), Academic structure (P04-UI-05, s53) and Settings (P04-UI-07, s57).
  let routeOk = rows.length === 9, routeDetail = [];
  for (const row of [...rows].reverse()) {   // last row first, so the first click really changes the page
    await page.click(`.navbar-vertical .nav-link:has(.nav-link-title:text-is("${row}"))`);
    const arrived = await page.waitForFunction((t) => document.querySelector('.page-header .page-title')?.textContent.trim() === t.title && [...document.querySelectorAll('.navbar-vertical .nav-item.active .nav-link-title')].map((e) => e.textContent.trim()).join(',') === t.row, { row, title: titleOf[row] ?? row }, { timeout: 4000 }).then(() => true).catch(() => false);   // title AND active row (the sidebar can re-render a moment after the page title, s50)
    const ok = arrived && (await activeNav()) === row && (await crumb()) === `${sectionOf[row]} / ${row}`;
    routeDetail.push(`${row}${ok ? '' : ' FAILED (active "' + await activeNav() + '", crumb "' + await crumb() + '")'}`);
    routeOk &&= ok;
  }
  check('sidebar routing: every row opens its page; active row, breadcrumb and title follow', routeOk, `${rows.length} rows: ${routeDetail.join(', ')}`);

  // Layout: the content area fills the window beside the sidebar, and the page itself does not scroll.
  const layout = await page.evaluate(() => {
    const side = document.querySelector('.navbar-vertical').getBoundingClientRect();
    const wrap = document.querySelector('.page-wrapper').getBoundingClientRect();
    return { sideRight: Math.round(side.right), wrapLeft: Math.round(wrap.left), wrapRight: Math.round(wrap.right), vw: innerWidth,
      scrolls: document.documentElement.scrollHeight > innerHeight + 1, toastHost: !!document.querySelector('.toast-container') };
  });
  check('layout: content area starts at the sidebar edge, reaches the window edge, page does not scroll',
    layout.wrapLeft === layout.sideRight && layout.wrapRight === layout.vw && !layout.scrolls, JSON.stringify(layout));
  await page.click('.navbar-vertical .nav-link:has(.nav-link-title:text-is("Dashboard"))');
  await page.waitForFunction(() => document.querySelector('.page-header .page-title')?.textContent.trim() === 'Dashboard', null, { timeout: 4000 }).catch(() => {});

  // The window caption, read from Windows for THIS process id only.
  const caption = execFileSync('powershell', ['-NoProfile', '-Command', `(Get-Process -Id ${app.pid}).MainWindowTitle`], { encoding: 'utf8' }).trim();
  check('window title is "Ad Astra"', caption === 'Ad Astra', `caption "${caption}"`);

  // The app must have written its start-up line to the log folder (P02-03).
  const logDir = path.join(dataFolder, 'logs');
  const logFile = fs.existsSync(logDir) ? fs.readdirSync(logDir).find((f) => f.startsWith('adastra-')) : undefined;
  const logText = logFile ? fs.readFileSync(path.join(logDir, logFile), 'utf8') : '';
  check('log file written with the start-up line', logText.includes('Ad Astra starting'), logFile ? `${logFile}, ${logText.split(/\r?\n/).filter(Boolean).length} line(s)` : 'no log file');

  check('database created and migrated at start-up', fs.existsSync(path.join(dataFolder, 'adastra.db')) && logText.includes('Database ready'), 'adastra.db present, "Database ready" logged');
  // Control for --lab-pc (P06-11): the teacher's PC does load SQLite, so "not loaded" on a lab PC is a real answer, not a blind check.
  check('the teacher\'s PC (Host role) has SQLite loaded: control for the lab-PC check', loadsModule(app.pid, 'e_sqlite3.dll'), `pid ${app.pid}`);

  // P06-07: the classroom host starts with the teacher's app (not in visual-test mode). The log names the port; the port must
  // answer over HTTPS with the certificate the data folder kept (its connection code is the pin, D-046); the certificate file
  // must exist and not be a plain PKCS#12 (DPAPI-protected).
  if (!VISUAL) {
    const portMatch = /Classroom host listening on port (\d+)/.exec(logText);
    const certFile = path.join(dataFolder, 'host-certificate.dat');
    check('classroom host: started with the app, listening, its certificate kept in the data folder',
      !!portMatch && fs.existsSync(certFile) && !/Classroom host not started/.test(logText),
      portMatch ? `port ${portMatch[1]}, certificate file ${fs.existsSync(certFile) ? fs.statSync(certFile).size + ' bytes' : 'MISSING'}` : `no "listening" line; ${(/Classroom host not started[^\n]*/.exec(logText) ?? ['no "not started" line either'])[0]}`);
    if (portMatch) {
      const https = await import('node:https');
      const answer = await new Promise((resolve) => {
        const req = https.get({ host: '127.0.0.1', port: Number(portMatch[1]), path: '/api/ping', rejectUnauthorized: false, timeout: 5000 }, (res) => {
          const fingerprint = res.socket.getPeerCertificate().fingerprint256; let body = ''; res.on('data', (c) => (body += c));
          res.on('end', () => resolve({ status: res.statusCode, body, fingerprint }));
        });
        req.on('error', (e) => resolve({ error: e.message }));
        req.on('timeout', () => { req.destroy(); resolve({ error: 'timeout' }); });
      });
      check('classroom host: answers /api/ping over HTTPS with its own certificate', answer.status === 200 && /AdAstra\.Host/.test(answer.body ?? '') && !!answer.fingerprint,
        answer.error ? `error ${answer.error}` : `status ${answer.status}, body ${answer.body}, fingerprint ${answer.fingerprint?.slice(0, 11)}...`);
      const plain = await new Promise((resolve) => {
                const req = http.get({ host: '127.0.0.1', port: Number(portMatch[1]), path: '/api/ping', timeout: 3000 }, (res) => resolve({ status: res.statusCode }));
        req.on('error', (e) => resolve({ error: e.code ?? e.message }));
        req.on('timeout', () => { req.destroy(); resolve({ error: 'timeout' }); });
      });
      check('classroom host: plain HTTP is not answered (HTTPS only, D-046)', plain.status === undefined, plain.error ? `refused (${plain.error})` : `answered ${plain.status}`);
      // Control for --lab-pc: the port listing by process id sees the host's port here, so "no port" on a lab PC means none.
      const ports = listeningPorts(app.pid);
      check('classroom host: Windows lists the host port under this process: control for the lab-PC check', ports.some((p) => p.endsWith(`:${portMatch[1]}`)), ports.join(', ') || 'none');
    }
  }

  check('start-up swept the old run folder and kept the fresh one (P03-02)',
    !fs.existsSync(oldRun) && fs.existsSync(freshRun) && logText.includes('leftover run folder'),
    `old ${fs.existsSync(oldRun) ? 'STILL THERE' : 'gone'}, fresh ${fs.existsSync(freshRun) ? 'kept' : 'GONE'}, log line ${logText.includes('leftover run folder') ? 'present' : 'missing'}`);

  // P02 bundling: Tabler CSS applied, and both bundled fonts actually loaded from the app's own files (no network).
  const assets = await page.evaluate(async () => {
    await Promise.all([document.fonts.load('400 16px Inter'), document.fonts.load('400 16px "JetBrains Mono"')]);
    const loaded = [...document.fonts].filter((f) => f.status === 'loaded').map((f) => f.family.replace(/"/g, ''));
    return { tabler: getComputedStyle(document.documentElement).getPropertyValue('--tblr-blue').trim() !== '',
      bodyFont: getComputedStyle(document.body).fontFamily, loaded: [...new Set(loaded)] };
  });
  check('Tabler CSS bundled and applied', assets.tabler, assets.tabler ? '--tblr-blue defined' : '--tblr-blue missing');
  check('Inter and JetBrains Mono loaded from bundled files', assets.loaded.includes('Inter') && assets.loaded.includes('JetBrains Mono'), `loaded: ${assets.loaded.join(', ')}; body font: ${assets.bodyFont}`);

  // P02-12 theme engine: choose each theme with the top-bar switcher (palette button -> menu row) in the real window and
  // compare what the browser computed with themes.json.
  const themesCfg = JSON.parse(fs.readFileSync(path.resolve(import.meta.dirname, '../../../design/themes/themes.json'), 'utf8'));
  let lastPicked;
  const toggle = 'header.navbar button[aria-label="Theme"]';
  // Blazor re-renders after the click's round trip to .NET, so wait (up to 3 s) for the menu to appear or go, never read at once.
  const menuBecomes = (open) => page.waitForSelector('header.navbar .dropdown-menu.show', { state: open ? 'attached' : 'detached', timeout: 3000 }).then(() => true).catch(() => false);
  const activeRow = () => page.$eval('header.navbar .dropdown-item.active', (e) => e.dataset.themeId).catch(() => null);

  // The switcher is AppDropdown's first real use: it opens, marks the current theme, and Escape / an outside click close it.
  await page.click(toggle);
  const opened = await menuBecomes(true);
  const marked = await activeRow();
  await page.keyboard.press('Escape');
  const escClosed = await menuBecomes(false);
  await page.click(toggle);
  const reopened = await menuBecomes(true);
  await page.mouse.click(683, 600);   // an empty spot below the card, inside the content area
  const outsideClosed = reopened && await menuBecomes(false);
  check('theme switcher: opens, marks the current theme, Escape and an outside click close it',
    opened && marked === themesCfg.default && escClosed && outsideClosed,
    `opened ${opened}, active row "${marked}", closed by Escape ${escClosed}, by outside click ${outsideClosed}`);

  for (const [id, t] of Object.entries(themesCfg.themes)) {
    await page.click(toggle);
    await page.click(`header.navbar [data-theme-id="${id}"]`);
    await page.mouse.move(1, 1);   // off every button: a hovered button shows Tabler's darker hover colour
    const closedAfterPick = await menuBecomes(false);
    await page.waitForFunction((want) => document.documentElement.getAttribute('data-theme') === want, id, { timeout: 5000 }).catch(() => {});
    await sleep(600);   // Tabler buttons animate colour for 0.15 s; reading earlier gives a half-way colour
    const got = await page.evaluate(() => {
      // Tabler writes colours as oklch(); paint one pixel and read it back to get plain rgb for the comparison.
      const toRgb = (c) => { const x = document.createElement('canvas').getContext('2d', { willReadFrequently: true }); x.fillStyle = c; x.fillRect(0, 0, 1, 1); const [r, g, b] = x.getImageData(0, 0, 1, 1).data; return `rgb(${r}, ${g}, ${b})`; };
      const cs = getComputedStyle(document.documentElement);
      const probe = document.body.appendChild(Object.assign(document.createElement('button'), { className: 'btn btn-primary' }));   // the Dashboard has no primary button yet
      const btn = getComputedStyle(probe);
      return { theme: document.documentElement.dataset.theme, bs: document.documentElement.dataset.bsTheme,
        primary: cs.getPropertyValue('--tblr-primary').trim(), bodyBg: cs.getPropertyValue('--tblr-body-bg').trim(),
        bodyPaint: getComputedStyle(document.body).backgroundColor, btnBg: toRgb(btn.backgroundColor), btnFg: toRgb(btn.color), probeGone: probe.remove() };
    });
    const rgb = (hex) => `rgb(${[1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16)).join(', ')})`;
    lastPicked = id;   // signed in (P04-09): the choice is saved on the ACCOUNT, not in settings.json; the restart check below proves it
    const ok = closedAfterPick && got.theme === id && got.bs === t.base && got.primary === t.semantic.primary.fill && got.bodyBg === t.vars['--tblr-body-bg']
      && got.bodyPaint === rgb(t.vars['--tblr-body-bg']) && got.btnBg === rgb(t.semantic.primary.fill) && got.btnFg === rgb(t.semantic.primary.fg) ;   // the default is never written until another theme is chosen
    check(`theme ${id} (chosen in the top-bar switcher): page colours match themes.json`, ok,
      `menu closed ${closedAfterPick}, data-theme ${got.theme}/${got.bs}, primary ${got.primary}, body ${got.bodyPaint}, button ${got.btnBg} on ${got.btnFg}`);
  }

  const shot = path.join(outDir, 'app-smoke.png');
  await page.screenshot({ path: shot });
  console.log(`      screenshot: ${shot}`);
  if (VISUAL) {
    // P02-08: the app opened the port itself (we gave it no variable), logged the mode, and switched animations off.
    check('visual-test: log says visual-test mode is on', logText.includes('Visual-test mode on'), 'log line found');
    const anim = await page.evaluate(() => { const b = document.querySelector('.navbar-vertical .nav-link'); b.style.transition = 'color 5s'; const cs = getComputedStyle(b); return [cs.transitionDuration, cs.animationName]; });
    check('visual-test: animations and transitions are off', anim[0] === '0s' && anim[1] === 'none', `transition ${anim[0]}, animation ${anim[1]}`);

    // P02-13: Monaco is bundled and follows the theme. /dev/editor exists only in visual-test mode and has its own theme <select>.
    const external = [];
    // The app's own virtual host is https://0.0.0.N (BlazorWebView); anything else would be the network.
    page.on('request', (r) => { if (!/^(https?:\/\/(0\.0\.0\.\d+|localhost|127\.0\.0\.1)[:/]|data:|blob:)/i.test(r.url())) external.push(r.url()); });
    await page.evaluate(() => window.Blazor.navigateTo('/dev/editor'));
    const loaded = await page.waitForSelector('.adastra-monaco .monaco-editor', { timeout: 20000 }).then(() => true).catch(() => false);
    check('Monaco editor loads from the bundled files', loaded, loaded ? 'editor element drawn' : 'no .monaco-editor appeared in 20 s');
    if (loaded) {
      const typed = await page.evaluate(() => document.querySelector('.adastra-monaco .view-lines')?.textContent ?? '').then((s) => s.replace(/ /g, ' '));   // Monaco draws spaces as non-breaking spaces
      check('Monaco shows the sample code (python)', typed.includes('Hello, Ad Astra'), `text "${typed.trim().slice(0, 40)}"`);
      for (const [id, t] of Object.entries(themesCfg.themes)) {
        await page.selectOption('#dev-theme', id);
        const want = t.monacoTheme;
        const ok = await page.waitForFunction((w) => document.querySelector('.adastra-monaco')?.dataset.monacoReady === w
          && document.querySelector('.adastra-monaco .monaco-editor')?.classList.contains(w), want, { timeout: 5000 }).then(() => true).catch(() => false);
        const cls = await page.evaluate(() => document.querySelector('.adastra-monaco .monaco-editor')?.className ?? '');
        check(`Monaco theme follows ${id} (${want})`, ok, `editor classes: ${cls}`);
      }
    }
    check('Monaco made no network request outside the app', external.length === 0, external.length ? external.slice(0, 3).join(', ') : 'none');

    // s11: /dev/components (visual-test mode only) triggers the components no real page uses yet. Blazor re-renders after each
    // click, so every step waits for the element instead of reading the page at once.
    await page.evaluate(() => window.Blazor.navigateTo('/dev/components'));
    await page.waitForSelector('#dev-toast-error', { timeout: 10000 });
    const toasts = () => page.locator('.toast-container .toast').count();
    const gone = (sel) => page.waitForSelector(sel, { state: 'detached', timeout: 3000 }).then(() => true).catch(() => false);
    await page.click('#dev-toast-error');
    await page.waitForSelector('.toast-container .toast', { timeout: 5000 });
    const toastText = await page.locator('.toast-container .toast').first().innerText();
    check('Toast: an error toast appears with its title and text', /Error/.test(toastText) && /Something went wrong/.test(toastText), `text "${toastText.replace(/\s+/g, ' ').slice(0, 50)}"`);
    await page.click('.toast-container .toast .btn-close');
    check('Toast: the close button removes it', await gone('.toast-container .toast'), `toasts left: ${await toasts()}`);
    await page.click('#dev-toast-success'); await page.click('#dev-toast-info');
    await page.waitForFunction(() => document.querySelectorAll('.toast-container .toast').length === 2, null, { timeout: 5000 }).catch(() => {});
    check('Toast: two toasts can show at once', (await toasts()) === 2, `toasts: ${await toasts()}`);
    await page.click('#dev-modal-open');
    const opened = await page.waitForSelector('.modal[role=dialog]', { timeout: 5000 }).then(() => true).catch(() => false);
    check('Modal: opens from a button', opened, opened ? 'dialog drawn' : 'no dialog');
    // s47 (P04-UI-03): the focus trap. Tab and Shift+Tab must never leave the dialog (the forced change-password dialog
    // depends on it). Ten presses each way cover the wrap in both directions (the dev dialog has two focusable controls).
    const insideDialog = () => page.evaluate(() => !!document.activeElement && !!document.activeElement.closest('.modal[role=dialog]'));
    let tabStayed = true, tabWhere = 'inside';
    for (let i = 0; i < 10 && tabStayed; i++) { await page.keyboard.press('Tab'); if (!(await insideDialog())) { tabStayed = false; tabWhere = `left the dialog after ${i + 1} Tab(s)`; } }
    check('Modal: Tab stays inside the dialog (focus trap)', tabStayed, tabWhere);
    let backStayed = true, backWhere = 'inside';
    for (let i = 0; i < 10 && backStayed; i++) { await page.keyboard.press('Shift+Tab'); if (!(await insideDialog())) { backStayed = false; backWhere = `left the dialog after ${i + 1} Shift+Tab(s)`; } }
    check('Modal: Shift+Tab stays inside the dialog (focus trap)', backStayed, backWhere);
    await page.keyboard.press('Escape');
    const escClosed = await gone('.modal[role=dialog]');
    check('Modal: Escape closes it', escClosed, escClosed ? 'closed' : 'still open (nothing inside the dialog has focus)');
    if (!escClosed) { await page.click('.modal .btn-close'); await gone('.modal[role=dialog]'); }
    await page.click('#dev-modal-open'); await page.waitForSelector('.modal[role=dialog]');
    await page.click('.modal .btn-close');
    check('Modal: the X button closes it', await gone('.modal[role=dialog]'), 'closed');
    const backOnOpener = await page.waitForFunction(() => document.activeElement && document.activeElement.id === 'dev-modal-open', null, { timeout: 3000 }).then(() => true).catch(() => false);
    check('Modal: closing gives focus back to the button that opened it', backOnOpener, backOnOpener ? 'focus is on "Open modal"' : `focus is on ${await page.evaluate(() => document.activeElement && (document.activeElement.id || document.activeElement.tagName))}`);
    check('Spinner and skeleton: drawn (they animate, which visual-test mode switches off)',
      (await page.locator('#dev-spinner .spinner-border[role=status]').count()) === 1 && (await page.locator('.placeholder-glow .placeholder').count()) >= 1, 'spinner + glow placeholders found');
    check('Alert: shown with its title', (await page.locator('.alert').first().innerText()).includes('Please fix the form'), 'alert text found');
    // s44 (P04-UI-01): the password field's show/hide button and strength bar, driven like a person would.
    const pwType = () => page.getAttribute('#dev-password', 'type');
    const pwActive = () => page.locator('.strength .strength-segment.active').count();
    check('Password field: starts hidden, bar empty, rules shown', (await pwType()) === 'password' && (await pwActive()) === 0 && (await page.locator('.form-hint').count()) >= 1, `type ${await pwType()}, active ${await pwActive()}`);
    await page.fill('#dev-password', 'abc');
    await page.waitForFunction(() => document.querySelectorAll('.strength .strength-segment.active').length === 1, null, { timeout: 3000 }).catch(() => {});
    check('Password field: typing "abc" fills 1 segment and says Weak', (await pwActive()) === 1 && (await page.locator('.strength-text').innerText()).trim() === 'Weak', `active ${await pwActive()}`);
    await page.fill('#dev-password', 'Abcdef1!');
    await page.waitForFunction(() => document.querySelectorAll('.strength .strength-segment.active').length === 4, null, { timeout: 3000 }).catch(() => {});
    check('Password field: a full password fills 4 segments and says Strong', (await pwActive()) === 4 && (await page.locator('.strength-text').innerText()).trim() === 'Strong', `active ${await pwActive()}`);
    await page.click('button[aria-label="Show password"]');
    await page.waitForFunction(() => document.querySelector('#dev-password')?.type === 'text', null, { timeout: 3000 }).catch(() => {});
    check('Password field: the eye button shows the password and keeps what was typed', (await pwType()) === 'text' && (await page.inputValue('#dev-password')) === 'Abcdef1!' && (await page.locator('button[aria-label="Hide password"]').count()) === 1, `type ${await pwType()}`);
    await page.click('button[aria-label="Hide password"]');
    await page.waitForFunction(() => document.querySelector('#dev-password')?.type === 'password', null, { timeout: 3000 }).catch(() => {});
    check('Password field: clicking again hides it', (await pwType()) === 'password', `type ${await pwType()}`);
    // s71 (P05-UI-01): tabs, segmented control, number input. No Tabler JS (D-029): every behaviour here is C#, so it is driven
    // like a person would and read back from the bound value the page prints.
    const textOf = (sel) => page.locator(sel).innerText().then((t) => t.trim());
    const waitText = (sel, want) => page.waitForFunction(([s, w]) => document.querySelector(s)?.textContent.trim() === w, [sel, want], { timeout: 3000 }).then(() => true).catch(() => false);
    const focused = () => page.evaluate(() => { const a = document.activeElement; return a ? (a.dataset.tab ?? a.dataset.value ?? a.id ?? a.getAttribute('role') ?? a.tagName) : 'none'; });
    await page.click('#dev-tabs [data-tab="starter"]');
    check('Tabs: a click chooses the tab and marks it selected', (await waitText('#dev-tab-value', 'starter')) && (await page.getAttribute('#dev-tabs [data-tab="starter"]', 'aria-selected')) === 'true', `chosen "${await textOf('#dev-tab-value')}"`);
    await page.keyboard.press('ArrowRight');
    const tabRight = await waitText('#dev-tab-value', 'tests');
    await page.keyboard.press('ArrowRight');
    const tabWrap = await waitText('#dev-tab-value', 'statement');
    check('Tabs: ArrowRight moves on, skips the disabled tab, wraps to the first, and focus follows', tabRight && tabWrap && (await focused()) === 'statement', `chosen "${await textOf('#dev-tab-value')}", focus on ${await focused()}`);
    await page.keyboard.press('Tab');
    const afterTab = await page.evaluate(() => document.activeElement?.getAttribute('role'));
    check('Tabs: only the chosen tab is a Tab stop (Tab leaves the tab list for the panel)', afterTab === 'tabpanel', `focus on role ${afterTab}`);
    await page.click('#dev-seg [data-value="assignment"]');
    check('Segmented control: a click chooses the value (aria-checked)', (await waitText('#dev-seg-value', 'assignment')) && (await page.getAttribute('#dev-seg [data-value="assignment"]', 'aria-checked')) === 'true', `mode "${await textOf('#dev-seg-value')}"`);
    await page.keyboard.press('ArrowRight');
    check('Segmented control: ArrowRight skips the disabled Exam, wraps to Practice, and focus follows', (await waitText('#dev-seg-value', 'practice')) && (await focused()) === 'practice', `mode "${await textOf('#dev-seg-value')}", focus on ${await focused()}`);
    const incBtn = '.number-input:has(#dev-num) button[data-bs-number-input-action="increment"]';
    const decBtn = '.number-input:has(#dev-num) button[data-bs-number-input-action="decrement"]';
    for (let i = 0; i < 3; i++) await page.click(incBtn);
    const atMax = await waitText('#dev-num-value', '5');
    check('Number input: the plus button steps up to the maximum and then turns off', atMax && (await page.inputValue('#dev-num')) === '5' && (await page.isDisabled(incBtn)), `value ${await textOf('#dev-num-value')}, field "${await page.inputValue('#dev-num')}", plus off ${await page.isDisabled(incBtn)}`);
    await page.click(decBtn);
    check('Number input: the minus button steps down and the plus button comes back', (await waitText('#dev-num-value', '4')) && !(await page.isDisabled(incBtn)), `value ${await textOf('#dev-num-value')}`);
    await page.fill('#dev-num', '99'); await page.keyboard.press('Tab');
    check('Number input: a typed number above the maximum is kept at the maximum', (await waitText('#dev-num-value', '5')) && (await page.inputValue('#dev-num')) === '5', `value ${await textOf('#dev-num-value')}, field "${await page.inputValue('#dev-num')}"`);
    await page.fill('#dev-num', 'abc'); await page.keyboard.press('Tab');
    const backAfterText = await page.waitForFunction(() => document.querySelector('#dev-num')?.value === '5', null, { timeout: 3000 }).then(() => true).catch(() => false);
    check('Number input: text that is not a number puts the last value back', backAfterText && (await textOf('#dev-num-value')) === '5', `field "${await page.inputValue('#dev-num')}", value ${await textOf('#dev-num-value')}`);
    await page.fill('#dev-num', ''); await page.keyboard.press('Tab');
    check('Number input: an emptied field means no value', await waitText('#dev-num-value', 'none'), `value ${await textOf('#dev-num-value')}`);
    await page.focus('#dev-num'); await page.keyboard.press('ArrowUp');
    check('Number input: ArrowUp on an empty field starts at the minimum', await waitText('#dev-num-value', '1'), `value ${await textOf('#dev-num-value')}`);
    await page.keyboard.press('ArrowUp'); await page.keyboard.press('ArrowUp');
    await page.keyboard.press('ArrowDown');
    check('Number input: ArrowUp / ArrowDown step from the keyboard', await waitText('#dev-num-value', '2'), `value ${await textOf('#dev-num-value')}`);
    await page.fill('#dev-num', '0'); await page.keyboard.press('Enter');
    const minAfterEnter = await page.waitForFunction(() => document.querySelector('#dev-num')?.value === '1', null, { timeout: 3000 }).then(() => true).catch(() => false);
    check('Number input: Enter takes typed text (0 kept at the minimum 1) and the field keeps focus', minAfterEnter && (await textOf('#dev-num-value')) === '1' && (await focused()) === 'dev-num', `field "${await page.inputValue('#dev-num')}", value ${await textOf('#dev-num-value')}, focus on ${await focused()}`);
    // s12: the real Toolchains page asks IToolchainService about this PC (no fake data): five rows, each Ready or Missing.
    await page.evaluate(() => window.Blazor.navigateTo('/toolchains'));
    const rowsOk = await page.waitForFunction(() => document.querySelectorAll('tr[data-language]').length === 5, null, { timeout: 60000 }).then(() => true).catch(() => false);
    const toolRows = rowsOk ? await page.$$eval('tr[data-language]', (trs) => trs.map((tr) => [...tr.children].map((c) => c.innerText.replace(/\s+/g, ' ').trim()).join(' | '))) : [];
    check('Toolchains page: five languages listed, each Ready or Missing', rowsOk && toolRows.every((r) => /Ready|Missing/.test(r)), toolRows.join(' // ') || 'no rows appeared in 60 s');
    check('Toolchains page: breadcrumb says System / Toolchains and no sidebar row is active',
      (await page.locator('.breadcrumb').innerText()).replace(/\s+/g, ' ').includes('System') && (await page.locator('.navbar-vertical .nav-item.active').count()) === 0, 'breadcrumb + sidebar checked');
    // UI-15: an unknown address shows the Not Found page (no shell), and its button leads back to the Dashboard.
    await page.evaluate(() => window.Blazor.navigateTo('/no-such-page'));
    const nf = await page.waitForFunction(() => document.querySelector('.empty-title')?.textContent.trim() === 'This page was not found', null, { timeout: 5000 }).then(() => true).catch(() => false);
    check('Not Found page: an unknown address shows it, without the shell', nf && (await page.locator('.navbar-vertical').count()) === 0, nf ? 'title shown, no sidebar' : 'page not shown');
    await page.click('a.btn:has-text("Take me home")');
    const home = await page.waitForFunction(() => document.querySelector('.page-header .page-title')?.textContent.trim() === 'Dashboard', null, { timeout: 5000 }).then(() => true).catch(() => false);
    check('Not Found page: "Take me home" opens the Dashboard', home, home ? 'Dashboard shown' : 'still on the error page');
    await page.evaluate(() => window.Blazor.navigateTo('/toolchains'));
    await page.waitForFunction(() => document.querySelectorAll('tr[data-language]').length === 5, null, { timeout: 60000 }).catch(() => {});
    await page.click('#toolchains-check');
    check('Toolchains page: "Check again" keeps the five rows', (await page.waitForFunction(() => document.querySelectorAll('tr[data-language]').length === 5, null, { timeout: 60000 }).then(() => true).catch(() => false)), 'rows after re-check');
    await page.screenshot({ path: path.join(outDir, 'dev-components.png') });
    console.log(`      screenshot: ${path.join(outDir, 'dev-components.png')}`);
  } else if (!EXPECT_CLOSED) {
    const anim = await page.evaluate(() => { const b = document.querySelector('.navbar-vertical .nav-link'); b.style.transition = 'color 5s'; return getComputedStyle(b).transitionDuration; });
    check('normal mode: transitions are NOT disabled (the check above can fail)', anim === '5s', `transition ${anim}`);
  }
  await browser.close();

  // P02-12: the saved theme survives a restart. Stop this copy, start a new one on the same data folder, and the page
  // must open in the last theme picked (not the default, so the check can fail). Since P04-09 that choice lives on the signed-in account;
  // the new copy opens /login, attach() signs in again and the account's theme must be applied.
  const savedId = lastPicked;
  try { execFileSync('taskkill', ['/PID', String(app.pid), '/T', '/F'], { stdio: 'ignore' }); } catch { /* already gone */ }
  for (let i = 0; i < 20; i++) { try { await fetch(`http://127.0.0.1:${PORT}/json/version`); await sleep(500); } catch { break; } }   // wait for the port to close
  app = launch();
  const again = await attach();
  const after = await again.page.waitForFunction((w) => document.documentElement.getAttribute('data-theme') === w, savedId, { timeout: 10000 })
    .then(() => savedId).catch(() => again.page.evaluate(() => document.documentElement.getAttribute('data-theme')));
  check('theme choice survives an app restart', savedId !== themesCfg.default && after === savedId, `saved "${savedId}", after restart "${after}"`);

  // s87 (s86 code review #1): a student who signs in lands on "/" and sees the neutral placeholder, not the red refusal. A made-up
  // student-only account is written into this run's throwaway database with the seeded administrator's password hash (so it signs in
  // with the same placeholder password; never a real account), then the administrator signs out and the student signs in like a person.
  {
    const p = again.page;
    const db = new DatabaseSync(path.join(dataFolder, 'adastra.db'));
    const hash = db.prepare('SELECT PasswordHash FROM Users WHERE Username = ?').get(ACCOUNT.user).PasswordHash;
    const learnerId = Number(db.prepare("INSERT INTO Users (Username, DisplayName, PasswordHash, MustChangePassword, Status, FailedSignIns, CreatedUtc) VALUES ('smoke.learner', 'Smoke Learner', ?, 0, 'Active', 0, '2026-12-01 00:00:00')").run(hash).lastInsertRowid);
    db.prepare("INSERT INTO UserRoles (UserId, Role) VALUES (?, 'Student')").run(learnerId);
    db.close();
    await p.click('button[aria-label="Sign out"]');
    const atLogin = await p.waitForSelector('#login-username', { timeout: 8000 }).then(() => true).catch(() => false);
    if (atLogin) {
      await p.fill('#login-username', 'smoke.learner');
      await p.fill('#login-password', ACCOUNT.password);
      await p.press('#login-password', 'Enter');
    }
    const placeholder = await p.waitForFunction(() => document.querySelector('.empty-title')?.textContent.trim() === 'Your assessments are not here yet', null, { timeout: 20000 })
      .then(() => true).catch(() => false);
    const refusals = await p.locator('.alert-danger').count();
    check('Student sign-in: "/" shows the neutral student placeholder, not the red "not allowed" notice, and no dashboard figures',
      atLogin && placeholder && refusals === 0 && (await p.locator('.card .h1, table').count()) === 0,
      `login ${atLogin}, placeholder ${placeholder}, red notices ${refusals}`);
  }
  await again.browser.close();
  } // end of the attach branch
  if (results.some((r) => !r.ok)) failed = new Error(results.filter((r) => !r.ok).map((r) => r.name).join('; '));
} catch (e) {
  failed = e;
} finally {
  try { execFileSync('taskkill', ['/PID', String(app.pid), '/T', '/F'], { stdio: 'ignore' }); } catch { /* already gone */ }
  if (hostCopy) try { execFileSync('taskkill', ['/PID', String(hostCopy.proc.pid), '/T', '/F'], { stdio: 'ignore' }); } catch { /* already gone */ }
  for (const d of [profile, dataFolder, hostCopy?.dataFolder, hostCopy?.profile].filter(Boolean)) { try { fs.rmSync(d, { recursive: true, force: true }); } catch { /* still locked: harmless temp folder */ } }
}
if (failed) { console.error('APP SMOKE FAILED:', failed.message); process.exit(1); }
console.log('APP SMOKE OK');
