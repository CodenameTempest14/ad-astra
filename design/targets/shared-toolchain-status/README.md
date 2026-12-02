# Target: shared-toolchain-status

`default.html` is the target for template `shared-toolchain-status` (agent-approved under the owner's auto-pilot delegation, session s12; owner reviews at session end). The `*.png` files are generated from it by `npm run capture-targets -- shared-toolchain-status` in the four themes.

The whole shell (no sidebar row is active; breadcrumb System / Toolchains) with a page header ("Check again" action) and one card: a table of the five languages, four Ready (version, path) and one Missing (what / why / fix). The Tabler status-page template inspired the status badges. Not covered: all-ready state, all-missing state, the checking (loading) state, narrow windows.
