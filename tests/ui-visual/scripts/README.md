# tests/ui-visual/scripts/

- `capture-templates.mjs` reads `design/templates/template-manifest.json`, captures every candidate, hides vendor chrome, and logs status to `capture-log.json`.
- `build-registry.mjs` copies approved images, writes every template folder's README, and regenerates `design/TEMPLATE_REGISTRY.md`.

Planned: `compare.mjs`, which makes side-by-side and diff images for Playwright passes (P01-19).

`app-smoke.mjs -- --visual-test --broken-db` (s12): writes a text file as the database and checks that the window opens on the error page (what / why / what to do / log folder), with no shell, the file untouched and the app still running.
- `dump-specimen.mjs` (s73): `node scripts/dump-specimen.mjs <id> <state> [...] [--out dir] [--no-write]` starts the real app in visual-test mode, shows each `/visual/<id>/<state>` in astra-dark, saves a screenshot to look at and writes the cleaned DOM as `design/targets/<id>/<state>.html` (wrapper unwrapped, input values written in, `_bl_` attributes and Blazor comments removed, app paths pointed at `src/AdAstra.UI/wwwroot/`). Replaces the scratch scripts of s57/s71/s72. A target made this way matches the app by construction: look at the screenshot against the approved template before approving it.
- `app-smoke.mjs` (s73) writes one placeholder draft straight into its throwaway database (`node:sqlite`) to see a real row and a real delete on `/assessments`; there is no editor to make one yet.
- `deviation.test.mjs`: tests for `judgeVerdict` (Acceptable deviations need a pixel cap, s35). Run: `npm run test-deviation`.
- `pass.mjs` diagnostics (s36): each PASS_REPORT records the page at start-up (dpr, inner/outer size, screen, visible, focused) and at each capture. A start-up `dpr` other than 1 was the cause of the s33 Mismatch; visual-test mode now forces scale 1 (`VisualTestMode.BrowserArguments`), so it should always read `dpr 1`.
- `compare.mjs` local limit (s44, D-043): besides 0.5 % of the page, a 32x32 tile with more than 40 differing pixels is a Mismatch (`tile`, `maxTilePx` options). Tests: `compare.test.mjs` (boundary 40 / 41, noise, spread over tiles). Run: `npm run test-compare`.
