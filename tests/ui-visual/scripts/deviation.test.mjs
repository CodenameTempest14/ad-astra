// Tests for judgeVerdict (s35): an Acceptable deviation must carry a pixel cap, so a later, bigger difference on the same
// element and theme is a Mismatch again instead of being waved through. Run: cd tests/ui-visual && npm run test-deviation
import test from 'node:test';
import assert from 'node:assert/strict';
import { judgeVerdict } from './lib/ui-gate.mjs';

const capped = { reason: 'machine rendering changed (s33 evidence)', maxPixels: 10581 };

test('a Match stays a Match, with or without a deviation entry', () => {
  assert.deepEqual(judgeVerdict({ verdict: 'Match', mismatchPixels: 12 }, undefined), { verdict: 'Match' });
  assert.deepEqual(judgeVerdict({ verdict: 'Match', mismatchPixels: 12 }, capped), { verdict: 'Match' });
});

test('a Mismatch without a deviation entry is a Mismatch', () => {
  assert.deepEqual(judgeVerdict({ verdict: 'Mismatch', mismatchPixels: 9000 }, undefined), { verdict: 'Mismatch' });
});

test('a Mismatch at or below the cap is an Acceptable deviation with the reason', () => {
  assert.deepEqual(judgeVerdict({ verdict: 'Mismatch', mismatchPixels: 10581 }, capped),
    { verdict: 'Acceptable deviation', reason: capped.reason });
  assert.equal(judgeVerdict({ verdict: 'Mismatch', mismatchPixels: 10000 }, capped).verdict, 'Acceptable deviation');
});

test('a Mismatch above the cap is a Mismatch, and says why', () => {
  const r = judgeVerdict({ verdict: 'Mismatch', mismatchPixels: 10582 }, capped);
  assert.equal(r.verdict, 'Mismatch');
  assert.match(r.error, /10582 px.*cap 10581/);
});

test('an entry without a numeric cap is refused (old uncapped string form)', () => {
  assert.throws(() => judgeVerdict({ verdict: 'Mismatch', mismatchPixels: 1 }, 'some reason'), /maxPixels/);
  assert.throws(() => judgeVerdict({ verdict: 'Mismatch', mismatchPixels: 1 }, { reason: 'x' }), /maxPixels/);
});

test('a size difference (no pixel count) is never acceptable', () => {
  assert.equal(judgeVerdict({ verdict: 'Mismatch', mismatchPixels: undefined, sameSize: false }, capped).verdict, 'Mismatch');
});
