# assets/branding/

The Ad Astra logo, favicon and application icon (MASTER-PLAN §1.1, Phase 1 items P01-01 … P01-04).

## Layout
| Path | What |
|---|---|
| `source/` | SVG masters and the concept sheets. Edit these, never the exports. |
| `exports/` | Generated files: `ad-astra-16.png`, `-32.png`, `-48.png`, `-256.png`, and `ad-astra.ico`. Do not edit by hand. |
| `legibility/` | `legibility.html` and its screenshot `legibility.png` (P01-03 evidence). |

## Where the logo came from
- Direction D1 (a letter "A" inside an orbit ring with a cyan crossbar and a star), chosen by the owner, D-024. Enhancements approved 2026-10-30.
- The masters are **hand-authored SVG**, not AI-generated, so there is no generation prompt to record. The concept sheets in `source/concepts/` show the alternatives that were rejected.
- Two masters on purpose: `ad-astra-icon-master.svg` for 48 px and up, and `ad-astra-icon-small.svg` (heavier strokes, bigger star gap) for 16 and 32 px, where thin strokes blur.

## How the exports are made
```
cd tests/ui-visual
npm run export-icons
```
The script `tests/ui-visual/scripts/export-icons.mjs` renders each SVG in Chromium (the browser Playwright already installs) on a transparent background at the exact pixel size, saves the PNGs, then packs all four into `ad-astra.ico` (PNG-in-ICO, supported by Windows Vista and later).

| Size | Master used |
|---|---|
| 16 px | small |
| 32 px | small |
| 48 px | main |
| 256 px | main |

## Legibility check (P01-03)
`legibility/legibility.png` shows the exported files at real size on a dark, a light and a mid-grey surface, plus a 6× pixel zoom of 16 and 32 px. Result by eye (a judgement, not a measurement): at 16 px the ring, the "A" and the cyan crossbar are distinct; the star is lost, which is accepted. On the dark surface the tile edge nearly disappears, but the ring and the "A" still carry the shape. Re-run the check if the masters change.

## Using the files
The `.ico` is the Windows application and window icon (WPF `Icon`, installer). The 16/32 PNGs serve as the favicon in the Blazor page. Wiring them in happens in Phase 2.
