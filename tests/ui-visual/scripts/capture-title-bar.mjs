// P02-OPEN-08: captures the REAL native title bar of the running app in a dark and a light theme, as the template
// images for `shell-title-bar` (D-031: the bar is the native Windows one, so its template is a screenshot, checked by eye).
//
// Build first (dotnet build AdAstra.slnx), then from tests/ui-visual:  npm run capture-title-bar
// Reads only the app's own window (PrintWindow), not the desktop. Starts its own copy of the app with temporary data
// and stops only that copy.
import { chromium } from '@playwright/test';
import { spawn, execFileSync } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..', '..');
const exe = path.join(root, 'src', 'AdAstra.Desktop', 'bin', 'Debug', 'net10.0-windows10.0.17763.0', 'AdAstra.exe');
const outDir = path.join(root, 'design', 'templates', 'sections', 'shell-title-bar', 'candidates', 'ad-astra-native-screenshot');
const PORT = 9334;
if (!fs.existsSync(exe)) { console.error(`Build first: ${exe} not found`); process.exit(2); }
fs.mkdirSync(outDir, { recursive: true });

const profile = fs.mkdtempSync(path.join(os.tmpdir(), 'adastra-wv2-'));
const dataFolder = fs.mkdtempSync(path.join(os.tmpdir(), 'adastra-data-'));
const env = { ...process.env, ADASTRA_DATA_FOLDER: dataFolder, WEBVIEW2_USER_DATA_FOLDER: profile };
// A normal start (no --visual-test): that mode makes the window non-resizable, which hides minimise and maximise.
// The debug port is opened for this run only, through the environment variable, on localhost.
env.WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS = `--remote-debugging-port=${PORT}`;
const app = spawn(exe, [], { env, stdio: 'ignore' });
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

// PowerShell: ask Windows to paint ONLY this app's window (PrintWindow on its own handle) into a bitmap and keep the top
// strip. Nothing else on the screen is read, and no window is brought to the front.
const ps1 = path.join(os.tmpdir(), 'adastra-grab-titlebar.ps1');
fs.writeFileSync(ps1, `
param([int]$ProcessId, [string]$Out, [int]$Height)
Add-Type -AssemblyName System.Drawing
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class Win {
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
}
"@
[Win]::SetProcessDPIAware() | Out-Null
$h = (Get-Process -Id $ProcessId).MainWindowHandle
$r = New-Object Win+RECT
[Win]::GetWindowRect($h, [ref]$r) | Out-Null
$w = $r.R - $r.L; $full = $r.B - $r.T
$bmp = New-Object System.Drawing.Bitmap $w, $full
$g = [System.Drawing.Graphics]::FromImage($bmp)
$dc = $g.GetHdc()
[Win]::PrintWindow($h, $dc, 2) | Out-Null     # 2 = PW_RENDERFULLCONTENT
$g.ReleaseHdc($dc); $g.Dispose()
$crop = $bmp.Clone((New-Object System.Drawing.Rectangle 0, 0, $w, $Height), $bmp.PixelFormat)
$crop.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png)
"$w x $Height (window $w x $full)"
`);

try {
  let up = false;
  for (let i = 0; i < 60 && !up; i++) { try { up = (await fetch(`http://127.0.0.1:${PORT}/json/version`)).ok; } catch { await sleep(500); } }
  if (!up) throw new Error(`debug port ${PORT} never opened`);
  const browser = await chromium.connectOverCDP(`http://127.0.0.1:${PORT}`);
  let page = null;
  for (let i = 0; i < 40 && !page; i++) {
    for (const p of browser.contexts().flatMap((c) => c.pages())) if (await p.$('#theme').catch(() => null)) { page = p; break; }
    if (!page) await sleep(500);
  }
  if (!page) throw new Error('no page with the theme select (the Blazor root never rendered)');

  for (const [themeId, name] of [['astra-dark', 'dark'], ['astra-light', 'light']]) {
    await page.selectOption('#theme', themeId);
    await sleep(800);   // let Windows repaint the caption
    const file = path.join(outDir, `default__${name}__1366x768.png`);
    const info = execFileSync('powershell', ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', ps1, '-ProcessId', String(app.pid), '-Out', file, '-Height', '40'], { encoding: 'utf8' }).trim();
    console.log(`${themeId}: ${path.relative(root, file)}  (${info})`);
  }
  await browser.close().catch(() => {});
} finally {
  try { execFileSync('taskkill', ['/PID', String(app.pid), '/T', '/F'], { stdio: 'ignore' }); } catch { /* already gone */ }
  await sleep(1000);
  for (const d of [profile, dataFolder]) { try { fs.rmSync(d, { recursive: true, force: true }); } catch { /* still locked: harmless temp folder */ } }
}
