// Tests for compare.mjs (P01-19). Run: cd tests/ui-visual && npm run test-compare
// Every expected number here is worked out by hand from how the fixture images are drawn.
import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { chromium } from '@playwright/test';
import { compareImages } from './compare.mjs';

const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'adastra-compare-'));
const browser = await chromium.launch();

// Draw a w x h PNG filled with `bg`, plus optional squares {x,y,size,color}.
async function makePng(name, w, h, bg, squares = []) {
  const page = await browser.newPage({ viewport: { width: w, height: h } });
  await page.setContent(`<body style="margin:0"><canvas id=c width=${w} height=${h}></canvas></body>`);
  await page.evaluate(({ w, h, bg, squares }) => {
    const ctx = document.getElementById('c').getContext('2d');
    ctx.fillStyle = bg; ctx.fillRect(0, 0, w, h);
    for (const s of squares) { ctx.fillStyle = s.color; ctx.fillRect(s.x, s.y, s.size, s.size); }
  }, { w, h, bg, squares });
  const file = path.join(tmp, name);
  fs.writeFileSync(file, await page.locator('#c').screenshot({ omitBackground: true }));
  await page.close();
  return file;
}

test.after(async () => { await browser.close(); fs.rmSync(tmp, { recursive: true, force: true }); });

test('identical images: Match, 0 differing pixels', async () => {
  const a = await makePng('a.png', 100, 100, '#223344');
  const b = await makePng('b.png', 100, 100, '#223344');
  const r = await compareImages(a, b, { outDir: path.join(tmp, 'o1') });
  assert.equal(r.verdict, 'Match');
  assert.equal(r.mismatchPixels, 0);
  assert.equal(r.sameSize, true);
});

test('a 10x10 red square on one image: Mismatch, exactly 100 of 10000 pixels (1%)', async () => {
  const a = await makePng('c.png', 100, 100, '#223344');
  const b = await makePng('d.png', 100, 100, '#223344', [{ x: 20, y: 30, size: 10, color: '#ff0000' }]);
  const r = await compareImages(a, b, { outDir: path.join(tmp, 'o2'), maxMismatchPct: 0.5 });
  assert.equal(r.mismatchPixels, 100);
  assert.equal(r.totalPixels, 10000);
  assert.equal(r.mismatchPct, 1);
  assert.equal(r.verdict, 'Mismatch'); // 1% is above the 0.5% allowance
  assert.ok(fs.existsSync(path.join(tmp, 'o2', 'side-by-side.png')));
  assert.ok(fs.existsSync(path.join(tmp, 'o2', 'diff.png')));
});

test('the same 1% difference passes when the allowance is 2%', async () => {
  const a = await makePng('e.png', 100, 100, '#223344');
  const b = await makePng('f.png', 100, 100, '#223344', [{ x: 0, y: 0, size: 10, color: '#ffffff' }]);
  const r = await compareImages(a, b, { outDir: path.join(tmp, 'o3'), maxMismatchPct: 2 });
  assert.equal(r.mismatchPixels, 100);
  assert.equal(r.verdict, 'Match');
});

test('a tiny colour change below the threshold is ignored (anti-aliasing noise)', async () => {
  const a = await makePng('g.png', 50, 50, '#223344');
  const b = await makePng('h.png', 50, 50, '#233445'); // each channel differs by 1 of 255
  const r = await compareImages(a, b, { outDir: path.join(tmp, 'o4') });
  assert.equal(r.mismatchPixels, 0);
  assert.equal(r.verdict, 'Match');
});

test('different sizes: always Mismatch, never silently resized', async () => {
  const a = await makePng('i.png', 100, 100, '#223344');
  const b = await makePng('j.png', 100, 120, '#223344');
  const r = await compareImages(a, b, { outDir: path.join(tmp, 'o5') });
  assert.equal(r.sameSize, false);
  assert.equal(r.verdict, 'Mismatch');
});
