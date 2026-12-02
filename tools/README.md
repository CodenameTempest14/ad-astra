# tools/

Project scripts (Node, no dependencies).

| Script | What it does |
|---|---|
| `phase-report.mjs` | Counts the phase checklists and prints the table and status line. Run at every session end (CTX-9). `--blocked` lists blocked items. |
| `check-readmes.mjs` | Fails if any folder lacks a README.md. Run at every session close. |
| `build-themes.mjs` | Generates `AdAstra.UI/wwwroot/css/themes.css` and `AdAstra.Application/Theming/ThemeCatalog.g.cs` from `design/themes/themes.json`. Run after editing the JSON. `--check` fails if the committed files are out of date (CI runs it). |
