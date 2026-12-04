# tests/ui-visual/

Playwright Test (Node, v1.56.1, Decision D-002). This folder holds:
- template capture: `npm run capture-templates [-- <element-id>]`
- template registry: `npm run registry`
- theme contrast check: `npm run theme-check`
- logo exports (PNG sizes + .ico): `npm run export-icons`
- (from Phase 1/2) visual passes against approved templates and baselines, by attaching to the app's WebView2 over CDP.

Setup on a new computer: `npm install && npx playwright install chromium`. `node_modules/`, `test-results/` and `playwright-report/` are git-ignored.

## UI-GATE tools (Phase 2, D-032)
| Command | What it does |
|---|---|
| `npm run capture-targets [-- <id> [--state s] [--theme t]]` | Renders `design/targets/<id>/<state>.html` in every theme at 1366×768 into PNGs next to it. Blocks and reports any network request. |
| `npm run pass -- <id> [--state s] [--theme t] [--session sNN] [--allow-unapproved]` | Starts the real app in `--visual-test` mode, captures `/visual/<id>/<state>` in each theme (CDP viewport emulation) and compares with the approved target. Writes `PASS_REPORT.md` and `last-pass.json`. Exit 1 on Mismatch. |
| `npm run capture-title-bar` | Captures the native title bar of the running app (dark and light) as the `shell-title-bar` template. |
| `npm run app-smoke` | Starts the real app and checks render, click, title, log, database, bundled CSS/fonts and all four themes. |
| `npm run app-login` | Signs in through the REAL window (s45, P04-UI-02): seeds an account with `tools/seed-account`, opens `/login`, empty submit, 3 wrong passwords (one message, hint from the 3rd), Enter signs in, the window takes the account's theme. |
| `npm run app-gate` | The first-run screen and the start-up gate through the REAL window (s46, P04-UI-02b/02c): empty database opens `/first-run`; refusals (space in username, passwords differ, weak password); a good form creates the administrator and signs in; sidebar shows the real name and role; Sign out; gated addresses bounce; restart opens `/login` and the account signs in again. |
| `npm run app-contrast` | Contrast scan of Ad Astra's own pages in the real app (4 themes x 11 states); `-- --inject-fault` proves it can fail. Shares `scripts/contrast-scan.mjs` with theme-check. |
Shared settings (viewport, theme list, file names) are in `scripts/lib/ui-gate.mjs`. See `design/targets/README.md`.

