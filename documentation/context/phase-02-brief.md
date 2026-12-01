# Phase 2 brief — what to load, what to ignore

- **Objective:** a running, logged, tested app skeleton with the approved shell UI. First product code of the project.
- **Load:** `documentation/phases/phase-02-foundation.md`, this brief, `documentation/phase-reports/phase-02-foundation/PHASE_OPENING.md` (the package pins), `design/TEMPLATE_REGISTRY.md` (rows `P2`), `design/DESIGN.md` §6 (Tabler variable → token map). MASTER-PLAN §8 (solution structure) and §13 Phase 2. For UI work: §3.5 and §3.6.
- **Do not load:** Phase 3–9 checklists, MASTER-PLAN §9–§12, FEATURES.md (except F-PLT-05 themes), the older P01 reports.
- **Layout** (`.slnx` in the repo root): `AdAstra.Desktop` (WPF + BlazorWebView) → `AdAstra.UI` (Razor class library) → `AdAstra.Application` (interfaces and workflows, references nothing) ← `AdAstra.Infrastructure` (EF Core + SQLite, settings, Serilog) and `AdAstra.Execution` (toolchain detection). Tests: `AdAstra.UnitTests`, `AdAstra.IntegrationTests` (xUnit v3). `AdAstra.Domain` and `AdAstra.Contracts` are **not created** yet.
- **Rules specific to this phase:**
  - Every Razor project needs `_Imports.razor` (P01-18a: without it `@onclick` is silently dropped).
  - Target framework `net10.0-windows10.0.17763.0` for the WPF project; libraries `net10.0`. Pin the newest **10.x** packages, never 11.x (they target .NET 11).
  - Everything through `ILogger<T>` and `TimeProvider`; no `DateTime.Now`, no `Console.WriteLine`.
  - No Tabler/Bootstrap JavaScript; component state lives in Razor. Tabler CSS 1.7.1 is bundled (the app runs offline).
  - No student code or personal data in log messages.
  - Dependencies point inwards: the UI never touches SQLite or processes directly.
- **UI-GATE method (P02-OPEN-10, owner-approved):**
  1. Write `design/targets/<id>/<state>.html` (the template's markup with Ad Astra content, using the app's own bundled CSS and fonts). The owner approves it against the template once.
  2. The real screen in `--visual-test` mode is captured over CDP (viewport emulation 1366×768, as in `tests/ui-visual/spike/README.md`) and compared with the approved target by `compareImages()` in `scripts/compare.mjs` (≤ 0.5 %).
  3. `PASS_REPORT.md` gives one verdict per state: Match / Acceptable deviation (reason) / Mismatch. Mismatch blocks the next element.
- **Templates in play:** pages `shared-startup-splash`, `shared-toolchain-status`, `shared-error-page`; sections `shell-navigation-sidebar`, `shell-top-bar`, `shell-content-area`, plus `shell-title-bar` and `shell-status-bar` (still to create, OPEN-08); components `button`, `form-controls`, `card`, `data-table`, `pagination`, `status-badge`, `toast`, `modal-dialog`, `dropdown`, `empty-state`, `loading-indicator`, `alert-validation`.
- **Tools:** `dotnet build` · `dotnet test` · `dotnet ef` (local tool, to be added) · `cd tests/ui-visual && npm run theme-check | compare | spike-attach`. New in this phase: `capture-targets`, `pass`, `tools/build-themes.mjs`.
- **Known hazards:**
  - `theme-check` crashes on `high-contrast-light` and still exits 0, and it overwrites committed captures (fix first: P02-OPEN-09).
  - Re-running `capture-templates` overwrites committed template images from the live demo sites.
  - The Monaco playground capture timed out in P01; not diagnosed.
  - At 125 % Windows scaling the WebView is 1690×914 pixels: capture by CDP viewport emulation, not by window size.
- **Out of scope:** Host/Student split (P6), accounts (P4), compile/run (P3), installer (P9), `dev-ai-assistant`, held features, any new feature.
- **Recommended model:** Sonnet 5.5 for the routine building. Opus 5.5 only if the plan turns out wrong, a bug survives two attempts, or at the phase-close review.
