// Side-by-side + diff of a template image against a screenshot of the implementation (P01-19, plan 3.5).
//
// CLI (from tests/ui-visual):
//   npm run compare -- <template.png> <actual.png> [--out <dir>] [--threshold 0.1] [--max-mismatch 0.5]
// Writes <dir>/side-by-side.png, <dir>/diff.png and <dir>/result.json, prints the result, and exits
// 0 on "Match" and 1 on "Mismatch" (so a script or hook can use the exit code as the UI-GATE).
//
// How a pixel is judged: it differs when any colour or alpha channel is more than `threshold` x 255 away from
// the template (default 0.1 = 25 of 255), which ignores anti-aliasing noise but catches a changed colour,
// a moved edge or missing text. The verdict is "Match" only if the images are the same size AND the share
// of differing pixels is at most `maxMismatchPct` (default 0.5 %). Images of different sizes are never
// resized; that is always a Mismatch, because a resized screenshot hides layout errors.
//
// Local limit (s44, owner yes): the page-wide share cannot see a small element drawn wrong (square avatars drawn round moved
// 0.06 % of a page and still passed). The image is also cut into `tile` x `tile` pixel tiles (default 32); a tile with more than
// `maxTilePx` differing pixels (default 40, about 4 %) is a Mismatch whatever the page-wide share is. Scattered noise stays
// below it; one wrong shape does not. `maxTilePx: Infinity` switches it off (only for tests of the page-wide rule).
import { chromium } from '@playwright/test';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

