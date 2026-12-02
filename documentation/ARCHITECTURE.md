# Architecture (state at the end of Phase 2)

What exists today and how it fits together. The plan is MASTER-PLAN §8; where the two differ, this file describes the code.

## Projects (`AdAstra.slnx`)

| Project | Role | Depends on |
|---|---|---|
| `AdAstra.Domain` | Rules with no I/O (empty until Phase 3+) | nothing |
| `AdAstra.Application` | Use cases and shared services: `ToastService`, `ThemeService`, `StartupState`, `VisualTestMode`, `AppPaths`, settings and toolchain interfaces | Domain |
| `AdAstra.Infrastructure` | `JsonSettingsStore` (settings.json), `DatabaseInitializer` (SQLite + EF Core migrations), Serilog logging | Application |
| `AdAstra.Execution` | `ToolchainService`, `PathExecutableLocator`, `SystemProcessRunner`: finds and probes compilers (no student code is run yet) | Application |
| `AdAstra.UI` | Blazor components and pages, CSS tokens and themes, bundled Monaco and Tabler Icons | Application |
| `AdAstra.Desktop` | WPF host: `App` (composition root), `MainWindow` (hosts the `BlazorWebView`), title-bar tint | all |

Dependencies point inward: UI and Desktop know Application; Domain knows nothing. The service layer is authoritative; hiding a control is not security.

## Startup sequence (`App.OnStartup`)

1. Parse command line (`VisualTestMode.Parse`). A bad argument shows a message box and shuts down with code 1.
2. If `--visual-test`: set the WebView2 environment variable (debug port on 127.0.0.1, `--disable-gpu`). Normal starts open no port.
3. `AppPaths.ForCurrentUser()` (data folder; `ADASTRA_DATA_FOLDER` overrides it, used by tests).
4. `JsonSettingsStore.Load()`. A broken file is renamed `settings.json.corrupt-<time>` and defaults are used; a locked file is left alone. Either way a problem text is logged.
5. Register services in a `ServiceCollection` and build the provider (`App.Services`).
6. Log "starting"; `DatabaseInitializer.Initialize()` creates or migrates `adastra.db`. If that fails, the problem goes into `StartupState` (no exit).
7. `new MainWindow(Services).Show()`. The window gives the `BlazorWebView` the same provider; the title bar follows the theme.
8. `AppRoot` renders `ThemeHost` plus either the `ErrorPage` (when `StartupState` holds a problem) or the `Router` with `ShellLayout` (sidebar, top bar, content, toasts) as default layout.

On exit `App.OnExit` logs the exit code and disposes the provider, which flushes the log file.

## UI structure

- Folder names under `AdAstra.UI/Components` and `Pages` follow template IDs in `design/TEMPLATE_REGISTRY.md`.
- `NavCatalog` lists the sidebar rows; the shell currently runs as a placeholder teacher until accounts (Phase 4).
- `Pages/Specimens/*` and `VisualSpecimen.razor` exist only for visual passes; they render in `--visual-test` mode. `/dev/components` and `/dev/editor` are test-only pages.
- Themes: `design/themes/themes.json` → `tools/build-themes.mjs` → `themes.css`; `ThemeService` stores the choice in settings.json.

## Cross-cutting decisions

Logging D-025 · settings JSON D-026 · EF Core + SQLite D-027 · `TimeProvider` for all time D-030 · native dark title bar D-031 · UI-GATE target images D-032 · icons as inline SVG D-033. Full list: `documentation/DECISIONS.md`.

## Known gaps (carried to later phases)

Execution of student code, accounts, the host service and network: Phases 3, 4, 6. `AppModal` has no full focus trap. Review findings not fixed in Phase 2 are listed in the Phase 2 Closing Report.
