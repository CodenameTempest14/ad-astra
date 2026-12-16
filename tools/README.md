# tools/

Project scripts (Node, no dependencies).

| Script | What it does |
|---|---|
| `phase-report.mjs` | Counts the phase checklists and prints the table and status line. Run at every session end (CTX-9). `--blocked` lists blocked items. |
| `check-readmes.mjs` | Fails if any folder lacks a README.md. Run at every session close. |
| `build-themes.mjs` | Generates `AdAstra.UI/wwwroot/css/themes.css` and `AdAstra.Application/Theming/ThemeCatalog.g.cs` from `design/themes/themes.json`. Run after editing the JSON. `--check` fails if the committed files are out of date (CI runs it). |
| `pipeline-bench/` | .NET console: benchmark of the execution pipeline with real Python and GCC (s21). See its README. |
| `stress-test/` | .NET console: the Phase 3 closing stress test, 100 simulated students × 5 runs over all five languages (s31). See its README. |
| `host-firewall.ps1` | PowerShell (s101): adds, shows or removes the "Ad Astra Host" Windows Firewall rule (TCP, one port, local subnet, private and domain only). Run by the OWNER in an elevated PowerShell; the app is not elevated. |
| `seed-account/` | .NET console (s45): creates the first administrator (real PBKDF2 hasher, real service) in a throwaway data folder; used by `tests/ui-visual/scripts/app-login.mjs`. Not in the solution, never shipped. |
