# Phase 2 — Foundation and App Shell — Opening Report — 2026-12-01

- **Objective:** A running, logged, tested application skeleton with the approved shell UI.
- **Phase builder:** owner only (owner, 2026-12-01 s01). Shem reviews; he pushes only when the owner asks.
- **Entry criteria check:**
  - Phase 1 signed off: **met**. Owner sign-off 2026-12-01 (P01 s03), tag `phase-01-complete` on origin (`git ls-remote` → `e55abfc`).
  - Shell and base-component templates Approved: **met**. The registry holds 70 Approved elements, including the 3 shell sections, 12 components and 3 pages of this phase.
  - Templates still missing: `shell-title-bar` and `shell-status-bar` (deferred into this phase, P02-OPEN-08).
- **Repo-derived state table** (counted from `documentation/phases/phase-02-foundation.md`, 2026-12-01 s01):

| Section | Done | Not done |
|---|---|---|
| Opening | OPEN-06, OPEN-01, OPEN-07 | OPEN-02…05 (this report and the brief, now), 08, 09, 10 |
| Solution | — | P02-01…15 |
| Shared components | — | UI-01…09 |
| Shell sections and pages | — | UI-10…15 |
| Acceptance | — | 20…23 |
| Closing | — | CLOSE-01…06 |

  `src/` and `tests/` hold only README files: there is no product code yet. The spike (`tests/ui-visual/spike/`) is the only .NET code.
- **Phase plan:** approved by the owner in plan mode on 2026-12-01 (s01). Saved copy: `C:\Users\MJ Butaya\.claude\plans\sorted-doodling-deer.md`. The summary is in the brief.
- **Owner decisions already made this session:**
  - UI-GATE comparison method (P02-OPEN-10): an **Ad Astra target image per element**. The owner approves each target once against its template; the app screen must then match the target automatically.
  - Title bar: the native Windows title bar, tinted dark (no custom HTML title bar).
- **Decisions the plan makes (to be recorded as D-025…D-031 in DECISIONS.md when the first one is used):**
  - Serilog behind `ILogger<T>`.
  - Options pattern with a JSON user-settings file.
  - EF Core 10 + SQLite.
  - xUnit v3.
  - Tabler 1.7.1 CSS bundled, no Tabler JavaScript.
  - `TimeProvider` for the clock.
  - Native dark title bar.
- **UI inventory for this phase:** 3 pages, 3 sections and 12 components Approved; `shell-title-bar` and `shell-status-bar` need templates (OPEN-08).
- **Context brief:** `documentation/context/phase-02-brief.md`
- **Best-practice re-check (P02-OPEN-04, 2026-12-01):**
  - Fetched Anthropic's *Best practices for Claude Code* page.
  - The page says new terminal and VS Code sessions start in auto mode, conversations compact automatically, and independent work is delegated to subagents.
  - It repeats the points our playbook already follows: give Claude a check to run, enforce no-exception rules with hooks, tell Claude what it can't see.
  - No rule was copied into CLAUDE.md. The page shows no dates, so a change since P01 cannot be proven.
  - Package facts looked up on NuGet and npm on the same day (a **correction to the plan**):
    - The newest stable EF Core, Hosting and WPF WebView packages are **11.x, which target .NET 11**. This project targets .NET 10, so pin the newest **10.x**.
    - Tabler 1.7.5 exists on npm, but 1.7.1 matches the template captures (the footer reads v1.7.1) and is kept (D-029).
- **Package pins** (all versions looked up 2026-12-01; they go into `Directory.Packages.props`; the first build proves them):

| Package | Version |
|---|---|
| Microsoft.AspNetCore.Components.WebView.Wpf | 10.0.130 (verified, OPEN-07) |
| Microsoft.EntityFrameworkCore.Sqlite / .Design | 10.0.15 |
| dotnet-ef (local tool) | 10.0.15 |
| Microsoft.Extensions.Hosting / .Logging | 10.0.15 |
| Serilog | 4.4.1 |
| Serilog.Extensions.Logging | 10.0.0 |
| Serilog.Sinks.File | 7.0.0 |
| Serilog.Formatting.Compact | 3.0.0 |
| xunit.v3 | 4.0.3 |
| Microsoft.NET.Test.Sdk | 18.12.0 |
| Microsoft.Extensions.TimeProvider.Testing | 10.11.1 |

- **Risks and assumptions:**
  - The target-image method has not been tried. If the app's text rendering differs from the static page (WebView2 vs Chromium), the 0.5 % limit may need an owner-approved adjustment. Found early, on the first component.
  - Not every pin has been built together yet. The first solution build is the test; a failure there is recorded.
  - The status-bar template is a wireframe, not a real capture. The title-bar template is a screenshot of the native bar and is checked by eye, not by Playwright.
  - The theme choice is stored per Windows user until P4 has accounts. P4 needs a checklist line to move it.
  - Whether the 2x2 star icon reads well on Windows surfaces is still unverified (P01 s03). P02-20 is where this is seen.
- **Owner decisions needed before starting:** none outstanding.
- **Owner approval to start:** approved 2026-12-01 (plan mode, s01).
