// s61: the focus ring of a show/hide password field must surround the WHOLE field (input + eye button), not only the input.
// Starts the real app on a throwaway data folder, focuses #login-password, checks the ring is on the input group and that its box
// covers the eye button, in every theme, and saves a close-up of each theme.   Build first, run: npm run app-focus-ring
import { chromium } from '@playwright/test';
import { spawn, execFileSync } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..', '..');
const exe = path.join(root, 'src', 'AdAstra.Desktop', 'bin', 'Debug', 'net10.0-windows10.0.17763.0', 'AdAstra.exe');
const PORT = 9335;
const outDir = path.join(os.tmpdir(), 'ad-astra-focus-ring');
fs.mkdirSync(outDir, { recursive: true });
const profile = fs.mkdtempSync(path.join(os.tmpdir(), 'adastra-wv2-'));
const dataFolder = fs.mkdtempSync(path.join(os.tmpdir(), 'adastra-data-'));
execFileSync('dotnet', ['run', '--project', path.join(root, 'tools', 'seed-account'), '--', dataFolder, 'smoke.admin', 'Smoke-Test-2026!'], { stdio: 'ignore' });
const themes = JSON.parse(fs.readFileSync(path.join(root, 'design', 'themes', 'themes.json'), 'utf8')).themes;
const themeIds = Array.isArray(themes) ? themes.map((t) => t.id) : Object.keys(themes);
const app = spawn(exe, [], { env: { ...process.env, ADASTRA_DATA_FOLDER: dataFolder, WEBVIEW2_USER_DATA_FOLDER: profile, WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS: `--remote-debugging-port=${PORT}` }, stdio: 'ignore' });
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
let bad = 0;
try {
  for (let i = 0; i < 60; i++) { try { if ((await fetch(`http://127.0.0.1:${PORT}/json/version`)).ok) break; } catch { await sleep(500); } }
  const browser = await chromium.connectOverCDP(`http://127.0.0.1:${PORT}`);
  let page = null;
  for (let i = 0; i < 40 && !page; i++) { for (const p of browser.contexts().flatMap((c) => c.pages())) if (await p.$('#login-password').catch(() => null)) page = p; if (!page) await sleep(500); }
  if (!page) throw new Error('sign-in page never rendered');
  for (const theme of themeIds) {
    await page.evaluate((t) => document.documentElement.setAttribute('data-theme', t), theme);
    await page.focus('#login-password');
    await sleep(200);
    const r = await page.evaluate(() => {
      const group = document.querySelector('#login-password').closest('.input-group');
      const input = document.querySelector('#login-password');
      const eye = group.querySelector('button');
      const g = getComputedStyle(group), i = getComputedStyle(input);
      const gb = group.getBoundingClientRect(), eb = eye.getBoundingClientRect();
      return { groupOutline: g.outlineStyle, groupWidth: g.outlineWidth, inputOutline: i.outlineStyle, coversEye: gb.right >= eb.right - 0.5 };
    });
    const ok = r.groupOutline === 'solid' && r.groupWidth === '2px' && r.inputOutline === 'none' && r.coversEye;
    if (!ok) bad++;
    console.log(`${ok ? 'PASS' : 'FAIL'}  ${theme}: ring on group=${r.groupOutline} ${r.groupWidth}, input ring=${r.inputOutline}, group reaches the eye=${r.coversEye}`);
    const box = await page.locator('#login-password').locator('xpath=ancestor::div[contains(@class,"mb-3")]').boundingBox();
    await page.screenshot({ path: path.join(outDir, `${theme}.png`), clip: { x: box.x - 12, y: box.y - 12, width: box.width + 24, height: box.height + 24 } });
  }
  console.log(`close-ups: ${outDir}`);
} finally { app.kill(); }
process.exit(bad ? 1 : 0);
