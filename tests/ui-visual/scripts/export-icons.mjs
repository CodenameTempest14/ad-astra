// Export the Ad Astra logo masters to PNG sizes and a multi-resolution .ico (P01-02).
// Usage: cd tests/ui-visual && npm run export-icons
//
// 16 px comes from the pixel-grid master (every shape on whole pixels, no anti-alias blur; owner request
// 2026-12-01 s03), 32 px from the small-size master (heavier strokes), 48 and 256 px from the main master.
// Chromium (already installed for Playwright) renders the SVG; the .ico is assembled here by hand:
// an ICO file is a small header + one directory entry per image + the PNG bytes (PNG-in-ICO, Windows Vista+).
import { chromium } from '@playwright/test';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..', '..');
const srcDir = path.join(root, 'assets', 'branding', 'source');
const outDir = path.join(root, 'assets', 'branding', 'exports');
fs.mkdirSync(outDir, { recursive: true });

const SIZES = [
  { px: 16, master: 'ad-astra-icon-16.svg' },
  { px: 32, master: 'ad-astra-icon-small.svg' },
  { px: 48, master: 'ad-astra-icon-master.svg' },
  { px: 256, master: 'ad-astra-icon-master.svg' },
];

const browser = await chromium.launch();
const page = await browser.newPage();
const pngs = [];
for (const { px, master } of SIZES) {
  const svg = fs.readFileSync(path.join(srcDir, master), 'utf8');
  await page.setViewportSize({ width: px, height: px });
  // Inline the SVG scaled to exactly px x px, transparent page background.
  await page.setContent(
    `<html><body style="margin:0;background:transparent"><div style="width:${px}px;height:${px}px">` +
      svg.replace(/width="256" height="256"/, `width="${px}" height="${px}"`) +
      `</div></body></html>`
  );
  const buf = await page.screenshot({ omitBackground: true, clip: { x: 0, y: 0, width: px, height: px } });
  const file = path.join(outDir, `ad-astra-${px}.png`);
  fs.writeFileSync(file, buf);
  pngs.push({ px, buf });
  console.log(`wrote ${path.relative(root, file)} (${buf.length} bytes, from ${master})`);
}
await browser.close();

// --- build the .ico ---
const header = Buffer.alloc(6);
header.writeUInt16LE(0, 0); // reserved
header.writeUInt16LE(1, 2); // type 1 = icon
header.writeUInt16LE(pngs.length, 4);
const entries = [];
let offset = 6 + 16 * pngs.length;
for (const { px, buf } of pngs) {
  const e = Buffer.alloc(16);
  e.writeUInt8(px >= 256 ? 0 : px, 0); // width (0 means 256)
  e.writeUInt8(px >= 256 ? 0 : px, 1); // height
  e.writeUInt8(0, 2); // palette colours
  e.writeUInt8(0, 3); // reserved
  e.writeUInt16LE(1, 4); // colour planes
  e.writeUInt16LE(32, 6); // bits per pixel
  e.writeUInt32LE(buf.length, 8); // image size
  e.writeUInt32LE(offset, 12); // image offset
  offset += buf.length;
  entries.push(e);
}
const ico = Buffer.concat([header, ...entries, ...pngs.map((p) => p.buf)]);
const icoFile = path.join(outDir, 'ad-astra.ico');
fs.writeFileSync(icoFile, ico);
console.log(`wrote ${path.relative(root, icoFile)} (${ico.length} bytes, ${pngs.length} images)`);
