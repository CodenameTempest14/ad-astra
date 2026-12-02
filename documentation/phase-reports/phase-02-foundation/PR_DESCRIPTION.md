# Pull request: `codenametempest14` → `main` — Phase 2 close (s13–s15)

**Reviewer:** Shem Dumpor. Phase 1 and Phase 2 up to s12 are already in `main` (PR #3).

## What this adds
- **s13:** `npm run app-contrast` (real app, 4 themes × 11 states, 0 failures); app-smoke modes `--broken-db-path` and `--hide-java`.
- **s14:** full regression (17/17 approved elements, 4 themes, no Mismatch); 73 tests; `/code-review` (3 fixes); baselines in `design/baselines/phase-02/`; new `ARCHITECTURE.md`, `SETUP.md`, `TESTING.md`.
- **s15:** toolchain messages now point to `ToolchainOverrides` in settings.json (the old text named a Settings screen that does not exist); P02-20 and P02-23 ticked.
- Large file count (~420) is mostly capture and baseline images.

## Where to look first
1. `documentation/phase-reports/phase-02-foundation/PHASE_CLOSING.md` (results, what was run, what is unsure).
2. `documentation/ARCHITECTURE.md` (projects and startup sequence).
3. `src/AdAstra.Execution/Toolchains/ToolchainService.cs` and `src/AdAstra.Desktop/App.xaml.cs` (`OnExit` guard).

## Verification
`dotnet build AdAstra.slnx`: 0 warnings, 0 errors · `dotnet test --solution AdAstra.slnx`: 73/73 · `npm run app-smoke -- --visual-test`: OK · owner ran the real window (screenshots, s15).

## Not verified / carried over
- The `App.OnExit` guard is untested (needs a modal message box dismissed).
- 7 review findings carried to Phase 3 (list in PHASE_CLOSING.md). No `/security-review` run.
- Passes are visual only; visual-test mode paints without the GPU.

## After merge
Tag `phase-02-complete` on the merge commit (owner decides).

🤖 Generated with [Claude Code](https://claude.com/claude-code)
