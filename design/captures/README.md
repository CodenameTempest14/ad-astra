# design/captures/

Playwright passes of the Ad Astra implementation (MASTER-PLAN §3.5).

```
phase-NN/YYYY-MM-DD_sNN/
├── PASS_REPORT.md
├── pages/<page-id>/{implementation,side-by-side,diff}__<state>__<theme>__<viewport>.png
├── sections/<page-id>/<section-id>/...
└── components/<component-id>/...
```

PASS_REPORT.md gives one verdict per element: **Match**, **Acceptable deviation** (explained), or **Mismatch** (must fix). UI-GATE: the next page starts only when the current page has no Mismatch. Intermediate session captures are pruned at phase close (D-003).

## How to run a pass
1. Take the screenshot of the implementation at the template's viewport and theme (name it like the template: `<state>__<theme>__<WxH>.png`).
2. Compare it with the Approved template image from `design/templates/<level>s/<id>/approved/`:
   `cd tests/ui-visual && npm run compare -- <template.png> <implementation.png> --out <captures folder for that element>`
   This writes `side-by-side.png` (template | implementation | diff), `diff.png` and `result.json`, prints the verdict, and exits 0 on **Match**, 1 on **Mismatch**. Defaults: a pixel differs if a channel is more than 10 % off; **Match** needs the same image size and at most 0.5 % differing pixels. Different sizes are never resized.
3. Look at `side-by-side.png` yourself. The number is a guide, not the verdict: a 0.2 % diff that is the wrong button label is a Mismatch, a 3 % diff from a moved scrollbar may be an Acceptable deviation.
4. Record the verdict in `PASS_REPORT.md` (template below) and only then start the next page (UI-GATE).
Check the script itself with `npm run test-compare` (5 tests with hand-computed answers).

## PASS_REPORT.md template (copy to `phase-NN/YYYY-MM-DD_sNN/PASS_REPORT.md`)
```markdown
# Pass report — Phase NN — session sNN — YYYY-MM-DD

- **Page under test:** <page-id>   (previous page: <page-id>, verdict <Match/Acceptable>; UI-GATE satisfied: yes/no)
- **Theme(s) and viewport(s):** <e.g. Ad Astra Dark, 1366x768>
- **Compare settings:** threshold 0.1, max mismatch 0.5 % (or: changed to ..., because ...)
- **App build / commit:** <hash>

| Element (registry ID) | State | Template | Differing px | % | Verdict | Notes (what differs and why) |
|---|---|---|---|---|---|---|
| shell-top-bar | default | approved/default__dark__1366x768.png | 0 | 0 | Match | |
| <id> | <state> | <file> | <n> | <x> | Match / Acceptable deviation / Mismatch | <required for the last two> |

- **Mismatches still open:** none / <list> (the next page must not start while this list is not empty)
- **Acceptable deviations (owner can overrule):** <list with reasons>
- **Evidence folder:** design/captures/phase-NN/YYYY-MM-DD_sNN/
- **Not checked, and why:** <states, themes or viewports skipped>
```
