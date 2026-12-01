# Phase 2 — Foundation and App Shell

**Objective:** A running, logged, tested application skeleton with the approved shell UI.
**Entry criteria:** Phase 1 signed off; shell and base-component templates Approved. (The shell's inner sections `shell-title-bar` and `shell-status-bar` were deferred into this phase by P01-CLOSE-01, see P02-OPEN-08; the shell templates themselves are Approved.)
**Plan reference:** MASTER-PLAN.md §8, §13 Phase 2.

## Opening
- [x] P02-OPEN-01 Phase 1 signed off; tag exists — evidence: sign-off in the [P01 Closing Report](../phase-reports/phase-01-design-system/PHASE_CLOSING.md); `git ls-remote --tags origin phase-01-complete` → `e55abfc… refs/tags/phase-01-complete` (2026-12-01, P02 s01)
- [x] P02-OPEN-02 Phase Opening Report written — evidence: [PHASE_OPENING.md](../phase-reports/phase-02-foundation/PHASE_OPENING.md), 2026-12-01 s01
- [x] P02-OPEN-03 Phase brief written — evidence: [phase-02-brief.md](../context/phase-02-brief.md), 2026-12-01 s01
- [x] P02-OPEN-04 Best-practice sources re-checked — evidence: fetched code.claude.com best-practices (Markdown) and looked up NuGet/npm versions on 2026-12-01; result and the 11.x-vs-10.x pin correction in the Opening Report
- [x] P02-OPEN-05 Repo-derived state table in the Opening Report — evidence: table in PHASE_OPENING.md, counted from this checklist
- [x] P02-OPEN-06 .NET SDK (current LTS) installed — evidence: `dotnet --list-sdks` → `10.0.403 [C:\Program Files\dotnet\sdk]` (winget Microsoft.DotNet.SDK.10, 2026-10-29)
- [x] P02-OPEN-07 BlazorWebView WPF package support for the chosen .NET version verified — evidence (2026-12-01, P02 s01): NuGet lists `Microsoft.AspNetCore.Components.WebView.Wpf` 10.0.130 with target `net10.0-windows7.0` (11.x targets `net11.0-windows` only, which explains the spike's failure with 11.x). A copy of the spike pinned to `10.0.130`: `dotnet restore --force-evaluate` + `dotnet build -c Release` → 0 warnings, 0 errors; `project.assets.json` resolves WebView.Wpf 10.0.130 and Microsoft.Web.WebView2 1.0.4314.35. Pin this exact version in `Directory.Packages.props`.
- [ ] P02-OPEN-08 Templates captured or wireframed and Approved for the elements deferred by P01-CLOSE-01: `shell-title-bar`, `shell-status-bar` (built from the Approved app-shell templates)
- [x] P02-OPEN-09 `npm run theme-check` fixed: a browser crash (seen on `high-contrast-light` in P01 s02) must fail the run with a non-zero exit code instead of reporting success, and it must not overwrite committed theme captures (owner, 2026-12-01 s03) — evidence (2026-12-01, P02 s01): `scripts/theme-check.mjs` now (1) writes captures and THEME_REPORT.md to a temp folder unless `--update` is passed — `high-contrast-light` and `astra-dark` runs left `git status design/themes` empty; (2) sets exit code 1 when the browser disconnects unexpectedly — a first run with a bug (own `browser.close()` counted as a crash) exited 1, which showed the path works, then fixed; clean `astra-dark` run: "Browser crashed: false", exit 0; (3) closes pages and contexts with `.catch`. **Not verified:** a genuine browser crash. It did not reproduce today (`high-contrast-light`: 10/10 pages checked), and killing the browser on purpose was blocked by auto mode. Re-open if a real crash exits 0.
- [ ] P02-OPEN-10 UI-GATE comparison method for adapted templates decided in the phase plan and approved by the owner. Templates are style references with other content, so a raw pixel compare against them reports Mismatch almost always. Likely answer: an Ad Astra target image per screen (the template redrawn with our content) to compare against (owner, 2026-12-01 s03)

## Solution
- [x] P02-01 Solution + projects created in the existing src/ and tests/ folders (READMEs kept) — evidence (2026-12-01, P02 s01): `AdAstra.slnx` with 7 projects (Application, Infrastructure, Execution, UI, Desktop, UnitTests, IntegrationTests); `global.json` pins SDK 10.0.403 and opts in to the Microsoft.Testing.Platform runner (needed by xunit v3 on .NET 10); central package pins in `Directory.Packages.props`. `dotnet build AdAstra.slnx` → 0 warnings, 0 errors (warnings are errors); `dotnet test --solution AdAstra.slnx` → 6 passed, 0 failed. Domain and Contracts not created yet, as planned. The "Application references no other project" test was not mutation-tested: any project reference added to Application would be circular and fail the build first.
- [x] P02-02 WPF host window with BlazorWebView; app icon on window and taskbar — evidence (2026-12-01, P02 s01): `src/AdAstra.Desktop` (App.OnStartup builds the service provider, `MainWindow` hosts a `BlazorWebView` rendering `AdAstra.UI.AppRoot`). `npm run app-smoke` (new, `tests/ui-visual/scripts/app-smoke.mjs`) starts the real exe, attaches over CDP: Blazor root rendered PASS, click reaches the C# handler PASS, window title "Ad Astra" PASS. Discrimination: with `_Imports.razor` removed the click check FAILED ("rose by 0, page saw 1"), restored → PASS. `ApplicationIcon` = `assets/branding/exports/ad-astra.ico`; the built exe carries the icon resource (extracted: 32x32). **Not seen by me:** the icon on the actual window and taskbar (a screen capture was blocked); the owner looks at it in P02-20.
- [x] P02-03 Structured logging (Microsoft.Extensions.Logging or Serilog — decision recorded) — evidence (2026-12-01, P02 s01): decision D-025 (ILogger<T> + Serilog file sink, rolling daily JSON lines, 14 days). Test-first: `LoggingSetupTests` (2) were red (types missing), then green. `npm run app-smoke` → "log file written with the start-up line - adastra-20261201.log" in a throwaway data folder (`ADASTRA_DATA_FOLDER`). The exit line is not written when the smoke script force-kills the app; the normal-exit flush (`OnExit` disposes the provider) was not exercised.
- [x] P02-04 Application settings — evidence (2026-12-01, P02 s01): decision D-026. `AppSettings` (theme id, toolchain overrides), `JsonSettingsStore` (atomic save; a corrupt file is kept as `settings.json.corrupt-<time>` and defaults are used with a plain problem message, which startup logs as a warning). `JsonSettingsStoreTests` (4) green; two first failed for a wrong test assumption (records compare a dictionary by reference), fixed in the test. `dotnet test --solution AdAstra.slnx` → 12 passed. Deviation from the plan: no `appsettings.json` / Options pattern yet (nothing differs per machine until Host/Student in Phase 6); defaults live in code.
- [x] P02-05 SQLite initialisation + first migration; understandable errors — evidence (2026-12-01, P02 s01): decision D-027 (EF Core 10 + SQLite). `dotnet-ef` 10.0.15 as a local tool (`dotnet-tools.json`); migration `Initial` (tables `SchemaInfo`, `AppEvents`) generated with `dotnet dotnet-ef migrations add Initial --project src/AdAstra.Infrastructure --output-dir Database/Migrations`. `DatabaseInitializer` returns a `UserFacingProblem` (what / why / fix) instead of throwing and never deletes or repairs a bad file. Tests first (red: types missing), then `DatabaseInitializerTests` (5 integration tests on real SQLite files: fresh create + migration history, WAL + foreign keys on, second run keeps data, a text file instead of a database, a folder blocked by a file) all green; whole run 17 passed. `npm run app-smoke` → "database created and migrated at start-up". Start-up shows a native message box with the three parts on failure; the WebView error page replaces it in UI-15. The end-to-end "break the DB path and look at the message" check is P02-21 (not done yet).
- [x] P02-06 Toolchain detection for C, C++, Java, Python, C# (version + path; actionable message when missing) — evidence (2026-12-01, P02 s01): `ToolchainService` (AdAstra.Execution) behind `IToolchainService` (Application), with `IExecutableLocator` (PATH search) and `IProcessRunner` (timeout, kills the process tree). Tests first (red: types missing), then green: `ToolchainServiceTests` (9, fake PC: gcc/clang fallback, missing compiler gives what/why/fix naming PATH and what to install, Java needs javac AND java, Python skips the Store stub and Python 2, C# needs the SDK, Settings override replaces detection and a wrong override is named, a hanging program is reported) and `RealProcessTests` (4, real: dotnet --version captured, a 20 s sleep stopped after 500 ms, a missing exe reported, C# found on this PC). `dotnet test --solution AdAstra.slnx` → 30 passed. `where.exe` shows all five languages installed on this PC (gcc, g++, javac+java, python, dotnet). **Not yet seen:** the real service output for all five languages on this PC (only C# is asserted); it appears on the toolchain page in P02-UI-14. Missing-toolchain end-to-end check (hide one) is P02-22.
- [x] P02-07 Unit test project (xUnit or NUnit — decision recorded); `dotnet test` works offline — evidence (2026-12-01, P02 s01): D-028 (xUnit v3 on Microsoft.Testing.Platform); `dotnet restore AdAstra.slnx --source <empty folder> --force` succeeded (packages from the local cache) and `dotnet test --solution AdAstra.slnx --no-restore` → 6 passed, 0 failed.
- [x] P02-08 **Visual-test mode**: seeded data, frozen clock, fixed window size, animations off, CDP port on — evidence (2026-12-01, P02 s02): `AdAstra.exe --visual-test [--cdp-port=N]` (`VisualTestMode` in Application). Test first: `VisualTestModeTests` (6) failed to compile (type missing), then `dotnet test --solution AdAstra.slnx` → 36 passed (frozen clock does not move while 30 ms of real time passes; UTC local zone; 1366×768; port default and override; bad port rejected). `TimeProvider` registered in the container (D-030). `npm run app-smoke` in three modes on the real exe: normal → 5 PASS + "transitions NOT disabled (5s)"; `--visual-test` with NO environment variable → the app opened the port itself, 5 PASS + "log says visual-test mode on" + "transition 0s, animation none"; `--expect-closed` → debug port stays closed in a normal start. **Deviations / not done:** (1) *seeded data*: there are no entities yet (only `AppEvents`/`SchemaInfo`), so there is nothing to seed; the seeding hook is the throwaway `ADASTRA_DATA_FOLDER` plus this flag, and real seed data arrives with P04/P05 tables. (2) The outer window is fixed (no resize) but the exact 1366×768 viewport comes from Playwright CDP emulation (spike finding), not from the WPF frame. (3) The frozen clock is proven by unit tests, not yet visible in any page (no page shows a time).
- [ ] P02-09 GitHub Actions: build + test on push (TST-9)
- [ ] P02-10 Stop hook running fast unit tests (TST-9) added to .claude/settings.json
- [ ] P02-11 CLAUDE.md updated with build/test/run commands
- [ ] P02-12 Theme engine: CSS variables generated from design/themes/themes.json; theme switcher in the top bar; each user's choice remembered (F-PLT-05, D-020)
- [ ] P02-13 Editor theme mapping (Monaco vs-dark / vs / hc-black / hc-light) wired to the selected theme
- [ ] P02-14 The contrast scanner from theme-check also runs against Ad Astra's own pages over CDP (theme sweep at phase close, every theme at 1366×768)
- [ ] P02-15 DESIGN.md states the colour rules: semantic colours only; dark themes = bright fills + dark text, light themes = dark fills + white text

## Shared components (one at a time — UI-GATE)
- [ ] P02-UI-01 `button` — Playwright pass no Mismatch
- [ ] P02-UI-02 `form-controls` — Playwright pass no Mismatch
- [ ] P02-UI-03 `card` — Playwright pass no Mismatch
- [ ] P02-UI-04 `data-table` + `pagination` — Playwright pass no Mismatch
- [ ] P02-UI-05 `status-badge` — Playwright pass no Mismatch
- [ ] P02-UI-06 `toast` — Playwright pass no Mismatch
- [ ] P02-UI-07 `modal-dialog` — Playwright pass no Mismatch
- [ ] P02-UI-08 `dropdown` — Playwright pass no Mismatch
- [ ] P02-UI-09 `empty-state` + `loading-indicator` + `alert-validation` — Playwright pass no Mismatch

## Shell sections and pages (one at a time — UI-GATE)
- [ ] P02-UI-10 `shell-navigation-sidebar` — Playwright pass no Mismatch
- [ ] P02-UI-11 `shell-top-bar` — Playwright pass no Mismatch
- [ ] P02-UI-12 `shell-content-area` — Playwright pass no Mismatch
- [ ] P02-UI-13 `shared-startup-splash` — Playwright pass no Mismatch
- [ ] P02-UI-14 `shared-toolchain-status` — Playwright pass no Mismatch (missing-toolchain state too)
- [ ] P02-UI-15 `shared-error-page` — Playwright pass no Mismatch

## Acceptance
- [ ] P02-20 App launches on the dev machine with the correct icon
- [ ] P02-21 Database init errors are understandable (tested by breaking the DB path)
- [ ] P02-22 Missing toolchains produce actionable diagnostics (tested by hiding one)
- [ ] P02-23 Owner can explain project structure and startup sequence

## Closing
- [ ] P02-CLOSE-01 Full Playwright regression pass, no Mismatch; first baselines approved → design/baselines/
- [ ] P02-CLOSE-02 `dotnet test` output in Closing Report
- [ ] P02-CLOSE-03 `/code-review` on the phase diff
- [ ] P02-CLOSE-04 Docs: ARCHITECTURE.md, SETUP.md, TESTING.md, DESIGN.md updated
- [ ] P02-CLOSE-05 Phase Closing Report + phase-report output + end-of-session question
- [ ] P02-CLOSE-06 Owner sign-off; merge + tag `phase-02-complete`