export async function compareImages(templatePath, actualPath, opts = {}) {
  const { outDir = path.join(path.dirname(actualPath), 'compare'), threshold = 0.1, maxMismatchPct = 0.5, tile = 32, maxTilePx = 40 } = opts;
  const toB64 = (p) => fs.readFileSync(p).toString('base64');
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage();
    const out = await page.evaluate(async ({ a64, b64, threshold, tile }) => {
      const load = (b) => new Promise((res, rej) => { const i = new Image(); i.onload = () => res(i); i.onerror = rej; i.src = 'data:image/png;base64,' + b; });
      const [ia, ib] = [await load(a64), await load(b64)];
      const px = (img) => { const c = document.createElement('canvas'); c.width = img.width; c.height = img.height;
        const x = c.getContext('2d'); x.drawImage(img, 0, 0); return { c, d: x.getImageData(0, 0, img.width, img.height) }; };
      const A = px(ia), B = px(ib);
      const sameSize = ia.width === ib.width && ia.height === ib.height;
      let mismatch = 0, diffUrl = null, worstTile = 0, worstAt = null;
      if (sameSize) {
        const lim = threshold * 255, w = ia.width, h = ia.height;
        const tilesX = Math.ceil(w / tile), tiles = new Uint32Array(tilesX * Math.ceil(h / tile));
        const dc = document.createElement('canvas'); dc.width = w; dc.height = h;
        const dx = dc.getContext('2d'); const dd = dx.createImageData(w, h);
        for (let i = 0; i < A.d.data.length; i += 4) {
          const diff = Math.max(Math.abs(A.d.data[i] - B.d.data[i]), Math.abs(A.d.data[i + 1] - B.d.data[i + 1]),
                                Math.abs(A.d.data[i + 2] - B.d.data[i + 2]), Math.abs(A.d.data[i + 3] - B.d.data[i + 3]));
          if (diff > lim) { mismatch++; const p = i / 4, t = Math.floor(Math.floor(p / w) / tile) * tilesX + Math.floor((p % w) / tile); tiles[t]++; dd.data[i] = 255; dd.data[i + 1] = 0; dd.data[i + 2] = 80; dd.data[i + 3] = 255; }
          else { const g = (A.d.data[i] + A.d.data[i + 1] + A.d.data[i + 2]) / 3 * 0.35; dd.data[i] = dd.data[i + 1] = dd.data[i + 2] = g; dd.data[i + 3] = 255; }
        }
        for (let t = 0; t < tiles.length; t++) if (tiles[t] > worstTile) { worstTile = tiles[t]; worstAt = { x: (t % tilesX) * tile, y: Math.floor(t / tilesX) * tile }; }
        dx.putImageData(dd, 0, 0); diffUrl = dc.toDataURL('image/png');
      }
      // Side-by-side sheet: template | actual | diff, each under a label.
      const panels = [['Template', A.c], ['Implementation', B.c]];
      if (diffUrl) { const dimg = await load(diffUrl.split(',')[1]); const c = document.createElement('canvas'); c.width = dimg.width; c.height = dimg.height; c.getContext('2d').drawImage(dimg, 0, 0); panels.push([`Diff (${mismatch} px)`, c]); }
      const gap = 16, head = 28;
      const W = panels.reduce((s, p) => s + p[1].width, 0) + gap * (panels.length + 1);
      const H = Math.max(...panels.map((p) => p[1].height)) + head + gap * 2;
      const sheet = document.createElement('canvas'); sheet.width = W; sheet.height = H;
      const sx = sheet.getContext('2d'); sx.fillStyle = '#10151f'; sx.fillRect(0, 0, W, H);
      sx.font = '16px sans-serif'; sx.fillStyle = '#e6edf7'; let x = gap;
      for (const [label, c] of panels) { sx.fillText(label, x, 20); sx.drawImage(c, x, head + gap / 2); sx.strokeStyle = '#5b6b86'; sx.strokeRect(x - 0.5, head + gap / 2 - 0.5, c.width + 1, c.height + 1); x += c.width + gap; }
      return { sameSize, w: [ia.width, ia.height], w2: [ib.width, ib.height], mismatch, worstTile, worstAt, diffUrl, sheetUrl: sheet.toDataURL('image/png') };
    }, { a64: toB64(templatePath), b64: toB64(actualPath), threshold, tile });

    fs.mkdirSync(outDir, { recursive: true });
    fs.writeFileSync(path.join(outDir, 'side-by-side.png'), Buffer.from(out.sheetUrl.split(',')[1], 'base64'));
    if (out.diffUrl) fs.writeFileSync(path.join(outDir, 'diff.png'), Buffer.from(out.diffUrl.split(',')[1], 'base64'));
    const totalPixels = out.sameSize ? out.w[0] * out.w[1] : null;
    const mismatchPct = out.sameSize ? Math.round((out.mismatch * 100 / totalPixels) * 10000) / 10000 : null;
    const localFail = out.sameSize && out.worstTile > maxTilePx;
    const verdict = out.sameSize && mismatchPct <= maxMismatchPct && !localFail ? 'Match' : 'Mismatch';
    const reason = localFail ? `${out.worstTile} px differ inside one ${tile}x${tile} tile at (${out.worstAt.x}, ${out.worstAt.y}); at most ${maxTilePx} are allowed (a small element is drawn differently)` : undefined;
    const result = { verdict, template: templatePath, actual: actualPath, sameSize: out.sameSize, templateSize: out.w.join('x'),
      actualSize: out.w2.join('x'), totalPixels, mismatchPixels: out.sameSize ? out.mismatch : null, mismatchPct, worstTilePixels: out.sameSize ? out.worstTile : null, worstTileAt: out.sameSize ? out.worstAt : null, tile, maxTilePx, reason, threshold, maxMismatchPct, outDir };
    fs.writeFileSync(path.join(outDir, 'result.json'), JSON.stringify(result, null, 2) + '\n');
    return result;
  } finally { await browser.close(); }
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const args = process.argv.slice(2);
  const flag = (n, d) => { const i = args.indexOf(n); return i >= 0 ? args.splice(i, 2)[1] : d; };
  const outDir = flag('--out'), threshold = Number(flag('--threshold', 0.1)), maxMismatchPct = Number(flag('--max-mismatch', 0.5));
  const [tpl, act] = args;
  if (!tpl || !act) { console.error('Usage: npm run compare -- <template.png> <actual.png> [--out dir] [--threshold 0.1] [--max-mismatch 0.5]'); process.exit(2); }
  const r = await compareImages(tpl, act, { outDir, threshold, maxMismatchPct });
  console.log(`${r.verdict}: ${r.sameSize ? `${r.mismatchPixels} of ${r.totalPixels} px differ (${r.mismatchPct}%, allowed ${r.maxMismatchPct}%; worst tile ${r.worstTilePixels} px, allowed ${r.maxTilePx})${r.reason ? ' - ' + r.reason : ''}` : `sizes differ (template ${r.templateSize}, actual ${r.actualSize})`}\nSheet: ${path.join(r.outDir, 'side-by-side.png')}`);
  process.exit(r.verdict === 'Match' ? 0 : 1);
}
