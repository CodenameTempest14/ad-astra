# Testing

## Layers

| Layer | Where | Command |
|---|---|---|
| Unit tests (xUnit v3, Microsoft.Testing.Platform) | `tests/AdAstra.UnitTests` | `dotnet test --solution AdAstra.slnx` |
| Fast subset (what the Stop hook runs) | same, trait `Category=Fast` | `dotnet test --solution AdAstra.slnx --filter-trait "Category=Fast" --ignore-exit-code 8` |
| Integration (real SQLite, real processes) | `tests/AdAstra.IntegrationTests` | same as unit |
| Real-app smoke over CDP | `tests/ui-visual/scripts/app-smoke.mjs` | `npm run app-smoke` (also `-- --visual-test`, `--broken-db-path`, `--hide-java`, `--expect-closed`) |
| Contrast of our own pages | `app-contrast.mjs` | `npm run app-contrast` (`-- --inject-fault` proves it can fail) |
| Visual pass of one element | `pass.mjs` | `npm run pass -- <element-id> [--state s] [--theme t] [--session sNN]` |
| Theme contrast on templates | `theme-check.mjs` | `npm run theme-check` |

Run the npm commands from `tests/ui-visual`.

## Rules we follow

- Test-first for anything with a correct answer; watch the test fail for the right reason first (a test that also passes on the old code proves nothing).
- A green test is not a fix: look at the running app.
- UI-GATE: an element passes only when `pass` reports no Mismatch against its approved target in `design/targets/` (allowed difference 0.5 % of pixels over the page AND at most 40 differing pixels in any 32×32 tile, D-032, D-043). A pass compares pixels only; behaviour needs its own test.
- Never run `pass` after a failed build; chain the commands.
- At most one unverified change at a time (TST-7).

## Baselines

`design/baselines/phase-02/` holds the implementation screenshots from the Phase 2 close pass (all approved elements, all themes). `design/targets/` holds the approved targets the passes compare against. A later change that moves a baseline needs a newly approved one.

## Known limits

Passes are visual only. A pass once drifted by 1 to 2 px on three elements in a full batch and matched at 0 px when re-run on its own; the cause is not known (see the Phase 2 Closing Report). Spinner and glow animations are off in visual-test mode, so they were never seen moving.
