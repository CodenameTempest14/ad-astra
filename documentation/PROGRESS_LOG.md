# PROGRESS LOG

Chronological, append-only (MASTER-PLAN §15). Each entry links its Session Close Report.

## 2026-10-29 — P00 s01: working system, best practices, templates

- **Status:** Partially completed (Phase 0 open; push awaiting owner approval)
- **Goal:** Refine the plan into phases, add the owner's rules, research Claude Code best
  practices, learn from the EngiRent planning docs, acquire and save UI templates.
- **Changes made:** repo skeleton with a README in every folder; MASTER-PLAN v3; Claude Code
  playbook; 9 phase checklists; context and report system; template manifest, capture and
  registry tooling; 45 templates (99 images) captured, checked and approved.
- **Files affected:** see [session close report](phase-reports/phase-00-kickoff/sessions/2026-10-29_s01_CLOSE.md).
- **Build/tests run:** `npm run capture-templates` — 53/53 OK (second run, after hiding vendor
  chrome); `npm run registry` — 45 elements; `node tools/check-readmes.mjs`; `node tools/phase-report.mjs`.
  No .NET build: SDK not installed.
- **Problems and diagnosis:** first capture run showed Tabler promo banner on every page and a
  shadcn URL redirecting to its homepage — both found by looking at the images, not the log.
- **Decisions:** D-001 … D-006 in DECISIONS.md.
- **Next steps:** owner approves push (P00-26); resolve P00-05, P00-07 … P00-13.
- **Owner explanation/review needed:** session workflow, phase checklists, template registry.

## 2026-10-29 — P00 s01 (continued): owner answers Q1–Q4, classroom network phase

- **Status:** Partially completed (feature approvals pending)
- **Changes made:** .NET SDK 10.0.403 installed; FEATURES.md (63 proposed, 4 approved, 1 deferred); CLASSROOM-SETUP.md;
  decisions D-007 … D-010; new Phase 6 (classroom network) with phases renumbered to 0–9; MASTER-PLAN §12/§13/§17 updated;
  4 Phase 6 templates captured (5/5 OK, checked by eye) → registry 49 elements.
- **Build/tests run:** `dotnet --list-sdks` → 10.0.403; `npm run capture-templates -- <4 ids>` 5/5 OK; `npm run registry`; `node tools/check-readmes.mjs`.
- **Problems:** renumbering regex silently failed (the word-boundary escape was mangled by shell + JS escaping) — caught by reading the output, fixed with `(?![0-9])`.
- **Next steps:** owner approves/rejects remaining features; then add approved ones to checklists and capture their templates.

## 2026-10-29 — P00 s01 (continued): first push, Phase 0 decisions D-011…D-017, correction

- **Status:** Partially completed (feature approvals and workflow specs pending)
- **Changes made:** first push to GitHub (remote main = local, verified with `git ls-remote`); Phase 0 Opening Report and brief; owner decisions D-011 … D-017 (run/feedback, scoring, timer, isolation, screens/theme, retention, exports).
- **CORRECTION:** the earlier recording of the owner's Q2–Q4 approvals in FEATURES.md marked the **wrong rows** (F-ADM-01…05 instead of F-PLT-03/04, F-INT-02/04, F-TCH-23). The owner never approved or declined any F-ADM feature. Found when recounting by group; fixed by matching each row on its exact ID. True counts: 4 approved, 2 not planned/deferred, 57 awaiting (earlier text said 58). Lesson: after any bulk edit of a status table, re-read the changed rows, not only the totals (TST-5).
- **Next steps:** owner approves/rejects the 57 features; write teacher and student workflows (P00-14/15); capability list (P00-16); inventory review (P00-18).

## 2026-10-29 — P00 s02: hard rule, exports, themes, two-person branches

- **Status:** Completed
- **Goal:** apply the owner's four instructions: continuation prompt + progress table (HARD RULE), .xlsx + .csv, multiple themes verified against the templates, branches for the owner and Shem Dumpor.
- **Changes made:** tools/phase-report.mjs --md and tools/continuation-prompt.mjs; CLAUDE.md HARD RULES block; gates hook; playbook CTX-12 and SEC-13; D-019 (exports), D-020 (themes), D-021 (branches); design/themes with a contrast checker; .githooks pre-push guard; COLLABORATION.md; F-PLT-05 approved (52 approved, 10 held, 1 declined).
- **Build/tests run:** theme-check 4 × 10 pages → 0 semantic failures (after 3 fixes); 8 simulated pushes against the guard → all as expected.
- **Problems:** checker counted an errored page as a pass → fixed. Shell string with backticks executed commands → harmless; edits now written as script files.
- **Next steps:** owner reviews workflows and themes, agrees the protocol with Shem; close Phase 0.

## 2026-10-30 — P00 s03: workflows answered, walkthrough, DESIGN.md, non-text contrast, logo direction

- **Status:** Partially completed (Phase 0 not closed: P00-29 needs a fresh session; sign-off and tag are the owner's)
- **Goal:** record the owner's workflow answers, run the walkthrough, then start Phase 1 (non-text contrast, DESIGN.md, notices, logo).
- **Changes made:** workflow answers and F-ADM-17; collaboration roles and the phase-owner question; HARD RULE 4 (ask before every push and merge to main); non-text contrast check in theme-check with tokens --aa-control-border and --aa-focus; design/DESIGN.md generated by tools/design-md.mjs; THIRD_PARTY_NOTICES.md; D-023 fonts; D-024 logo D1 enhanced with masters in assets/branding/source/.
- **Build/tests run:** theme-check 4 themes x 10 pages: 0 text and 0 non-text failures (first non-text run 267 failures on Ad Astra Dark); DESIGN.md generator 60 ratios, none below threshold; README check; hook JSON check; push to codenametempest14 (f520217) verified with git ls-remote.
- **Problems:** focus ring read mid-transition (false failures); hidden and wrapped inputs (false failures); one edit batch half applied and then re-applied; gates hook not observed in session.
- **Next steps:** P00-29 hook check; P01-02 exports; close Phase 0 and open the pull request for Shem's review; Phase 1 opening documents.

## 2026-10-30 — P00 s04: gates hook verified, Phase 0 closed and signed off

- **Status:** Completed (tag `phase-00-complete` waits for the owner's approval)
- **Goal:** verify the gates hook (P00-29) and close Phase 0.
- **Changes made:** P00-29 ticked with evidence; Phase 0 Closing Report; P00-CLOSE-01, -02, -03, -05 ticked; PHASE_INDEX and CURRENT_STATE moved to Phase 1; pull request #2 (owner opened and merged it) put the closing report on `main`.
- **Build/tests run:** hook script output compared with the agent's quote (match); phase report; README check; two pushes to `codenametempest14`; `git fetch` showed the merge on `origin/main`.
- **Problems:** `gh` not installed, so the owner opened the pull request from the compare link.
- **Next steps:** owner approves the tag; Phase 1 Opening Report and brief; P01-02 logo exports.

## 2026-12-01 — P01 s01: logo exports, opening documents, 15 new templates, compare tool, WebView2 spike

- **Status:** Partially completed (Phase 1 at 29/35; closing items and P01-18a open; commits not pushed)
- **Goal:** continue Phase 1 in the new autonomous working mode (owner approves the design, agent works through the checklist).
- **Changes made:** logo PNG/.ico exports and legibility check; Phase 1 Opening Report and brief; 10 section templates and 5 state templates (registry 70/70 Approved); `compare.mjs` (test-first) and the PASS_REPORT template; WPF + BlazorWebView spike with Playwright attach and capture.
- **Files affected:** see [session close report](phase-reports/phase-01-design-system/sessions/2026-12-01_s01_CLOSE.md).
- **Build/tests run:** `npm run export-icons`, `npm run test-compare` (5/5), `npm run capture-templates`, `npm run registry`, `dotnet build` (spike), `npm run spike-attach` (3 of 4 checks pass), `node tools/check-readmes.mjs`. Not run: theme-check on the new wireframes.
- **Problems and diagnosis:** spike needed the Windows-versioned target framework and the 10.0.x package; a button click in the BlazorWebView never reaches .NET (cause unknown, P01-18a); a re-capture overwrote two template images (restored); Monaco capture times out.
- **Decisions:** authored wireframes for missing sections; 30 inventory elements deferred by ruling; compare script without new dependencies; best-practice items listed, none adopted. Details in the Close Report.
- **Next steps:** P01-18a with Opus 5.5; then closing items with the owner.
- **Owner explanation/review needed:** the decisions in the Close Report; the Blazor Hybrid click risk.

## 2026-12-01 — P01 s02: Blazor Hybrid clicks fixed, spike capture 1366x768, Phase 1 Closing Report

- **Status:** Completed (agent side). Phase 1 at 32/35; the three open items are owner decisions.
- **Changes made:** P01-18a solved — the spike lacked `_Imports.razor`, so `@onclick` compiled to plain markup; added it. Click check rebuilt to count page-side clicks. Spike captured at 1366x768 via CDP viewport emulation (P01-CLOSE-02). Phase Closing Report draft with the 30 deferred inventory elements (P01-CLOSE-03).
- **Files affected:** see [session close report](phase-reports/phase-01-design-system/sessions/2026-12-01_s02_CLOSE.md).
- **Build/tests run:** `dotnet build` (with generated files inspected); `npm run spike-attach` 4/4 PASS, and FAIL with the fix removed; `npm run theme-check` (0 failures where it ran, crashed on high-contrast-light); `node tools/check-readmes.mjs`.
- **Problems and diagnosis:** extra trusted mouse clicks (the owner clicking by hand); `scale: 'css'` ignored over CDP; theme-check crash hidden by exit 0.
- **Decisions:** none recorded in DECISIONS.md (D-002 Blazor Hybrid confirmed workable). Session decisions in the Close Report.
- **Next steps:** owner walkthrough, deferral ruling, sign-off, tag `phase-01-complete`, push and PR into `main`.
- **Owner explanation/review needed:** PHASE_CLOSING.md, especially the deferral table and `dev-ai-assistant`.


## 2026-12-01 — P01 s03: Phase 1 ruling, walkthrough, sign-off, tag `phase-01-complete`

- **Status:** Completed. Phase 1 signed off by the owner (35/35) and tagged `phase-01-complete`; CURRENT_STATE moved to Phase 2 (not opened).
- **Changes made:** CLOSE-01 ruling — 29 deferred elements named in P02-OPEN-08, P04-OPEN-07, P05-OPEN-06 (+ P05-UI-06), P07-OPEN-06, P08-OPEN-06; `dev-ai-assistant` parked. 16 px icon redrawn as a pixel-grid master (star as a 2x2 point; D-024 amended). Guided walkthrough (brand, themes, templates, tooling). New P02-OPEN-09 (theme-check fix) and P02-OPEN-10 (UI-GATE comparison method). Stale P05/P07-OPEN-06 lists corrected.
- **Files affected:** see [session close report](phase-reports/phase-01-design-system/sessions/2026-12-01_s03_CLOSE.md).
- **Build/tests run:** deferred-name check script (30/30 found); `npm run export-icons` (only 16 px + .ico changed); renders of the legibility sheet, icon variants, themes and templates viewed; `node tools/phase-report.mjs`; `node tools/check-readmes.mjs`.
- **Problems and diagnosis:** "defer to OPEN-06" did not match the checklists (corrected); 16 px star read as "A+"; pixel compare cannot reach Match against style templates with other content (moved to the Phase 2 plan).
- **Decisions:** D-024 amended (16 px master). Session decisions in the Close Report.
- **Next steps:** push `codenametempest14` + tag (owner's yes); PR into `main` (owner opens, Shem reviews); Phase 2 opening in plan mode with Opus 5.5.
- **Owner explanation/review needed:** the s03 decisions in the Close Report; P02-OPEN-10 in the Phase 2 plan.


## 2026-12-01 — P02 s01: Phase 2 plan approved; solution, logging, settings, SQLite and toolchain detection built

- **Status:** Partially completed (by design). Phase 2 at 15/50. The owner approved the phase plan in plan mode and chose the target-image UI-GATE method (D-032) and the native dark title bar (D-031).
- **Changes made:** Opening Report and brief; `theme-check` fixed (OPEN-09); `AdAstra.slnx` with 5 source projects and 2 test projects, central package pins (newest 10.x, not 11.x); WPF window with BlazorWebView (P02-02); Serilog logging and a JSON settings store wired into startup (P02-03/04); EF Core + SQLite with the Initial migration and plain-language start-up errors (P02-05); toolchain detection for the five languages (P02-06); `npm run app-smoke`; decisions D-025…D-032; 12 folder READMEs.
- **Files affected:** see [session close report](phase-reports/phase-02-foundation/sessions/2026-12-01_s01_CLOSE.md).
- **Build/tests run:** `dotnet build AdAstra.slnx` (0 warnings, 0 errors); `dotnet test --solution AdAstra.slnx` (30 passed, written test-first); offline restore check; `npm run app-smoke` (5 PASS, and a deliberate break made it FAIL); `theme-check` clean runs.
- **Problems and diagnosis:** 11.x packages target .NET 11; `Application` name clash; xunit v3 needs the Microsoft.Testing.Platform opt-in on .NET 10; auto mode blocked a process kill and a screen capture (three caveats recorded in the Close Report).
- **Decisions:** D-025 logging, D-026 settings, D-027 EF Core + SQLite, D-028 xUnit v3, D-029 Tabler bundled, D-030 TimeProvider, D-031 native dark title bar, D-032 target images.
- **Next steps:** push (owner's yes); P02-08 visual-test mode, CI, Stop hook, CLAUDE.md commands; bundle Tabler and fonts; theme engine; OPEN-08 templates; target tooling; first component pass. Sonnet 5.5.
- **Owner explanation/review needed:** the decisions list; look at the real window once (icon, title bar); the three caveats.


## 2026-12-01 — P02 s02: visual-test mode, CI workflow, Stop hook, CLAUDE.md commands

- **Status:** Partially completed (by design). Phase 2 at 18/50; P02-09 written, not ticked (no real GitHub run yet).
- **Changes made:** `--visual-test` mode (frozen `TimeProvider`, fixed window, animations off, localhost debug port) with 6 tests written first; `app-smoke` gained `--visual-test` and `--expect-closed` modes; `.github/workflows/ci.yml`; Stop hook `.claude/hooks/fast-tests.sh`; commands table in CLAUDE.md.
- **Files affected:** see [session close report](phase-reports/phase-02-foundation/sessions/2026-12-01_s02_CLOSE.md).
- **Build/tests run:** build 0 warnings / 0 errors; 36 tests passed (26 Fast); `app-smoke` in three modes PASS; Stop hook green / red / already-active by hand.
- **Problems and diagnosis:** zero Fast tests in a project exits 8 on Microsoft.Testing.Platform; fixed with `--ignore-exit-code 8`.
- **Decisions:** only `--visual-test` opens the debug port; seeded data deferred to P04/P05; viewport comes from CDP emulation (details in the Close Report).
- **Next steps:** ask to push, check CI, tick P02-09; bundle Tabler and fonts; theme engine. Sonnet 5.5.
- **Owner explanation/review needed:** the s02 decisions; the push.


## 2026-12-01 — P02 s03: CI green, Tabler + fonts bundled, theme engine, shell templates, UI-GATE target tooling

- **Status:** Partially completed (by design). Phase 2 at 22/50 (44 %). P02-09, P02-15, P02-OPEN-08, P02-OPEN-10 ticked; P02-12 engine done, not ticked.
- **Changes made:** Tabler 1.7.1 CSS and Inter / JetBrains Mono bundled offline; `tools/build-themes.mjs` → `themes.css` + `ThemeCatalog`; `ThemeService` (test-first) and live theme apply; native dark title-bar tint; `shell-status-bar` wireframe and `shell-title-bar` screenshots (both Approved); `capture-targets`, `pass`, registry Target column; CI fixed (LFS icon) and green.
- **Files affected:** see [session close report](phase-reports/phase-02-foundation/sessions/2026-12-01_s03_CLOSE.md).
- **Build/tests run:** build 0 warnings; 44 tests passed; `app-smoke` OK (fonts, Tabler, 4 themes in the real window); GitHub CI run 46600384762 `success`; `capture-targets` and `pass` failure paths run.
- **Problems and diagnosis:** push rejected (credential lacked `workflow` scope; re-authenticated); CI CS7065 (LFS icon pointer on the runner; fetch that file in CI); three false failures in the new smoke check (transition, oklch, hover).
- **Decisions:** nested `:root[data-theme]` CSS without `!important`; themes.json single source + CI `--check`; latin/latin-ext fonts only; PrintWindow capture of the app's own window; target approval in `approved.json` (details in the Close Report).
- **Next steps:** P02-UI-01 `button`: Router + specimen route, target page, owner approves target, build, `npm run pass -- button`. Sonnet 5.5.
- **Owner explanation/review needed:** s03 decisions; Tabler icons decision; the Phase 1 pull request; look at the dark title bar once.



## 2026-12-01 — P02 s04: first UI-GATE passes (button, form-controls, card, data-table), Monaco bundled

- **Status:** Partially completed (by design). Phase 2 at 27/50 (54 %). P02-UI-01 to UI-04 and P02-13 ticked.
- **Changes made:** Router + visual-test-only specimen route `/visual/{id}/{state}`; components `AppButton`, `TextInput`/`SelectInput`/`CheckInput`, `AppCard`, `DataTable`/`SortHeader`/`Pagination`, first `Icon` (D-033); targets for four elements; Monaco 0.58.0 bundled offline with `MonacoEditor` following the theme; `capture-targets` shows scrollbars; `pass` retries the first navigation once.
- **Files affected:** see [session close report](phase-reports/phase-02-foundation/sessions/2026-12-01_s04_CLOSE.md).
- **Build/tests run:** build 0 warnings; 44 tests passed; `app-smoke` ×3 OK (incl. Monaco); four Playwright passes, all Match (max 0.052 % of pixels).
- **Problems and diagnosis:** card first run timed out once (cause unknown, retry added); data-table real Mismatch from hidden scrollbars in targets (tool fixed); shell heredoc quirks.
- **Decisions:** D-033 inline SVG icons; Monaco 14 MB bundle with trimmed languages; Tabler class names as component API; data-table target approved by the agent under the owner's delegation (owner reviews).
- **Next steps:** UI-05 `status-badge` onwards, one at a time; P02-12 switcher with UI-11; P02-14. Sonnet 5.5; start a fresh session.
- **Owner explanation/review needed:** the s04 decisions, the data-table approval, pushes, Phase 1 pull request.

- **s04 addendum:** CLAUDE.md HARD RULE 5 (session working mode, don't overdo, ask to refresh) added with hook and continuation-prompt support; data-table stretched / reverted / restored at the owner's request; `pass` gained a bottom-gap layout check for stretched elements; the owner's real window shows a smaller bottom margin than the test window (unreproduced, 1 unverified). See the Close Report addendum.

## 2026-12-01 s05 (Phase 02, auto-pilot)
- **Done:** UI-05 `status-badge` (`AppBadge`) and UI-06 `toast` (`AppToast`, `ToastHost`, `ToastService` + 5 unit tests) passed and ticked, 4 themes each.
- **Problems and diagnosis:** toast with three stacked toasts failed (0.67-1.22 %): fractional layout in the real app at 125 % scaling (hypothesis, measured via CDP) accumulating per toast; whole-pixel close button did nothing; the owner chose a single-toast target, which matched (0.14-0.31 %).
- **Decisions:** agent approved both targets (auto-pilot); errors never auto-dismiss; 0.5 % limit not raised; stacking and corner placement are not covered by the pass.
- **Next steps:** UI-07 `modal-dialog` onwards. Sonnet 5.5.
- **Owner review needed:** the two target approvals. Nothing pushed.

## 2026-12-01 — P02 s06: modal-dialog and dropdown (auto-pilot)

- **Status:** Completed for the planned scope. P02 31/50 (62 %).
- **Changes made:** P02-UI-07 `modal-dialog` (AppModal) and P02-UI-08 `dropdown` (AppDropdown, AppDropdownItem): static top-left targets approved by the agent, 4-theme passes all Match; READMEs added for folders missing them.
- **Unverified:** interactive behaviour of both components and ToastHost; the data-table stretch (s04). Nothing pushed.
- **Close Report:** [s06](phase-reports/phase-02-foundation/sessions/2026-12-01_s06_CLOSE.md)

## 2026-12-01 — P02 s07: empty-state, loading-indicator, alert-validation; data-table reverted (auto-pilot)

- **Status:** Completed for the planned scope. P02 32/50 (64 %).
- **Changes made:** P02-UI-09: `AppEmptyState`, `AppSkeleton`/`AppPlaceholder`/`AppSpinner`, `AppAlert` (`Components/Feedback`), 5 icons; static targets approved by the agent, 4-theme passes all Match (max 0.10 %). Owner request: data-table reverted to its original (non-stretched) design, re-passed.
- **Unverified:** behaviour of the new components (visual-only pass; spinner/glow animation not compared); `ToastHost`, `AppModal`, `AppDropdown` still not seen working. Not pushed (s06 close commit and this session's commits are local).
- **Close Report:** [s07](phase-reports/phase-02-foundation/sessions/2026-12-01_s07_CLOSE.md)

## 2026-12-01 — P02 s08: navigation sidebar; visual-test GPU drift fixed (auto-pilot)

- **Status:** Completed for the planned scope (UI-10); closed at the owner's choice to refresh. P02 33/50 (66 %).
- **Changes made:** P02-UI-10: `NavSidebar`, `NavSection`, `NavItem`, `SidebarUser`, `UserInitials` (7 unit tests), 6 icons, logo in `wwwroot/img`; teacher-role target approved by the agent; 4-theme pass Match. `pass.mjs` waits for `[data-pass-ready]` attached (fixed-position specimens).
- **Problems and diagnosis:** re-passing older elements showed `button`/`card`/`form-controls` (s04) drifted to 0.9–2.9 %. Not s08's harness change (same result with the old script); targets re-render byte-identical; a CDP probe showed identical layout. Cause: GPU vs software painting of anti-aliased edges. Fix (owner chose "fix now"): `--disable-gpu` in `--visual-test` mode only. All 12 elements re-passed, 11 at 0 px.
- **Build/tests run:** build 0 warnings; fast tests 46/46; app-smoke OK (normal and visual-test); registry 72; check-readmes.
- **Unverified:** sidebar behaviour (not wired); why the GPU path changed. Not pushed.
- **Close Report:** [s08](phase-reports/phase-02-foundation/sessions/2026-12-01_s08_CLOSE.md)

## 2026-12-01 — P02 s09: top bar and theme switcher; two pass-harness faults fixed (auto-pilot)

- **Status:** Completed for the planned scope (UI-11, P02-12); closed at the owner's choice to refresh. P02 35/50 (70 %).
- **Changes made:** P02-UI-11: `TopBar` (breadcrumb + switcher), target approved by the agent, 4-theme pass at 0 px. P02-12: `ThemeSwitcher` (palette button + `AppDropdown` of the four themes) replaces the temporary `<select>`; app-smoke drives it and checks the choice survives a restart. `AppDropdown` gained `ToggleContent`/`MenuEnd`; `AppDropdownItem` passes extra attributes.
- **Problems and diagnosis:** a failed build let `pass` run the old exe, whose "No specimen" page matched the mostly empty target at 0.39 %: a missing specimen is now always a Mismatch. The first captured theme was 1 px low because viewport emulation came after the first navigation: now set before it. All 13 elements re-passed (12 at 0 px).
- **Build/tests run:** build 0 warnings; fast tests 46/46; app-smoke OK in all three modes; passes for 13 elements; registry 72; check-readmes.
- **Unverified:** the switcher used by a person in the real window; the top bar next to the sidebar (UI-12). Not pushed.
- **Close Report:** [s09](phase-reports/phase-02-foundation/sessions/2026-12-01_s09_CLOSE.md)

## 2026-12-02 — P02 s10: shell layout (sidebar + top bar + content), routing (auto-pilot)

- **Status:** Completed for the planned scope (UI-12); stopped before UI-13 to ask about a refresh. P02 36/50 (72 %).
- **Changes made:** P02-UI-12: `AppShell`, `ShellLayout`, `BareLayout`, `PageHeader`, `PageBody`, `NavCatalog`/`ShellRole` (Teacher rows, unit-tested), `SectionPage` placeholder for the five sidebar routes; `Home.razor` removed; `ToastHost` in the shell. Target approved by the agent, 4-theme pass at 0 px; sidebar, top bar and card re-passed at 0 px. app-smoke now clicks every sidebar row and checks active row, breadcrumb, title and layout geometry. s09 commits pushed at the start.
- **Problems and diagnosis:** `SectionPage` kept a stale title when the route changed (parameterless component reused by Blazor); found by app-smoke, fixed with a LocationChanged handler.
- **Build/tests run:** build 0 warnings; fast tests 58/58; app-smoke OK in all three modes; passes for 4 elements; registry 72; check-readmes.
- **Unverified:** toast/modal/spinner/glow/alert still not seen working (no page triggers them); routed pages not used by a person. Not pushed.
- **Close Report:** [s10](phase-reports/phase-02-foundation/sessions/2026-12-02_s10_CLOSE.md)

## 2026-12-02 — P02 s11: startup splash, component test page, modal Escape fix (auto-pilot)

- **Status:** Completed for the planned scope (UI-13 and the approved test page); stopped before P02-14 to ask about a refresh. P02 37/50 (74 %).
- **Changes made:** P02-UI-13: `StartupSplash` component and the same static markup in `index.html` (replaces "Loading..."); target approved by the agent, 4-theme pass at 0 px. New `/dev/components` (visual-test mode only) and app-smoke checks for toast, modal, spinner, skeleton, alert. `AppModal` now takes focus when it opens.
- **Problems and diagnosis:** Escape did not close the modal (found by the new check; no focus inside the dialog); the focus fix put a ring round the dialog and moved the modal pass to 2940 px (theme `:focus-visible` rule is `!important`; fixed with a more specific rule). The first splash pass was 0.2 % off because the splash was not centred (no height on the wrapper).
- **Build/tests run:** build 0 warnings; 68 tests; app-smoke OK in `--visual-test` and normal mode; passes for splash and modal (0 px x4); registry 72; check-readmes.
- **Unverified:** splash in the real window before Blazor boots; spinner/glow moving; toast auto-dismiss after 6 s. Not pushed.
- **Close Report:** [s11](phase-reports/phase-02-foundation/sessions/2026-12-02_s11_CLOSE.md)


## 2026-12-02 — P02 s12: toolchain status page and error page (auto-pilot)

- **Status:** Completed for the planned scope (UI-14, UI-15); stopped before P02-14. P02 39/50 (78 %).
- **Changes made:** P02-UI-14: `ToolchainTable` and page `/toolchains` (no sidebar row; `NavCatalog.FindPage` for the breadcrumb), `ToolchainService` registered in the app (it was not), "Check again". P02-UI-15: `ErrorPage`, Not Found page uses it, a start-up database failure now shows the error page in the window instead of a message box and exit. Targets approved by the agent; both 4-theme passes Match.
- **Problems and diagnosis:** the first error-page pass showed 0.17 %: a real text difference ("Go back" vs "go back"), found from the diff image; `container-slim` squeezed the text column (target re-captured).
- **Build/tests run:** build 0 warnings; 70 tests; app-smoke OK normal, `--visual-test`, and new `--broken-db`; registry 72; check-readmes.
- **Unverified:** the real service reporting a missing language (P02-22); error page in a GPU-painted window; other start-up failures (P02-21). Not pushed.
- **Close Report:** [s12](phase-reports/phase-02-foundation/sessions/2026-12-02_s12_CLOSE.md)

## 2026-12-02 — P02 s13: contrast scan of our own pages, broken-path and hidden-toolchain checks (auto-pilot)

- **Status:** Completed for the planned scope (P02-14, P02-21, P02-22). P02 42/50 (84 %).
- **Changes made:** shared `contrast-scan.mjs` (theme-check now imports it); new `npm run app-contrast` (real app, 4 themes x 11 states, `--inject-fault`); app-smoke modes `--broken-db-path` and `--hide-java`. No app code changed.
- **Results:** 44 combinations, 0 contrast failures; scanner proven able to fail; broken database path and hidden Java both give plain, actionable messages.
- **Unverified / gaps:** the scan does not measure the toast X, skeleton bars or sidebar active row (active row is a 4 %/12 % tint, barely visible: owner decision); window content area is 1352x730; Java message mentions a Settings screen that does not exist. Not pushed.
- **Close Report:** [s13](phase-reports/phase-02-foundation/sessions/2026-12-02_s13_CLOSE.md)

## 2026-12-02 — P02 s14: phase-close checks (auto-pilot, owner only)

- **Status:** Agent part of the close done. P02 47/50 (94 %). P02-20, P02-23, P02-CLOSE-06 wait for the owner.
- **Changes made:** full regression (17/17 no Mismatch; 3 elements needed a one-at-a-time re-run, cause unknown); `dotnet test` 73/73; `/code-review` 10 findings, 3 fixed test-first (locked settings file, error-toast eviction) or guarded (`OnExit`), 7 carried to Phase 3; baselines copied to `design/baselines/phase-02/`; new ARCHITECTURE/SETUP/TESTING docs; `design-md.mjs` emits rule 5. Owner decision: sidebar active row stays.
- **Unverified / gaps:** `OnExit` guard untested; drift cause unknown; real window not seen by the agent; questions (b) Java message, (c) content size open. Not pushed.
- **Close Report:** [s14](phase-reports/phase-02-foundation/sessions/2026-12-02_s14_CLOSE.md) · [Phase Closing (draft)](phase-reports/phase-02-foundation/PHASE_CLOSING.md)

## 2026-12-02 — P02 s15: owner checks and PR preparation (auto-pilot, owner only)

- **Status:** P02 49/50 (98 %). Only CLOSE-06 (PR, Shem's review, merge, tag) is left.
- **Changes made:** toolchain messages point to `ToolchainOverrides` in settings.json (test updated); P02-20 ticked from owner screenshots; P02-23 ticked by the owner; PR description written; push of s13-s15 to `codenametempest14` (owner yes).
- **Unverified / gaps:** `OnExit` guard untested; rewording not seen in the running app.
- **Close Report:** [s15](phase-reports/phase-02-foundation/sessions/2026-12-02_s15_CLOSE.md)
- **Close (s15, later):** PR #5 merged into `main` (`52f4479`), tag `phase-02-complete` pushed, P02-CLOSE-06 ticked. Phase 2 is 50/50.

## 2026-12-02 — P03 s16: Phase 3 opened, adapter contract

- **Status:** Partially completed (auto-pilot, owner only, no push by the owner's request)
- **Goal:** plan Phase 3 with the owner, open it, write the execution contract.
- **Changes made:** Phase 3 plan approved in plan mode; Opening Report and brief; P03-OPEN-01/02/03/05/06 and P03-01 ticked (OPEN-04 left open); `ExecutionContract.cs` with 9 tests (82/82 pass).
- **Next:** P03-02..06, test-first. Close Report: `documentation/phase-reports/phase-03-execution-engine/sessions/2026-12-02_s16_CLOSE.md`.

## 2026-12-02 — P03 s17: per-run folder (P03-02) and process runner (P03-03)

- **Status:** Partially completed (Phase 3 at 8/32; auto-pilot, owner only; stopped at a clean point before P03-04)
- **Goal:** P03-02 and P03-03 test-first; P03-04 if room (left for a fresh session).
- **Changes made:** `RunWorkspace` (random folder per run under `AppPaths.RunsFolder`, delete with retry, start-up sweep of leftovers older than 10 min, wired in `App.xaml.cs`); `SandboxedProcessRunner` (argument list, stdin, both outputs read at once, exit code, duration, `CouldNotStart`); stand-in program `tests/AdAstra.FakeProgram`; app-smoke checks the sweep in the real app.
- **Files affected:** see [session close report](phase-reports/phase-03-execution-engine/sessions/2026-12-02_s17_CLOSE.md).
- **Build/tests run:** `dotnet build` 0 warnings; `dotnet test` 100/100 (18 new, red first); mutation: sequential output reads make 2 runner tests fail (deadlock); `npm run app-smoke -- --visual-test` APP SMOKE OK.
- **Problems and diagnosis:** a `sed` with backslashes silently did nothing (redone with Edit); the mutation run hung on a stuck child process until it was killed by hand (what P03-04 fixes).
- **Decisions:** s17 decisions 1–7 in the Close Report (runs folder location, cleanup policy, real clock for sweep/duration, FakeProgram, name kept with warning, no token until P03-06, environment trimmed in P03-15).
- **Next steps:** OPEN-04 web check, then P03-04 Job Object tree kill (Opus 5.5).
- **Owner explanation/review needed:** decisions 1–7; rename `ISandboxedProcessRunner` → `IUntrustedProcessRunner`?

## 2026-12-02 — P03 s18: OPEN-04, P03-04 timeout + Job Object tree kill, P03-05 output cap

- **Status:** Partially completed (by design: a few items, auto-pilot, owner only, Opus 5.5)
- **Changes made:** OPEN-04 web check (Microsoft Learn Job Object / CreateProcessW / attribute-list pages; findings in the
  Opening Report). The runner now starts programs with CreateProcessW already inside their own Job Object (job list +
  handle list): timeout → `TimedOut` with the whole tree killed, leftovers killed after a normal exit, per-process memory
  cap, no crash dialog, full path required. Output cap: one byte budget for stdout + stderr, crossing it kills the run.
- **Files affected:** see [session close report](phase-reports/phase-03-execution-engine/sessions/2026-12-02_s18_CLOSE.md).
- **Build/tests run:** `dotnet build AdAstra.slnx` 0/0; `dotnet test` 110/110; red first for both items; four mutations each caught.
- **Problems:** a mutation build that switched off warnings-as-errors was blocked by the permission check; redone with the rule on.
- **Decisions:** s18 decisions 1–8 in the Close Report (own CreateProcessW, inherit only the pipes, kill leftovers at exit,
  no PATH search, required timeout, no crash dialog, shared output budget, no process-count limit yet).
- **Next steps:** P03-06 cancellation (+ carry-over #2), then the Python adapter (P03-07).
- **Owner explanation/review needed:** decisions 1–8; `UntrustedProcessRunner.cs`, `JobObject.cs`.

## 2026-12-02 — P03 s19 (reconstructed in s20): P03-06 cancellation

- **Status:** Completed. **Changes:** `RunAsync(spec, CancellationToken)` → `ProcessEnd.Cancelled`, whole job killed; `SystemProcessRunner` kills the tree on cancel (Phase 2 carry-over). **Tests:** `dotnet test` 115/115 (re-run in s20). Close Report was missing; reconstructed: [s19 close](phase-reports/phase-03-execution-engine/sessions/2026-12-02_s19_CLOSE.md).

## 2026-12-02 — P03 s20: shared LanguageExecutor, P03-07 Python, P03-08 C

- **Status:** Partially completed (by design: few items, auto-pilot, owner only, Sonnet 5.5)
- **Changes made:** `LanguageExecutor` + `ILanguageAdapter` (run folder, build step, limits, outcome mapping, cleanup); `PythonAdapter` (syntax-check step, `-X utf8 -I -B`); `CAdapter`.
- **Files affected:** see [session close report](phase-reports/phase-03-execution-engine/sessions/2026-12-02_s20_CLOSE.md).
- **Build/tests run:** build 0/0; `dotnet test` 162/162 incl. real Python and GCC matrices; mutations caught (one `-lm` caveat).
- **Problems:** heredoc mangled `\n` in C test sources (fixed with a script file); a stray `python` Store-stub call hung and was killed.
- **Decisions:** s20 decisions 1–8 in the Close Report.
- **Next steps:** C++ (P03-09), Java (P03-10), C# (P03-11); then grading (P03-12..14).
- **Owner explanation/review needed:** decisions 1–8; push of `bf4a566` and the s20 commits.

## 2026-12-02 — P03 s21: pipeline performance benchmark (owner request)

- **Status:** Completed (no checklist item ticked). **Changes:** `tools/pipeline-bench/` (stand-alone benchmark + SVG report); results in `documentation/phase-reports/phase-03-execution-engine/performance/`.
- **Result:** pipeline overhead ≈ 14 ms/run; Python 111 ms, C 289 ms typical; 47 / 16 runs/s peak; no leaks. **Defect found:** thread-pool starvation at 64 concurrent runs (false `TimedOut`); proven by experiment; fix awaits the owner's decision ([s21 close](phase-reports/phase-03-execution-engine/sessions/2026-12-02_s21_CLOSE.md)).
- **Owner decision:** fix = options (a) and (b) merged, as the owner listed them: (a) pipe reads on their own long-running threads, (b) pipes opened for overlapped I/O; done next session (s22).
- **Decisions 1–8 re-checked against the benchmark (owner request):** 1, 3, 4, 5, 6 (C), 8 confirmed; 2 confirmed with cost corrected (~51 ms); 7 revised (starvation). Follow-ups queued for s22 in CURRENT_STATE.
- **Owner accepted the benchmark-based verdicts as the decisions (s21).** Python single-process option still needs an explicit yes.

## 2026-12-02 — P03 s22: runner starvation fix (overlapped pipes)

- **Status:** Completed (session goal); checklist unchanged at 14/32.
- **Goal:** fix the s21 defect (thread-pool starvation at ~64 concurrent runs) per the owner's decision (b)+(a).
- **Changes made:** `Running/ChildPipe.cs` (overlapped named pipes, one instance, remote clients refused; fallback anonymous pipes on dedicated threads); runner uses it; `Win32.cs` named-pipe calls; `UntrustedProcessRunnerLoadTests`; benchmark report s22.
- **Files affected:** see [session close report](phase-reports/phase-03-execution-engine/sessions/2026-12-02_s22_CLOSE.md).
- **Build/tests run:** load test red ×2 on the old runner (6.5/6.6 s vs 3 s), green both modes; mutation caught (6.1 s); `dotnet test` 166/166; `node tools/pipeline-bench/run.mjs`: mixed x64 0 wrong of 400 (s21: 22), 0 of 2,041.
- **Problems and diagnosis:** the first two test shapes passed on the broken runner; a probe showed 112 queued reads and a late-firing (starved) timeout timer, so the test asserts time-to-finish rather than outcome.
- **Decisions:** s22 decisions 1–7 (Close Report), awaiting the owner's review.
- **Next steps:** C-overhead measurement, P03-09 C++, P03-10 Java, P03-11 C#.
- **Owner explanation/review needed:** s22 decisions; push of s22 commits.


## 2026-12-02 — P03 s23: C overhead measured, P03-09 C++, abort fix

- **Status:** Completed (session goal); checklist 14 → 15/32.
- **Goal:** measure the s21 C overhead; P03-09 C++ adapter.
- **Changes made:** `--overhead` experiment in `tools/pipeline-bench`; `CppAdapter` (`-std=c++17 -O1 -static`); `MinGwAbortHelper` + `LanguagePlan.ExtraFiles` (C and C++); new tests `CppAdapterTests`, `CppMatrixTests`, C assert test, executor extra-files test.
- **Files affected:** see [session close report](phase-reports/phase-03-execution-engine/sessions/2026-12-02_s23_CLOSE.md).
- **Build/tests run:** overhead experiment 2 × 30 runs; objdump on dynamic vs static g++ builds; red first (CS0246; exit 0xC0000409 vs 3); two mutations caught; `dotnet test` 184/184 twice.
- **Problems and diagnosis:** the C overhead (~72 ms) is the first start of each new exe, not folder deletion. The full suite showed an uncaught C++ exception ending TimedOut with main.exe locked: `abort()` fast-fails into Windows Error Reporting; fixed with a start-up helper.
- **Decisions:** s23 decisions 1–5 (Close Report), awaiting the owner's review.
- **Next steps:** P03-10 Java, P03-11 C#.
- **Owner explanation/review needed:** s23 decisions (esp. `-static` and the abort helper); push of the s23 commits.

## 2026-12-02 — P03 s24: P03-10 Java adapter, carry-over #7

- **Status:** Completed (session goal); checklist 15 → 16/32.
- **Goal:** P03-10 Java adapter; fix carry-over #7 (`ToolchainService` java probe).
- **Changes made:** `JavaAdapter` (`javac` → `java -cp . Main` from the same JDK folder; heap 3/4 of the memory cap; UTF-8 flags; SerialGC, no perf data, no core dump; C1-only javac); `ToolchainService` checks only the java next to javac and resolves Oracle's javapath stub via `java.home`; tests `JavaAdapterTests`, `JavaMatrixTests`, 2 `ToolchainServiceTests`.
- **Files affected:** see [session close report](phase-reports/phase-03-execution-engine/sessions/2026-12-02_s24_CLOSE.md).
- **Build/tests run:** experiments through the real runner (memory caps, encoding, JVM crash, timings); red first (stub adapter; #7 test found the PATH java); two mutations caught; real detection resolved `jdk-24\bin\javac.exe`; `dotnet test` 208/208 twice.
- **Problems and diagnosis:** without `-Xmx` the JVM commits 1/64 of RAM at start and failed under a 128 MB Job Object cap (would have been the student's error); piped stdout was Cp1252. Both fixed and covered by tests.
- **Decisions:** s24 decisions 1–6 (Close Report), awaiting the owner's review.
- **Next steps:** P03-11 C# (measure first), then P03-12.
- **Owner explanation/review needed:** s24 decisions (esp. heap 3/4 and `public class Main`); push of the s24 commits.

## 2026-12-02 — P03 s25: P03-11 C# adapter, stack-overflow guard

- **Status:** Completed (session goal); checklist 16 → 17/32.
- **Goal:** P03-11 C# adapter, matrix green.
- **Changes made:** `CSharpAdapter` (csc.dll on the dotnet host with a response file, `-optimize-`, `-pathmap`, then `dotnet main.dll`); `DotnetLayout`; `LanguagePlan.RunFolder` placeholder filled by `LanguageExecutor`; helper file with implicit usings, UTF-8, invariant culture and a stack-overflow guard; tests `CSharpAdapterTests`, `DotnetLayoutTests`, `CSharpMatrixTests`, 1 executor test.
- **Files affected:** see [session close report](phase-reports/phase-03-execution-engine/sessions/2026-12-02_s25_CLOSE.md).
- **Build/tests run:** measurements by hand (`dotnet build` vs csc, optimisation vs line numbers, encoding, crashes); two mutations caught; stack-overflow test red first; integration project 3/3 and `dotnet test` 240/240 twice after the fix, no new WER report.
- **Problems and diagnosis:** `dotnet build` compiled in a shared server outside the Job Object (not used). Under parallel load a .NET stack overflow went through Windows Error Reporting (TimedOut, main.dll locked); a managed handler is refused by the runtime, so a small x64 machine-code handler ends the program first. Two sessions (`ad-astra-90` and a recovery session) worked on the same files at once; resolved by hand-over, nothing lost.
- **Decisions:** s25 decisions 1–5 (Close Report), awaiting the owner's review.
- **Next steps:** P03-12 comparison policies (tests first), then P03-13.
- **Owner explanation/review needed:** s25 decisions (esp. `-optimize-` and the machine-code guard); push of the s25 commits.

## 2026-12-03 — P03 s26: P03-12 output comparison policies

- **Status:** Completed (session goal); checklist 17 → 18/32. Auto-pilot, owner only; Sonnet 5.5.
- **Goal:** P03-12 comparison policies (exact, ignore trailing whitespace, numeric tolerance), tests first.
- **Changes made:** `ComparisonPolicy` (kind, tolerances, `Describe()`) and `OutputComparer.AreEqual` (pure); `OutputComparerTests` 75.
- **Files affected:** see [session close report](phase-reports/phase-03-execution-engine/sessions/2026-12-03_s26_CLOSE.md).
- **Build/tests run:** red first (types missing); four mutations, one survived and led to a new test; `dotnet test` 315/315.
- **Problems and diagnosis:** the "larger number" rule was not pinned by the first tests (mutation survived). Finding: C/C++/Java print CRLF on Windows, so Exact against raw output would fail correct programs.
- **Decisions:** s26 decisions 1–6 (Close Report); decision 4 (where to normalise CRLF) needs the owner.
- **Next steps:** settle decision 4, then P03-13 scoring (tests first).
- **Owner explanation/review needed:** s26 decisions 1–4; push of the s26 commits.

## 2026-12-03 — P03 s27: CRLF normalised in the executor; P03-13 scoring

- **Status:** Completed (session goal); checklist 18 → 19/32. Auto-pilot, owner only; Sonnet 5.5.
- **Goal:** settle s26 decision 4 (owner: recommended option), then P03-13 scoring, tests first.
- **Changes made:** `LanguageExecutor` turns CRLF into LF in compile output, stdout, stderr; `ScoreCalculator` (`Calculate`, `Passed`, `ScoringMode`, `QuestionScore`); 1 + 22 new tests.
- **Files affected:** see [session close report](phase-reports/phase-03-execution-engine/sessions/2026-12-03_s27_CLOSE.md).
- **Build/tests run:** red first both times; six mutations all caught; `dotnet build` clean; `dotnet test` 338/338.
- **Problems and diagnosis:** shell heredocs lost C# `\r\n` escapes (twice); fixed with Edit. The "commits not pushed" note in CURRENT_STATE was stale again.
- **Decisions:** s27 decisions 1–7 (Close Report), awaiting the owner; 3 (rounding) and 6 (Success AND match) are the real choices.
- **Next steps:** P03-14 (application vs student errors), then P03-15/16 with Opus.
- **Owner explanation/review needed:** s27 decisions; push of the s27 commits.

## 2026-12-03 — P03 s28 (auto-pilot, owner only, Sonnet 5.5)
- **Done:** P03-14 ticked: InternalError runs are NotGraded (left out of the score, score provisional); 348/348 tests; three mutations caught.
- **Decisions:** owner chose exclude-and-retry; s28 Close Report decisions 2–5.
- **Next steps:** P03-15/16/17 with Opus, then the closing stress test.
- **Owner explanation/review needed:** s28 decisions; push of the s27 and s28 commits.

## 2026-12-03 — P03 s29 (auto-pilot, owner only, Opus 5.5)
- **Done:** P03-15 + P03-16 ticked: `documentation/SECURITY.md` (12 enforced protections with tests, 10 gaps with evidence, isolation options from Microsoft Learn, recommendation); `UntrustedProcessRunnerIsolationTests` 7 (1 enforced, mutation caught; 6 gap tests incl. a WMI escape); 355/355 twice.
- **Problems and diagnosis:** two s25-flaky runner tests failed every full run once the new tests added load (1–1.5 s limits shorter than two .NET start-ups); raised to 5 s. A PowerShell probe of the PC's virtualization was blocked by the permission check; not needed (Windows Home has no Windows Sandbox).
- **Decisions:** s29 decisions 1–7 (Close Report); 6 = proposal that hidden-test runs on the host use a separate low-privilege account (owner decides).
- **Next steps:** owner answers SECURITY.md §7; P03-17 `/security-review`; closing stress test.
- **Owner explanation/review needed:** SECURITY.md §1/§2/§7, s29 decisions; push of the s29 commits.

## 2026-12-03 — P03 s30 (auto-pilot, owner only, Opus 5.5)
- **Done:** owner answered SECURITY.md §7: runner hardening built (D-034): fixed minimal environment (G1 closed, E13), at most 10 processes per run and one memory cap for the whole run (G4 closed, E14/E5), UI limits on the job with a nesting fallback (G6 narrowed, E15); host plan accepted (D-035, not built). Tests red before green, two mutations caught; 360/360 twice. s29 commits pushed. [Close Report](phase-reports/phase-03-execution-engine/sessions/2026-12-03_s30_CLOSE.md)
- **Problems and diagnosis:** load test failed in 3 of the first 5 full runs (not alone, not in the last 4); the environment change was measured not to slow start-up; likely load from a fresh exe and a first heavy version of the memory test; not proven. Measured: this editor's processes run inside a Job Object; a UI-limited job inside a UI-limited job fails with ERROR_NOT_SUPPORTED (fallback added).
- **Decisions:** D-034, D-035; s30 decisions 1–8 (Close Report).
- **Next steps:** P03-17 `/security-review`; closing stress test; Phase 3 close.
- **Owner explanation/review needed:** s30 decisions; push of the s30 commits.

## 2026-12-03 — P03 s31 (auto-pilot, owner only, Opus 5.5)
- **Done:** P03-17 ticked. `/security-review` on the s30 diff found nothing new; a second pass over all of `AdAstra.Execution` found one real problem, fixed test-first: a C/C++ `main.exe` too big for the memory cap was refused by Windows (error 1455) and graded InternalError → NotGraded; now RuntimeError (SECURITY.md E16; notes in §7b). Closing stress test (`tools/stress-test`, 100 students × 5 runs): 145 and 140 of 500 runs TimedOut under load although the program was fine; nothing else broke; the fault run proved the checks can fail; 16 students gave 0 problems.
- **Build/tests run:** `dotnet test` 366/366 twice; new tests red before the fix; 6 stress-tool runs; Fast tests 284/284 on a quiet PC.
- **Problems and diagnosis:** Fast tests (Stop hook) failed 4 timing tests while the stress test loaded the PC; one wrong expectation in my Python catalogue case; the permission classifier blocked two read-only system queries (not worked around).
- **Decisions:** s31 decisions 1–7 (Close Report); no fix for the load timeouts until the owner chooses.
- **Next steps:** owner decides on stress finding 1; P03-UI-01 ruling; P03-F01/F02; Phase 3 close.
- **Owner explanation/review needed:** [stress-test report](phase-reports/phase-03-execution-engine/2026-12-03_s31_STRESS_TEST.md), [s31 Close Report](phase-reports/phase-03-execution-engine/sessions/2026-12-03_s31_CLOSE.md); push of `853e02f` + the close commit.

## 2026-12-03 — P03 s32 (auto-pilot, owner only, Opus 5.5)
- **Done:** owner chose stress option (a): `ConcurrencyLimitedExecutor` (D-036), at most one run per core inside the engine, the wait not timed; stress re-run 0 and 0 load-caused TimedOut of 500 (s31: 145/140; control without the limit: 110). P03-UI-01 ruled (not built). P03-F01/F02 ticked with acceptance tests (`FivePlatformAcceptanceTests`, `ComparisonPolicyPerTestAcceptanceTests`).
- **Build/tests run:** concurrency tests red first (CS0246), 2 mutations caught; acceptance tests green at once (behaviour existed), 2 mutations caught; `dotnet test` 372/372 then 377/377; 3 stress-tool runs.
- **Problems and diagnosis:** xUnit1051 build error in my new test (fixed); `check-readmes` lists local-only `.qodo/` and git-ignored `TestResults/` (left alone).
- **Decisions:** D-036; s32 decisions 1–7 (Close Report).
- **Next steps:** Phase 3 close, P03-CLOSE-01..06.
- **Owner explanation/review needed:** [s32 Close Report](phase-reports/phase-03-execution-engine/sessions/2026-12-03_s32_CLOSE.md), stress report §1b; push of `98bba29`, `4a18d48` + the close commit.

## 2026-12-03 — P03 s33 (auto-pilot, owner only, Opus 5.5)
- **Done:** s32 commits pushed (owner yes). Phase 3 close begun: **CLOSE-03 ticked** (`/code-review` medium on the phase diff: 10 findings; fixed 1 (pipe handle copied out of the job hung the run: reproduced, bounded 2 s drain, SECURITY.md E17), 6 (trim only spaces/tabs), 5 (false isolation comment), 10 (cleanup); 6 carried). **CLOSE-01 BLOCKED**: 8 of 17 Phase 2 elements Mismatch; the tagged Phase 2 code renders identically, so the machine changed, not the code. CLOSE-02 ready, not ticked (goes with the Closing Report).
- **Build/tests run:** 0 warnings; `dotnet test` 377 → 381 → 382, all passed; red first for both fixes (4 comparer cases; drain test 20 s TimeoutException); `pass` on 17 elements (twice for 8) and on the Phase 2 code in a temp worktree (8).
- **Problems and diagnosis:** rendering drift since 2026-12-02 (hypothesis: display/DPI/ClearType or a Windows update; not checked, auto mode refused the read-only commands). WebView2 and fonts ruled out.
- **Decisions:** s33 decisions 1–7 (Close Report).
- **Owner explanation/review needed:** [s33 Close Report](phase-reports/phase-03-execution-engine/sessions/2026-12-03_s33_CLOSE.md); display/Windows Update check; push of the s33 commits.

## 2026-12-03 — P03 s34 (auto-pilot, owner only, Opus 5.5 then Sonnet 5.5)
- **Done:** s33 commits pushed; CLOSE-04 (ARCHITECTURE execution flow, new DEBUGGING.md), CLOSE-05 (PHASE_CLOSING.md), CLOSE-02 ticked. P3 = 29/31, CLOSE-01 blocked, CLOSE-06 open.
- **Build/tests run:** none (documents only; 382/382 log from `0d799f2` still current).
- **Problems and diagnosis:** CLOSE-01 still waits for the owner's display / Windows Update / ClearType check.
- **Decisions:** s34 decisions 1–4 (Close Report).
- **Owner explanation/review needed:** [s34 Close Report](phase-reports/phase-03-execution-engine/sessions/2026-12-03_s34_CLOSE.md); PHASE_CLOSING.md; push of the s34 commits.

## 2026-12-03 — P03 s35 (auto-pilot, owner only, Sonnet 5.5 then Opus 5.5; continued in a second session)
- **Done:** owner found and restored a changed display scale; machine check (owner-run script) ruled out WebView2, updates, ClearType, fonts; re-capturing targets ruled out (byte-identical); `judgeVerdict` caps Acceptable deviations (test first, 6/6). CLOSE-01 still blocked: the Mismatch is a two-state race (Match or exactly the s33 count, per run).
- **Build/tests run:** `dotnet build` 0 errors; `npm run test-deviation` 6/6; `pass` on the 8 elements (runs s35, s35b).
- **Problems and diagnosis:** hypothesis: the s09 layout-at-125 % race in `pass.mjs` is back; unproven.
- **Decisions:** s35 decisions 1–3 (Close Report).
- **Owner explanation/review needed:** [s35 Close Report](phase-reports/phase-03-execution-engine/sessions/2026-12-03_s35_CLOSE.md); sign out/in; push of the unpushed commits.

## 2026-12-03 — P03 s36: CLOSE-01 done, cause of the regression Mismatch fixed

- **Status:** Completed (Phase 3 at 30/31; CLOSE-06 waits for the owner)
- **Goal:** three clean pass rounds for CLOSE-01, or diagnose the two-state race.
- **Changes made:** `pass.mjs` start-up/per-capture diagnostics; they paired every bad launch with dpr 1.25 and every good one with dpr 1 (24/24). Visual-test mode now forces `--force-device-scale-factor=1` (`VisualTestMode.BrowserArguments`, test red then green). P03-CLOSE-01 ticked; PHASE_CLOSING updated.
- **Files affected:** see [session close report](phase-reports/phase-03-execution-engine/sessions/2026-12-03_s36_CLOSE.md).
- **Build/tests run:** build 0 warnings; full `dotnet test` 383/383; Fast 299/299; app-smoke OK (normal, visual-test); pass 17/17 elements No Mismatch (s36k) and 3 clean rounds of the 8 (s36h/i/j); `judgeVerdict` checked with a throwaway `deviations.json`.
- **Problems and diagnosis:** rounds 2–3 had the s33 counts again; focus and CPU-load hypotheses not supported; the dpr diagnostic found the cause.
- **Decisions:** s36 decisions 1–6 (Close Report).
- **Next steps:** CLOSE-06 (sign-off, push, PR, tag).
- **Owner explanation/review needed:** s36 decisions 1 and 3; push approval.
- **Addendum (same session):** owner signed off Phase 3; PR #7 approved by Shem and merged (`8670884`); tag `phase-03-complete` pushed; **P03-CLOSE-06 ticked — Phase 3 complete (31/31)**. Stress-test rule stays Phase 3 only. Next: Phase 4 plan for owner approval.
- **Owner review:** s36 decisions 1–6 confirmed by the owner.

## 2026-12-03 — P04 s37: Phase 4 opened (plan approved, OPEN-01..06)

- **Status:** Completed (auto-pilot, owner only). No code changed.
- **Goal:** present the Phase 4 plan in plan mode, get it approved, open the phase.
- **Changes made:** plan approved with 4 owner choices (D-037 PBKDF2-SHA256 600k, D-038 first-run admin on the login page, D-039 ClosedXML, D-040 F-TCH-02 service only); Opening Report, brief, `PHASE_PLAN.md`; `DATABASE.md` (ERDs + 11 walkthroughs); checklist +P04-09 (theme on the account) and +UI-05..07; PHASE_INDEX brought up to date; CURRENT_STATE cut back to Phase 4.
- **Files affected:** see [session close report](phase-reports/phase-04-accounts/sessions/2026-12-03_s37_CLOSE.md).
- **Build/tests run:** none (docs only); `phase-report`, `check-readmes`.
- **Problems and diagnosis:** the OPEN-04 web re-check contradicted the plan twice (NIST rev 4: 15-char minimum for password-only; OWASP: generic message even when locked); raised as owner questions with defaults.
- **Decisions:** D-037..D-040; s37 decisions 1–6 (Close Report).
- **Next steps:** owner answers the 2 questions; P04-OPEN-07 targets; then P04-05/01/02 test-first.
- **Owner explanation/review needed:** s37 decisions, push of the s37 commits. The 2 questions were answered at the close: D-041 (password: 8+ with upper, lower, digit, special), D-042 (generic message).

## 2026-12-03 — P04 s38: OPEN-07 wireframe templates, P04-05 data-access pattern

- **Status:** Completed (auto-pilot, owner only; owner ended the session after P04-05).
- **Goal:** P04-OPEN-07, then P04-05.
- **Changes made:** 7 authored wireframe templates (login panel, account filter bar and table, create/edit, reset, change-password, confirm-destructive dialogs) + `shared-login` locked/first-run states, agent-approved, registry 79/79. New `AdAstra.Domain` project (entities moved), `IAppDbContext`/`IAppDbContextFactory` in Application (+ EF Core base package), `AppDbContextFactory` (FK on, pooling off) in DI. P4 8/40.
- **Files affected:** see [session close report](phase-reports/phase-04-accounts/sessions/2026-12-03_s38_CLOSE.md).
- **Build/tests run:** build OK; `dotnet test` 392/392; new tests red first (compile); FK-off and planted raw-SQL mutations both caught; `app-smoke` OK; captures OK; check-readmes (known folders only).
- **Problems and diagnosis:** capturing `shared-login` overwrote its live candidate images (restored); first table draft overflowed the content width (redesigned).
- **Decisions:** 10 in the Close Report (EF Core in Application, templates-not-targets for OPEN-07, account-table actions, …). No new D- number.
- **Next steps:** P04-01 migration (on a copy of an `Initial`-era database), P04-02 hasher; push needs the owner's yes.

## 2026-12-03 — P04 s39: P04-01 accounts migration, P04-02 PBKDF2 hasher

- **Status:** Completed (auto-pilot, owner only; stopped after the session goal on purpose).
- **Goal:** P04-01, then P04-02, both test-first.
- **Changes made:** `User`/`UserRole`/`AuditEvent`/`SystemSetting` + enums in `AdAstra.Domain`; mapping (NOCASE unique username, CHECK from enum names, RESTRICT FKs, UTC on read) and migration `Accounts` (CREATE only). `IPasswordHasher` (Application) + `Pbkdf2PasswordHasher` (Infrastructure, D-037: 600,000 iterations, NFKC, fixed-time compare), registered in DI. P4 10/40.
- **Files affected:** see [session close report](phase-reports/phase-04-accounts/sessions/2026-12-03_s39_CLOSE.md).
- **Build/tests run:** build 0 warnings; `dotnet test` 433/433; new tests red first (compile, then pending-model run-time red); 4 schema and 3 hasher mutations each caught by their own tests only; a copy of the real `Initial`-era database upgraded (integrity ok); `app-smoke` OK twice; check-readmes (known folders only).
- **Problems and diagnosis:** a wrong expected role order in a new test (enum order); two P02 tests hard-coded one migration (now read the shipped count).
- **Decisions:** 11 in the Close Report (enums as names + CHECK, UTC on read, NFKC, 10M iteration cap, dummy verify needed in P04-03, …); implementation note under D-037. No new D- number.
- **Next steps:** P04-03 authentication service, P04-03a/04 roles and Guard; push needs the owner's yes.

## 2026-12-03 — P04 s40: P04-03 authentication service

- **Status:** Completed (auto-pilot, owner only; owner chose to close after P04-03 instead of starting P04-03a).
- **Goal:** P04-03 test-first; P04-03a as a stretch only.
- **Changes made:** `AccountRules.cs` (`PasswordPolicy` D-041 with the `Accounts.PasswordMinimumLength` setting, never below 8; `UsernameRule` ASCII letters/digits/`._-`), `AuthenticationService` (sign-in with one shared failure object, D-042; one `Verify` per attempt with a dummy hash; lockout 5 → 15 min from `TimeProvider`; rehash; audit rows without secrets or typed unknown usernames; first administrator Teacher + Administrator, D-038/D-007; change password), registered in DI. P4 11/40.
- **Files affected:** see [session close report](phase-reports/phase-04-accounts/sessions/2026-12-03_s40_CLOSE.md).
- **Build/tests run:** build 0 warnings; `dotnet test` 488/488; new tests compile-red then stub-red (21/28, 25/27); 12 mutations each caught by their own tests only; end-to-end scan with the real PBKDF2 hasher finds no password in any stored row; `app-smoke` OK; check-readmes (known folders only).
- **Problems and diagnosis:** a `sed` left a blank first line (fixed before commit); unread primary-constructor parameters break the warnings-as-errors build of a stub (pragma on the stub only).
- **Decisions:** 12 in the Close Report (shared failure object, dummy verify for every failure, unknown usernames not stored, counter reset on lock, trimming, space as special, same-password refused, …). No new D- number.
- **Next steps:** P04-03a/04 `Actor`/`Permission`/`Guard`/`ICurrentSession` and role combinations (Opus 5.5); push needs the owner's yes.

## 2026-12-04 — P04 s41: P04-03a roles and P04-04 service-level guards

- **Status:** Completed (auto-pilot, owner only; ran on Sonnet 5.5 although Opus 5.5 was advised).
- **Goal:** P04-03a and P04-04, test-first.
- **Changes made:** `Authorization.cs` (`Permission`, `RoleRules`, `Actor`, `NotAuthorizedException`, `ICurrentSession`/`CurrentSession`, `Guard`, `AccountAdministrationService`); `ChangePasswordAsync` now takes the actor; three new `AccountError` values; DI registrations. P4 13/40.
- **Files affected:** see [session close report](phase-reports/phase-04-accounts/sessions/2026-12-04_s41_CLOSE.md).
- **Build/tests run:** build 0 warnings; `dotnet test` 526/526; compile-red first; 10 mutations each caught by their own tests only; `app-smoke` OK; check-readmes (known folders only).
- **Problems and diagnosis:** a live mutation was caught by the Stop hook (my own, restored); `mv` restore kept an old timestamp so MSBuild did not rebuild (touch fixes it); an unused-parameter mutation broke the warnings-as-errors build.
- **Decisions:** 8 in the Close Report (async `Guard`, refusal audit shape, permission table, actor-only password change, small administration service, session without events, last-admin rule, atomicity limit). No new D- number.
- **Next steps:** P04-08 audit scan, P04-06/07 backup and restore; push needs the owner's yes.

## 2026-12-04 — P04 s42: P04-08 secret scan, P04-06 backup, P04-07 restore

- **Status:** Completed (auto-pilot, owner only).
- **Goal:** P04-08, then P04-06 and P04-07, test-first.
- **Changes made:** `SecretLeakTests` (real PBKDF2 + real Serilog file; scans audit columns and log lines for passwords, typed unknown name, stored hashes; two canary tests); `IBackupService` + `SqliteBackupService` (online backup to `backups\adastra-<UTC>.db`, integrity check, staged and validated restore with `-before-restore` safety copy, sign-out, audit row in the restored database); `AppPaths.BackupFolder`; DI registration.
- **Files affected:** see [session close report](phase-reports/phase-04-accounts/sessions/2026-12-04_s42_CLOSE.md).
- **Build/tests run:** build 0 warnings; `dotnet test` 540/540; compile-red first; 5 mutations each caught by their own tests; `app-smoke` OK; check-readmes (known folders only).
- **Problems and diagnosis:** none that cost time; an uncommitted s36 Close Report edit that is not mine was left alone and asked about.
- **Decisions:** 6 in the Close Report (online backup, no `BackupRecords` table yet, restore order and migration-history check, actor column after restore, backup folder, scan scope).
- **Next steps:** P04-09, P04-UI-01 / UI-02; push needs the owner's yes.

## 2026-12-04 — P04 s43: P04-09 theme follows the account

- **Status:** Completed (auto-pilot, owner only; P04-UI-01 left for a fresh session).
- **Goal:** P04-09, test-first.
- **Changes made:** `ThemeService` reads and saves the theme on `Users.ThemeId` while someone is signed in and uses `settings.json` as the device default otherwise; `ICurrentSession.Changed` event; `AccountThemeTests` (10).
- **Files affected:** see [session close report](phase-reports/phase-04-accounts/sessions/2026-12-04_s43_CLOSE.md).
- **Build/tests run:** build 0 warnings; `dotnet test` 550/550; compile-red first; 2 mutations caught; `app-smoke` OK.
- **Problems and diagnosis:** none; the s36 Close Report edit that is not mine was left uncommitted and asked about again.
- **Decisions:** 5 in the Close Report (device default kept, session event, save equal choice, DB error fallback, optional constructor parameters).
- **Next steps:** P04-UI-01, P04-UI-02; push approved by the owner for `codenametempest14`.

## 2026-12-04 — P04 s44: P04-UI-01 password-field + avatar

- **Status:** Completed (auto-pilot, owner only).
- **Goal:** P04-UI-01, test-first, UI-GATE.
- **Changes made:** `PasswordField` (show/hide, strength bar from `PasswordPolicy`), `AppAvatar` (initials/icon, shapes, sizes, tint, status), 3 icons, 2 UI-GATE targets (agent-approved), specimens, dev-page demo, 5 new app-smoke checks.
- **Files affected:** see [session close report](phase-reports/phase-04-accounts/sessions/2026-12-04_s44_CLOSE.md).
- **Build/tests run:** build 0 warnings; compile-red first; `dotnet test` 581/581; Playwright pass No Mismatch (both, 4 themes); `app-smoke` OK; `theme-check` 0 failures; 3 mutations red in the new tests.
- **Problems and diagnosis:** the Playwright limit (0.5 % of the page) did not see square avatars drawn round (0.06 %); render tests cover small details. Proposal for a stricter small-element check is with the owner.
- **Decisions:** 7 in the Close Report (strength = unmet rules, no Tabler JS, no photos, no red border, agent-approved targets, render tests, dev page demo).
- **Next steps:** P04-UI-02 login; push needs the owner's yes.

- **Addendum (s44, owner yes):** D-043 local limit in `compare.mjs` (40 px per 32×32 tile), test-first; the square-avatar mutation is now a Mismatch; all 19 existing elements still pass.

## 2026-12-04 — P04 s45: P04-UI-02 shared-login (+ housekeeping)

- **Status:** Completed (auto-pilot, owner only).
- **Goal:** owner answers (push, revert the stray s36 edit, confirm reviews), then P04-UI-02, test-first, UI-GATE.
- **Changes made:** `LoginViewModel` (rules), `LoginPanel` + `/login` page, 3 UI-GATE targets (agent-approved), `AppButton` merges a caller's `class` (bug found by the first pass), `app-login` real-window check with `tools/seed-account`; s44 commits pushed (`81489d7..34ecc80`); s36 stray edit reverted; s37/38/41–44 reviews recorded as confirmed.
- **Files affected:** see [session close report](phase-reports/phase-04-accounts/sessions/2026-12-04_s45_CLOSE.md).
- **Build/tests run:** build 0 warnings; stub-red first; `dotnet test` 596/596; Playwright pass No Mismatch (12 captures, 0 px); `app-smoke` OK; `app-login` OK (real window, account theme applied); `theme-check` 0 failures; 7 mutations red in the new tests.
- **Problems and diagnosis:** first pass Mismatch = `AppButton` lost its `btn` classes when a caller added `class`; fixed test-first.
- **Decisions:** 8 in the Close Report (view-model, locked = hint after 3 failures, empty field message, template changes, AppButton merge, agent-approved targets, seed helper, redirect to `/`).
- **Next steps:** owner decides the start-up gate and the first-run screen (nothing sends a signed-out person to `/login`; a fresh install has no account); then P04-UI-03.

## 2026-12-04 — P04 s46: first-run screen + start-up gate (P04-UI-02b, 02c)

- **Status:** Completed (auto-pilot, owner only). Owner confirmed s45 and said yes to the gate and the first-run screen.
- **Goal:** first-run screen (D-038) and the start-up gate with the sidebar user and Sign out wired to the session; test-first, UI-GATE.
- **Changes made:** `FirstRunViewModel`, `FirstRunPanel` + `/first-run`, two new `shared-login` target states (agent-approved), `StartupGate` (pure rule) + `SessionGate` in `AppRoot`, `ICurrentSession.User`, real name and role in the sidebar, Sign out; `app-gate` real-window check; `app-login`, `app-smoke`, `app-contrast` now sign in first.
- **Files affected:** see [session close report](phase-reports/phase-04-accounts/sessions/2026-12-04_s46_CLOSE.md).
- **Build/tests run:** build 0 warnings; stub-red first; `dotnet test` 647/647 (+51); Playwright pass `shared-login` 20 Match, 0 px; `app-gate` 19 checks OK; `app-login`, `app-smoke` (5 modes), `app-contrast` (56 combinations), `theme-check` all OK; mutations red (one survivor on the view-model found and closed with a new test).
- **Problems and diagnosis:** card taller than 768 px (compacted); the gate broke three real-window scripts and `app-smoke`'s settings.json theme check (fixed: sign in, restart check proves the account theme); a mutation helper's backup path bug (restored, proved with `cmp`).
- **Decisions:** 9 in the Close Report.
- **Next steps:** P04-UI-03 `teacher-account-management`, then P04-UI-04; owner reviews the Close Report decisions and answers two questions (error-state scroll, dev pages in the shipped build).

## 2026-12-04 — P04 s47: account service, view model and modal focus trap (for P04-UI-03)

- **Status:** Partially completed, stopped at a clean point (step-by-step, owner only, Sonnet 5.5; owner: don't push yet).
- **Goal:** P04-UI-03 `teacher-account-management`; this session did the non-visual first half.
- **Changes made:** `AccountAdministrationService` gained list / create / rename / reset password (app-made temporary passwords via `TemporaryPassword`, shown once, never stored or audited); `AccountManagementViewModel` (dialogs, plain-word errors, no self role change or self deactivate); `AppModal` focus trap (`adAstra.trapFocus` in `index.html`, focus returns to the opener); `SecretLeakTests` covers create and reset.
- **Files affected:** see [session close report](phase-reports/phase-04-accounts/sessions/2026-12-04_s47_CLOSE.md).
- **Build/tests run:** build 0 warnings; stub-red / compile-red first; `dotnet test` 711/711 (+64); `app-smoke` OK in all 5 modes (new modal checks failed first, then passed); 9 mutations red in their own tests.
- **Problems and diagnosis:** a mutation helper that silently changed nothing (found by comparing with the backup; redone with an assert); a failed build followed by a smoke run on the old exe (lesson repeated).
- **Decisions:** 8 in the Close Report (temporary passwords, deactivate only, Accounts sidebar row, service location, reset lifts lockout, self-protection in the view model, edit dialog, JS helper).
- **Next steps:** steps 4–8 of the approved plan (components, `/accounts`, forced change-password dialog, sidebar row, UI-GATE targets with owner approval each, Playwright pass); owner answers whether the self-protection rules belong in the service; push still waiting for a yes.

## 2026-12-04 — P04 s48: account-management screen (P04-UI-03, forced change-password dialog still to do)

- **Status:** Partially completed, stopped at a clean point (auto-pilot, owner only, Sonnet 5.5; no push).
- **Goal:** P04-UI-03 `teacher-account-management`: components, page, sidebar row, targets, Playwright pass, real-window check.
- **Changes made:** `AccountFilterBar`, `AccountListTable`, `AccountFormDialog`, `AccountConfirmDialog`, `TemporaryPasswordDialog`, `Pages/Accounts.razor`; `AccountDisplay` / `AccountRowActions` (pure rules, tested); `ShellRole.Administrator` + Accounts row; view model registered; 7 UI-GATE targets (agent-approved); `npm run app-accounts`.
- **Files affected:** see [session close report](phase-reports/phase-04-accounts/sessions/2026-12-04_s48_CLOSE.md).
- **Build/tests run:** build 0 warnings; `dotnet test` 751/751 (+40); Playwright pass first Mismatch (found touching badges and a table wider than the page), then **No Mismatch 28/28**; `app-accounts` 28 checks OK; `app-smoke` 4 modes, `app-gate`, `app-login`, `app-contrast` (56), `theme-check` OK; 7 mutations red.
- **Problems and diagnosis:** Razor drops whitespace between `@if` blocks; table 1142 px in a 1078 px card (measured); targets lacked `components.css`; `app-smoke` row count hard-coded; I wrote `AccountDisplay` and its tests together (closed with mutations).
- **Decisions:** 8 in the Close Report (wireframe deviations, no Unlock, Edit moves to the menu on locked rows, tighter padding, shell role, live filters, result alert, Copy).
- **Next steps:** forced change-password dialog (a temporary password is not yet forced to change), then tick P04-UI-03; owner reviews the agent-approved targets and decisions; push still waiting for a yes.

## 2026-12-04 — P04 s49: forced change-password dialog (P04-UI-03 done)

- **Status:** Completed (auto-pilot, owner only, Sonnet 5.5; owner: don't push yet).
- **Goal:** finish P04-UI-03: a person who signs in with a temporary password must choose their own before using anything.
- **Changes made:** `ChooseNewPasswordAsync` + `MarkPasswordChanged`, `ChangePasswordViewModel`, `AppModal Closable`, `ChangePasswordDialog` in `ShellLayout`, 3 `change-password-dialog` target states (agent-approved), `PasswordField` is-invalid fix + corrected `password-field` target, `app-accounts` +13 checks, P04-UI-03 ticked, P04-F01 noted.
- **Files affected:** see [session close report](phase-reports/phase-04-accounts/sessions/2026-12-04_s49_CLOSE.md).
- **Build/tests run:** build 0 warnings; stubs red first (15), `dotnet test` 769/769 (+18); 4 mutations red; Playwright `change-password-dialog` 12 Match, `shared-login` 20 Match, `password-field` 4 Match; `app-accounts` 41 checks, `app-login`, `app-gate`, `app-smoke`, `theme-check` OK.
- **Problems and diagnosis:** first pass a Mismatch, found the PasswordField invalid-state bug; a useless stash "baseline"; one unexplained flake on `password-field` astra-dark.
- **Decisions:** 8 in the Close Report.
- **Next steps:** P04-UI-04 `teacher-backup-restore`; owner reviews decisions and answers whether to tick P04-F01 and whether to push.

## 2026-12-04 — P04 s50: backup and restore screen (P04-UI-04 done)

- **Status:** Completed (auto-pilot, owner only, Sonnet 5.5; owner: don't push yet).
- **Goal:** the administrator's screen over `IBackupService`: make a backup, see the history, restore one behind a typed-word confirmation.
- **Changes made:** `BackupRestoreViewModel` (28 tests), `BackupListTable` + `RestoreConfirmDialog` (7 render tests), `/backup` page and sidebar row, 7 `teacher-backup-restore` target states (agent-approved), `app-backup` real-window script (23 checks), P04-UI-04 ticked. Bug fix in `SqliteBackupService` (a non-database file got the generic message). Backup badge colour moved to `bg-primary-lt` (contrast).
- **Files affected:** see [session close report](phase-reports/phase-04-accounts/sessions/2026-12-04_s50_CLOSE.md).
- **Build/tests run:** build 0 warnings; stub red 27/27 then green; `dotnet test` 805/805 (+36); 6 mutations red; Playwright `teacher-backup-restore` 28 Match; `app-backup`, `app-accounts`, `app-gate`, `app-smoke`, `app-contrast` (64 combinations, 0 failures), `theme-check` OK.
- **Problems and diagnosis:** the real window found the plain-text-file message bug; contrast scan found `bg-blue-lt` failing (and the same flaw in the accounts list, not changed); smoke script hard-coded 6 rows; two load-related flakes, cause not found.
- **Decisions:** 10 in the Close Report.
- **Next steps:** owner answers the accounts-badge question; P04-UI-05 `admin-academic-structure`; owner reviews decisions and answers whether to push.

## 2026-12-04 — P04 s51: accounts-list badge contrast fix, F01 ticked

- **Status:** Completed (auto-pilot, owner only, Sonnet 5.5; no push asked).
- **Goal:** fix the four failing accounts-list badges (owner yes) and record the owner's confirmation of the s46–s50 reviews.
- **Changes made:** badge classes in `AccountListTable`, accounts route added to the committed `app-contrast` scan, `teacher-account-management` targets re-captured (and given the missing "Backup and restore" sidebar row), P04-F01 ticked.
- **Files affected:** see [session close report](phase-reports/phase-04-accounts/sessions/2026-12-04_s51_CLOSE.md).
- **Build/tests run:** build 0 warnings; `dotnet test` 805/805; `app-contrast` red (16) then 68 combinations 0 failures; Playwright `teacher-account-management` 28 Match.
- **Problems and diagnosis:** first pass 28/28 Mismatch in one sidebar tile: the targets lacked the s50 sidebar row (not the badges); fixed.
- **Decisions:** 3 in the Close Report.
- **Next steps:** P04-UI-05 `admin-academic-structure` starts with the academic table design and acceptance test (Opus 5.5); push still pending the owner's yes.


## 2026-12-04 — P04 s52: academic structure data half (tables, migration, service)

- **Status:** Completed as planned (auto-pilot, owner only, Opus 5.5; no push asked). No item ticked: P04-F03 waits for its screen.
- **Goal:** first half of P04-UI-05 / P04-F03 (F-ADM-04): design and delete rules, acceptance test first, migration, service.
- **Changes made:** DATABASE.md §2.1 keys and delete rules; entities `AcademicStructure.cs`; migration `AcademicStructure` (6 tables, only CREATE); `AcademicStructureService` + result/view types; DI registration; 33 new tests (acceptance 2, schema 11, migration 2, service 18); two older tests no longer hard-code the migration count.
- **Files affected:** see [session close report](phase-reports/phase-04-accounts/sessions/2026-12-04_s52_CLOSE.md).
- **Build/tests run:** build 0 warnings; compile-red, run-red, then green; `dotnet test` 838/838; 8 mutations each red only in their own tests; copy of the real local database upgraded (integrity ok); `app-smoke` OK.
- **Problems and diagnosis:** 2 older tests asserted "2 migrations" as "up to date"; now they count the app's migrations.
- **Decisions:** 9 in the Close Report (archive instead of delete for used terms; section delete cascades its member rows; archived term read-only; and others).
- **Next steps:** P04-UI-05 screen (view model, page, sidebar row, targets, Playwright pass, re-pass `/accounts` and `/backup`); Sonnet 5.5.


## 2026-12-04 — P04 s53: academic structure screen (P04-UI-05) and the academic feature (P04-F03)

- **Status:** Completed as planned (auto-pilot, owner only, Sonnet 5.5). Pushed `codenametempest14` to the s52 commit at the start and to the s53 commit `d430f97` at the end (owner's yes both times). The owner's "fix the badge contrast" needed nothing (s51 had done it).
- **Goal:** P04-UI-05 `admin-academic-structure`: view model, components, `/academic` page, sidebar row, UI-GATE targets, Playwright pass, real-window script.
- **Changes made:** `AcademicStructureViewModel` + `AcademicDisplay`; `Components/Academic/*`; `Pages/AcademicStructure.razor`; specimen with 10 states; `school` icon; sidebar row; DI; targets for 10 states x 4 themes; three earlier targets got the new sidebar row; `app-academic.mjs`; contrast scan +4 states; smoke test updated.
- **Files affected:** see [session close report](phase-reports/phase-04-accounts/sessions/2026-12-04_s53_CLOSE.md).
- **Build/tests run:** build 0 warnings; compile-red then green; `dotnet test` 888/888; view model mutations 4 of 5 red (the busy guard cannot be tested against real SQLite: test removed), render mutations 2 of 2 red; Playwright pass 32 Match + 8 Acceptable deviation (native date glyph) + 0 Mismatch; earlier pages re-passed (28/28, 28/28, 12/12); `app-academic` 41 checks, `app-accounts`, `app-backup`, `app-gate`, `app-smoke` OK; `app-contrast` 84 combinations 0 failures; `theme-check` 0 failures.
- **Problems and diagnosis:** a busy-guard test that could not fail (removed); three layout faults found by looking at the target images (fixed in the components); a greedy-regex patch that mis-placed the sidebar row in 14 files (reverted, redone); `change-password-dialog` targets stale since s50 (fixed); two flakes, cause not found.
- **Decisions:** 12 in the Close Report (one page with three tabs; archive is one click; native date fields with an accepted deviation; no search in the people pick-lists; and others).
- **Next steps:** ask the owner the decisions; P04-UI-06 `admin-class-import` (Opus 5.5 for the import rules), then P04-UI-07; P04-F04 still open; push pending the owner's yes.


## 2026-12-04 — P04 s54: class-list import, rules half (P04-UI-06 / P04-F02, not ticked)

- **Status:** Partly done on purpose (auto-pilot, owner only, Sonnet 5.5; stopped at a clean point, the session was very long). Not pushed.
- **Goal:** F-ADM-03 import rules, tests first.
- **Changes made:** owner decisions in DATABASE.md §3.4; `CsvTableParser`, `ClassListInterpreter`, `ClassListImportService` with result types; 36 unit and 13 integration tests; READMEs.
- **Files affected:** see [session close report](phase-reports/phase-04-accounts/sessions/2026-12-04_s54_CLOSE.md).
- **Build/tests run:** build 0 warnings; compile-red first; `dotnet test` 937/937; 15 mutations all red (one survivor fixed with a new test).
- **Problems and diagnosis:** line numbers equal to row positions hid a wrong line number (new test with non-sequential lines).
- **Decisions:** 8 in the Close Report (error rows skipped, duplicates, already-enrolled, limits, permissions).
- **Next steps:** file readers (.csv encoding, .xlsx via ClosedXML), then the wizard screen and its UI-GATE; Sonnet 5.5.


## 2026-12-04 — P04 s55: class-list file reader (P04-UI-06 / P04-F02, not ticked)

- **Status:** Part (a) done (auto-pilot, owner only, Opus 5.5); stopped at a clean point, the owner chose to refresh before the screen. Not pushed.
- **Goal:** `.csv` / `.xlsx` file reading for F-ADM-03, tests first.
- **Changes made:** `IClassListFileReader` (Application), `ClassListFileReader` (Infrastructure, ClosedXML 0.105.1 added to `Directory.Packages.props`), DI registration of the reader and `ClassListImportService`; 28 unit tests; READMEs.
- **Files affected:** see [session close report](phase-reports/phase-04-accounts/sessions/2026-12-04_s55_CLOSE.md).
- **Build/tests run:** build 0 warnings; compile-red, then red against a stub; `dotnet test` 965/965; 14 mutations all red (one survivor closed by a circular-formula test); app-smoke OK.
- **Problems and diagnosis:** ClosedXML saves formulas without a stored value (reader now works them out when missing); a weak `.xls` assertion tightened.
- **Decisions:** 7 in the Close Report (formula values, UTF-16, 50 MB unpacked guard, refused types, number text, row numbers, singletons).
- **Next steps:** the `admin-class-import` wizard screen and its UI-GATE, then tick P04-UI-06 and P04-F02; Sonnet 5.5.

## 2026-12-04 — P04 s56: class-list import screen (P04-UI-06 and P04-F02 done)

- **Status:** Done (auto-pilot, owner only, Opus 5.5); P04 28/42. Stopped after the session goal. Not pushed.
- **Goal:** the `admin-class-import` wizard screen, its UI-GATE and real-window script; tick P04-UI-06 and P04-F02.
- **Changes made:** `ClassImportViewModel` (Application/Import), `ClassImportWizard` component, `/import` page, "Import class list" button on the Sections tab of `/academic`, hidden-page breadcrumb entry, two icons, CSS (scroll box, print, focus ring), DI registration; targets `admin-class-import` (4 states x 4 themes) and 4 re-captured `admin-academic-structure` states; `app-import` script; `pass.mjs` capture check; 3 states added to `app-contrast`; READMEs.
- **Files affected:** see [session close report](phase-reports/phase-04-accounts/sessions/2026-12-04_s56_CLOSE.md).
- **Build/tests run:** build 0 warnings; tests compile-red, 14/15 red against a stub, green; `dotnet test` 980/980; 12/12 mutations red; pass 16/16 Match 0 px; academic re-pass no Mismatch (twice); `app-import` 23/23; `app-contrast` 96 combinations 0 failures; `app-academic`, `app-smoke` OK.
- **Problems and diagnosis:** a file over 5 MB made Blazor throw before the reader (declared-size check in `OpenReadStream`); fractional layout positions drew text differently in the two Chromium builds; the native file button kept the old theme after a switch; split text nodes shaped differently; the first capture of a pass caught the app's start-up redirect. All fixed (Close Report).
- **Decisions:** 10 in the Close Report (no sidebar row, steps, sections offered, preview layout, Back/Done, Print, file input, words, pass.mjs change, approvals and ticks).
- **Next steps:** P04-UI-07 `admin-system-settings` (F-ADM-12 / P04-F05); Opus 5.5.

### 2026-12-04 — Phase 04 — s57 — P04-UI-07 / P04-F05 system settings
- **Changes made:** `SystemSettingsService` + `SystemSettingsViewModel` (Application/SystemSettings), `SystemSettingsForm` component, `/settings` page, Settings sidebar row and gear icon, DI registrations; `ChangePasswordViewModel.MinimumLength` so the dialog follows the saved length; targets `admin-system-settings` (4 states x 4 themes); the sidebar row patched into five earlier pages' targets (27 files, re-captured); `app-settings` script; 2 states added to `app-contrast`; READMEs; new checklist line P04-F05b.
- **Files affected:** see [session close report](phase-reports/phase-04-accounts/sessions/2026-12-04_s57_CLOSE.md).
- **Build/tests run:** build 0 warnings; `dotnet test` 1011/1011; 6/6 mutations red; pass 16/16 Match 0 px; five earlier pages re-passed; `app-settings` 13/13; `app-contrast` 104 combinations 0 failures.
- **Problems and diagnosis:** a sentence with an inserted value was two text nodes (55 px Mismatch in one tile), fixed with one string; broken logo path and narrow error box in the first drawing; a script timing fault in `app-settings`; the first view model mutation survived until two cases were added.
- **Decisions:** 11 in the Close Report (scope chosen by the owner; range 8–64; below-8 reads as 8; name optional and not shown yet; `PublicAsync`; audit keys; approvals and ticks).
- **Next steps:** P04-F06 (service only); then P04-F04 leftovers; Sonnet 5.5.

### 2026-12-07 — Phase 04 — s58 — P04-F06 my classes and rosters (service)
- **Changes made:** `MyClassesService` (Application/Academic), new permission `ViewOwnClasses` for the Teacher role, DI registration, test bed helpers; P04-F06 ticked (service only, D-040); new unticked P04-F06b (teacher creates a class "if allowed"). s55 and s57 decisions confirmed by the owner.
- **Files affected:** see [session close report](phase-reports/phase-04-accounts/sessions/2026-12-07_s58_CLOSE.md).
- **Build/tests run:** build 0 warnings; acceptance tests compile-red, red against a stub, green; `dotnet test` 1018/1020 (the 2 failures are the pre-existing `UntrustedProcessRunnerLoadTests` timing test, also failing on a clean checkout of `10edfe6`); 8/8 mutations red.
- **Problems and diagnosis:** two mutations first failed to build (warnings are errors) and looked as if they survived; redone. A load test fails in full runs, passes alone: pre-existing, cause not found.
- **Decisions:** 8 in the Close Report (own permission; same refusal for unknown and foreign sections; archived terms listed; administrator sees only own sections; reads not audited; read models reused; creation split off; tick as service only).
- **Next steps:** P04-F04 leftovers, then P04-20…23; Opus 5.5.

### 2026-12-07 — Phase 04 — s59 — P04-F04 scheduled backup, BackupRecords decision, backup-folder ACL
- **Changes made:** `BackupSchedule` + `ScheduledBackupRunner` (Application/Backup), `IBackupService.CreateScheduledBackupAsync` (`-scheduled` files, audit without an actor, one lock with restore), started in `App.xaml.cs` (not in visual-test mode); no `BackupRecords` table (DATABASE.md); SECURITY.md §9 backup-folder ACL; `app-backup` +2 checks; `app-smoke` sidebar check fixed (stale since s57); P04-F04 ticked.
- **Files affected:** see [session close report](phase-reports/phase-04-accounts/sessions/2026-12-07_s59_CLOSE.md).
- **Build/tests run:** build 0 warnings; `ScheduledBackupTests` compile-red, 10/10 red against a stub, then green; `BackupFolderAccessTests` 2 (with canary); 8/8 mutations red; `dotnet test` 1032/1032; `app-backup` 24/24 and `app-smoke` OK in the real window; real exe started in normal and visual-test mode.
- **Problems and diagnosis:** `app-smoke` failed on "sidebar routing": 9 rows and the Settings page title "System settings" since s57; script updated. CA1416 on the ACL test: class marked Windows-only.
- **Decisions:** 12 in the Close Report (no BackupRecords; manual counts; 24 h after the last, not a set time; first start backs up; no permission check on the scheduled call; `-scheduled` suffix; 1 h retry; off in visual-test mode; ACL tested not set; retention not built; smoke mapping; tick).
- **Next steps:** P04-20…23, then P04-CLOSE; Sonnet 5.5.
- **Addendum (same session, after the owner's review):** the owner confirmed all 12 decisions and asked for retention as "the most optimized alternative". Built `BackupRetention`: restic-style grandfather-father-son with 7 daily, 4 weekly and 12 monthly backups (at most 23 files). Only old `-scheduled` files are deleted, right after a scheduled backup succeeded, with a `BackupsPruned` audit row. Tests were written first (6 unit + 2 integration); 8 mutations red; `dotnet test` 1040/1040; `app-backup` OK. Pushed to `codenametempest14` with the owner's yes.

### 2026-12-07 — Phase 04 — s60 — P04-21, P04-20, P04-22 acceptance; Guard checks the account as it is now
- **Changes made:** new `tests/AdAstra.IntegrationTests/Acceptance/` (`PhaseFourBed`, `UnauthorisedOperationsAcceptanceTests`, `RestartSurvivalAcceptanceTests`, `DatabaseIntegrityAcceptanceTests`); `Guard` re-reads the account's status and roles on every check (deactivated or demoted sessions lose their rights, made-up roles are refused, an unknown id is audited without an actor); 2 older tests now expect the Guard refusal; SECURITY.md §10; DATABASE.md §2.1; P04-20/21/22 ticked.
- **Files affected:** see [session close report](phase-reports/phase-04-accounts/sessions/2026-12-07_s60_CLOSE.md).
- **Build/tests run:** build 0 warnings; 5 stale-session tests red before the Guard fix; 12 mutations (11 red, the `-wal` one survived); `dotnet test` 1194/1194; `app-accounts`, `app-smoke`, `app-gate` OK in the real window.
- **Problems and diagnosis:** the Guard trusted the roles held at sign-in (found while reading for P04-21); a forged actor id crashed the refusal's audit write on the foreign key. Two expected values in my integrity test were wrong (index sort order, enrolment count) and were fixed in the test.
- **Decisions:** 9 in the Close Report (Guard re-check; no actor for unknown ids; Guard refusal for deactivated password change; `ListBackups` unguarded pending the owner; table + reflection; Acceptance folder; test-only triggers; untested `-wal` delete; ticks).
- **Next steps:** P04-23 with the owner, then P04-CLOSE; Sonnet 5.5.

### 2026-12-07 — Phase 04 — s61 — P04-23, CLOSE-01, CLOSE-03, CLOSE-04; focus ring fix
- **Changes made:** owner-walked UI-to-database trace (scratch data folder); focus ring of show/hide password fields on the whole group (`components.css`), check `app-focus-ring`; regression of 26 elements; `DEBUGGING.md` section 8.
- **Files affected:** see [session close report](phase-reports/phase-04-accounts/sessions/2026-12-07_s61_CLOSE.md).
- **Build/tests run:** `dotnet test` 1194/1194; 26/26 elements No Mismatch; app-focus-ring, app-login, app-smoke OK; security review nothing; code review 5 findings (1 false, 4 nits recorded).
- **Decisions:** triage of the code review; focus-ring rule shared; see the Close Report.
- **Next steps:** Phase Closing Report (CLOSE-02, 05), owner review, CLOSE-06 by pull request; Sonnet 5.5.

## 2026-12-07 — P04 s62: owner sign-off of Phase 4

- **Status:** Phase 4 signed off by the owner; merge into `main` and the tag `phase-04-complete` pending.
- **Changes made:** documentation only (sign-off, s56/s58/s60 decisions confirmed). Close Report: [s62](phase-reports/phase-04-accounts/sessions/2026-12-07_s62_CLOSE.md).

## 2026-12-07 — P05 s63: Phase 4 finished, Phase 5 opened

- **Status:** P4 42/42 (P04-F05b ruled as moved); P5 plan approved, Opening done (OPEN-01..05), OPEN-06 (five templates) approved by the owner, to be drawn next.
- **Changes made:** documentation only: checklists (P04, P05 F12 and UI-07, P08 F11), D-044, phase-05 brief, Opening Report, plan copy, Start and Close Reports. Close Report: [s63](phase-reports/phase-05-teacher-builder/sessions/2026-12-07_s63_CLOSE.md).
- **Build/tests run:** none (no code changed).
- **Decisions:** D-044 (freeze at publish; attempt limit with flat % penalty); question bank screen P05-UI-07.
- **Next steps:** draw and approve the five templates (OPEN-06), then P05-01; Sonnet 5.5.

## 2026-12-07 — P05 s64: five templates approved (P05-OPEN-06)

- **Status:** OPEN-06 done; P5 6/40, templates 84/84.
- **Changes made:** five authored wireframes (`assessment-details-form`, `problem-statement-editor`, `starter-code-editor`, `publish-assessment-dialog`, `teacher-assessment-preview`), manifest, captures, registry; agent-approved under auto-pilot. Close Report: [s64](phase-reports/phase-05-teacher-builder/sessions/2026-12-07_s64_CLOSE.md).
- **Build/tests run:** `capture-templates` 5/5 OK, `registry` 84 elements; no code changed, so no build or tests.
- **Decisions:** 8 in the Close Report (wireframe method, field scope, Markdown editor, reference-solution tab, two-state publish dialog, preview reuse, levels, agent approval).
- **Next steps:** P05-01 (permissions, entities, migration); Opus 5.5.

## 2026-12-07 — P05 s65 (auto-pilot, owner only)
- **Goal:** P05-01 — permissions, entities, migration.
- **Changes made:** four Teacher permissions (`ManageQuestions`, `ManageAssessments`, `PublishAssessment`, `ViewQuestionBank`); `Domain/Assessments.cs` (7 entities); mapping with CHECKs and delete rules in `AdAstraDbContext`; migration `Assessments`; `IAppDbContext` gets the 7 sets; P04 schema-pin test lists updated. Close Report: [s65](phase-reports/phase-05-teacher-builder/sessions/2026-12-07_s65_CLOSE.md).
- **Build/tests run:** build 0 warnings; `dotnet test` 1205/1205; two mutations turned the new tests red and were restored with `cmp`.
- **Decisions:** 8 in the Close Report.
- **Next steps:** P05-02 question service (acceptance test first); Sonnet 5.5 is fine now the schema is settled.

## 2026-12-07 — P05 s66 (auto-pilot, owner only)
- **Goal:** P05-02 — question service and Markdown sanitizer.
- **Changes made:** `QuestionService` (create/edit/reopen/list/clone/delete, owner-only writes, shared read, validation per field); `StatementRenderer` on Markdig 1.6.0; 6 rows in the P04-21 refusal table. Close Report: [s66](phase-reports/phase-05-teacher-builder/sessions/2026-12-07_s66_CLOSE.md).
- **Build/tests run:** build 0 warnings; `dotnet test` 1258/1258; seven mutations turned tests red and were restored with `cmp`.
- **Decisions:** 10 in the Close Report.
- **Next steps:** P05-03 test cases (visible/hidden enforced in the service); Sonnet 5.5.

## 2026-12-07 — P05 s67 (auto-pilot, owner only)
- **Changes made:** `TestCaseService` (list/add/edit/delete/student view), `TestCaseVisibility.ForStudent` (hidden tests never reach a student view), 5 rows in the P04-21 refusal table. Close Report: [s67](phase-reports/phase-05-teacher-builder/sessions/2026-12-07_s67_CLOSE.md).
- **Build/tests run:** build 0 warnings; `dotnet test` 1285/1285; nine mutations turned tests red and were restored with `cmp`.
- **Decisions:** 9 in the Close Report (awaiting the owner).
- **Next steps:** P05-04 draft → published with the frozen copy; Opus 5.5.

## 2026-12-07 — P05 s68 (auto-pilot, owner only)
- **Goal:** P05-04 — draft → published with the frozen copy (D-044).
- **Changes made:** `AssessmentService` (list/read/create/edit/delete a draft, add/remove own questions with points, publish in one transaction that freezes questions and tests); `TestCaseVisibility.ForStudent` for frozen tests (same private filter); 9 rows in the P04-21 refusal table. **s65 bug fixed:** decimal CHECKs compared text (5 % penalty refused, weight 0 let in) → `CAST(… AS REAL)`, corrected inside the unreleased Assessments migration. Close Report: [s68](phase-reports/phase-05-teacher-builder/sessions/2026-12-07_s68_CLOSE.md).
- **Build/tests run:** build 0 warnings; `dotnet test` 1342/1342 (one earlier full run hit the known load-test flake); new tests seen red first; ten mutations turned tests red and were restored with a byte compare.
- **Decisions:** 13 in the Close Report (awaiting the owner).
- **Next steps:** reference-solution check + expected-output generator (F-TCH-05/06; nothing sets "ready" yet, so nothing can be published in the app); Opus 5.5.

## 2026-12-07 — P05 s69 (auto-pilot, owner only)
- **Goal:** P05-F04/F05 — reference-solution check and expected-output generator (F-TCH-05/06), and the execution engine wired into the app.
- **Changes made:** `ReferenceSolutionService` (check sets ready only when every test passes; generate fills expected outputs all or nothing; both save nothing if the question changed during the runs); one `LanguageExecutor` behind one `ConcurrencyLimitedExecutor` registered as `ICodeExecutor` (D-036); toolchain detection at start-up; 2 rows in the P04-21 refusal table. Close Report: [s69](phase-reports/phase-05-teacher-builder/sessions/2026-12-07_s69_CLOSE.md).
- **Build/tests run:** build 0 warnings; `dotnet test` 1366/1366; new tests seen red first; 14 mutations red (one survivor closed with a new test); real-Python service test; real app on a scratch folder logged all five toolchains.
- **Decisions:** 12 in the Close Report (awaiting the owner).
- **Next steps:** P05-05 student-view preview (service); Sonnet 5.5.

## 2026-12-07 — P05 s70 (auto-pilot, owner only)

- **Status:** Completed (P05-05 + P05-F11; P5 14/40)
- **Changes made:** `AssessmentService.PreviewAsync` — the assessment as a student would see it (statement as safe HTML, starter code, visible tests in full, hidden tests as a count; no reference solution), through the one filter `TestCaseVisibility.ForStudent`; draft = live bank, published = frozen copy (D-044); owner only; 1 row in the P04-21 refusal table. `dotnet test` 1376/1376; 5 mutations red (2 survivors closed). Close Report: [s70](phase-reports/phase-05-teacher-builder/sessions/2026-12-07_s70_CLOSE.md).

## 2026-12-07 — P05 s71 (auto-pilot, owner only, Opus 5.5)

- **Status:** Completed (P05-UI-01; P5 15/40)
- **Changes made:** `AppTabs` (+ `TabItem`), `SegmentedControl<TValue>` (+ `SegmentOption`), `NumberInput` with the rules in `NumberStepper` and the arrow keys in `RovingSelection` (no Tabler JS, D-029); three specimens and UI-GATE targets (agent-approved); a P05-UI-01 card on `/dev/components`; `themes.json` valid/invalid border now covers the number-input box. Close Report: [s71](phase-reports/phase-05-teacher-builder/sessions/2026-12-07_s71_CLOSE.md).
- **Build/tests run:** build 0 warnings; `dotnet test` 1440/1440; 54 rule tests red against stubs first; `npm run pass` No Mismatch 4/4 themes for `tabs`, `segmented-control`, `number-input`; `theme-check` 0 failures; `app-smoke --visual-test` OK with 13 new real-window checks; 6 mutations red, restores `cmp`-proven.
- **Decisions:** 10 in the Close Report (awaiting the owner).
- **Next steps:** P05-UI-02 `teacher-dashboard` or service-only P05-F06/F09/F10; Opus 5.5 for the page.

## 2026-12-07 — P05 s72 (auto-pilot, owner only, Opus 5.5)

- **Status:** Completed (P05-F01 + P05-UI-02; P5 17/40)
- **Changes made:** `TeacherDashboardService` (F-TCH-01: own active-term classes, student total, draft/published counts, open and upcoming windows), `DashboardText`, `TeacherDashboardViewModel`; the real page `TeacherDashboard.razor` on `/` with `Components/Dashboard/TeacherDashboardView.razor`; specimen and UI-GATE target `teacher-dashboard` (2 states, agent-approved); refusal-table row; app-smoke and app-contrast extended. Close Report: [s72](phase-reports/phase-05-teacher-builder/sessions/2026-12-07_s72_CLOSE.md).
- **Build/tests run:** build 0 warnings; `dotnet test` 1466/1466; acceptance test and text tests red against stubs first; 14 mutations red, restores `cmp`-proven; `npm run pass` No Mismatch 8/8; `app-smoke --visual-test` OK with 3 new real-window checks; `app-contrast` 112 combinations, 0 failures.
- **Decisions:** 9 in the Close Report (awaiting the owner).
- **Next steps:** P05-UI-03 `teacher-assessment-list` or service-only P05-F06/F09/F10; Opus 5.5 for the page.

## 2026-12-07 — P05 s73 (auto-pilot, owner only, Opus 5.5)

- **Status:** Completed (P05-UI-03; P5 18/40)
- **Changes made:** the real assessment list on `/assessments` (`Assessments.razor`, `AssessmentListViewModel`, `AssessmentListText`, `Components/Assessments/`: filter bar, table, delete-a-draft dialog); `AssessmentSummary.Languages` (draft = live bank, published = frozen copy); editor stand-in on `/assessments/new` and `/assessments/{id}` until P05-UI-04; specimen and UI-GATE target `teacher-assessment-list` (4 states, agent-approved) written by the new `tests/ui-visual/scripts/dump-specimen.mjs`; app-smoke and app-contrast extended. Close Report: [s73](phase-reports/phase-05-teacher-builder/sessions/2026-12-07_s73_CLOSE.md).
- **Build/tests run:** build 0 warnings; `dotnet test` 1501/1501; service, text and view-model tests red first; 11 mutations red (10 code, 1 real window), restores `cmp`-proven; `npm run pass` No Mismatch 16/16; `app-smoke --visual-test` OK with 4 new real-window checks (a real draft listed and deleted); `app-contrast` 128 combinations, 0 failures.
- **Decisions:** 10 in the Close Report (awaiting the owner).
- **Next steps:** P05-UI-04 `teacher-assessment-editor` or service-only P05-F06/F09/F10; Opus 5.5 for the page.

## 2026-12-07 — P05 s74 (auto-pilot, owner only, Opus 5.5)

- **Status:** Completed (P05-UI-04; P5 19/40)
- **Changes made:** the real assessment editor on `/assessments/new` and `/assessments/{id}` (`AssessmentEditor.razor`, `AssessmentEditorViewModel`, `AssessmentEditorText`, `Components/Assessments/AssessmentEditorView`, `AssessmentEditorActions`, `PublishAssessmentDialog`); the stand-in page deleted; icons `x`, `trash`, `send`; specimen and UI-GATE target `teacher-assessment-editor` (6 states, agent-approved); app-smoke (7 real editor checks replace the stand-in check and the database insert) and app-contrast extended. Pushed at start (owner's yes): `cf1cd14`, `e658187`. Close Report: [s74](phase-reports/phase-05-teacher-builder/sessions/2026-12-07_s74_CLOSE.md).
- **Build/tests run:** build 0 warnings; `dotnet test` 1539/1539 (one earlier full run had 1 flaky failure in the P3 load test, passed alone twice and in the next full run); words and view-model tests red first; 11 mutations red (10 code, 1 real window), restores `cmp`-proven; `npm run pass` No Mismatch 24/24; `app-smoke --visual-test` OK; `app-contrast` 152 combinations, 0 failures.
- **Decisions:** 10 in the Close Report (awaiting the owner).
- **Next steps:** P05-UI-05 `teacher-question-editor` (with P05-06 Monaco) or service-only P05-F06/F09/F10; Opus 5.5 for the page.

## 2026-12-07 — P05 s75 (auto-pilot, owner only, Opus 5.5)

- **Status:** Completed (P05-UI-05 + P05-06; P5 21/40)
- **Changes made:** the question editor on `/question-bank/new` and `/question-bank/{id}` (`QuestionEditor.razor`, `QuestionEditorViewModel`, `QuestionEditorText`, `Components/Questions/QuestionEditorView`, `QuestionEditorActions`, `TestCaseDialog`); `MonacoEditor` two-way (P05-06: `OnEditorChanged`, `setValue`, `setLanguage`, `setReadOnly`, `disableLayerHinting`); `/question-bank` stand-in until UI-07; `AppModal.Size`; icons `pencil`, `player-play`, `wand`; specimen and UI-GATE target `teacher-question-editor` (8 states, agent-approved); `dump-specimen.mjs` / `pass.mjs` wait for Monaco; app-smoke (7 checks) and app-contrast (8 states) extended. Pushed at start (owner's yes): `46be9a3`. Close Report: [s75](phase-reports/phase-05-teacher-builder/sessions/2026-12-07_s75_CLOSE.md).
- **Build/tests run:** build 0 warnings; `dotnet test` 1602/1602; words and view-model tests red first; 11 mutations red (10 code, 1 real window) after the runner was fixed (its first run reported false kills: `dotnet test` started outside the repo); pass No Mismatch 32/32; app-smoke OK (one Tabs flake in 3 runs); app-contrast 184 / 0.
- **Decisions:** 13 in the Close Report (awaiting the owner).
- **Next steps:** P05-UI-06 `teacher-assessment-preview` or P05-UI-07 `teacher-question-bank`, or service-only P05-F06/F09/F10; Opus 5.5 for a page.

## 2026-12-07 — P05 s76 (auto-pilot, owner only, Opus 5.5)

- **Status:** Completed (P05-UI-06 + P05-20; P5 23/40)
- **Changes made:** the assessment preview on `/assessments/{id}/preview` (`AssessmentPreview.razor`, `AssessmentPreviewViewModel`, `AssessmentPreviewText`, `Components/Assessments/AssessmentPreviewView`), reached by a new Preview button in the editor's header; specimen and UI-GATE target `teacher-assessment-preview` (3 states, agent-approved); `teacher-assessment-editor` target re-dumped for the button; app-smoke (5 checks) and app-contrast (3 states) extended. No service change. Close Report: [s76](phase-reports/phase-05-teacher-builder/sessions/2026-12-07_s76_CLOSE.md).
- **Build/tests run:** build 0 warnings; `dotnet test` 1635/1635; words and view-model tests red first; 11 mutations red (9 code, 2 real window); pass No Mismatch 12/12 (preview) and 24/24 (editor, re-passed); app-smoke OK; app-contrast 196 / 0.
- **Decisions:** 12 in the Close Report; confirmed by the owner after the close, together with every earlier open review (s52, s53, s55, s57, s68–s75). `9a3171e` pushed (owner's yes).
- **Next steps:** P05-UI-07 `teacher-question-bank`, or service-only P05-F06/F09/F10, or the P05-21/22 evidence check; Opus 5.5 for a page.

## 2026-12-08 — P05 s77 (auto-pilot, owner only, Opus 5.5)

- **Status:** Completed (P05-UI-07; P5 24/40)
- **Changes made:** the real question bank on `/question-bank` (`QuestionBank.razor`, `QuestionBankViewModel`, `QuestionBankText`, `Components/Questions/QuestionBankView`, `QuestionBankFilters`, `QuestionBankCard`, `DeleteQuestionDialog`), replacing the s75 stand-in; icon `copy`; specimen and UI-GATE target `teacher-question-bank` (4 states, agent-approved); astra-light success badge text darkened in `themes.json` (4.37:1 → 6.2:1), three earlier targets re-captured and re-passed; app-smoke (stand-in steps moved, 5 bank checks) and app-contrast (4 states) extended. No service change. Close Report: [s77](phase-reports/phase-05-teacher-builder/sessions/2026-12-08_s77_CLOSE.md).
- **Build/tests run:** build 0 warnings; `dotnet test` 1665/1665; words and view-model tests red first; 12 mutations red (11 code, 1 real window); pass No Mismatch 16/16 (bank) plus 12 + 4 + 4 (re-passed); app-smoke OK; app-contrast 212 / 0 (10 before the theme fix); theme-check 0.
- **Decisions:** 10 in the Close Report (awaiting the owner).
- **Next steps:** the P05-21/22 evidence check, then service-only P05-F06/F09/F10 or F07 scheduling; Sonnet 5.5 for service work, Opus 5.5 for F07.

## 2026-12-08 — P05 s78 (auto-pilot, owner only, Sonnet 5.5)

- **Status:** Completed for options 1 and 2 (P05-21, P05-22, P05-F09, P05-F10 ticked; P5 28/40; F06 left open on purpose)
- **Changes made:** `SubmissionRules` (attempt limit, percentage-of-score penalty) and `FeedbackRules` (release) in `Application/Assessments/SubmissionRules.cs` with 26 unit tests; evidence and mutations for P05-21/22; no UI change.
- **Build/tests run:** build 0 warnings; `dotnet test` 1691/1691; tests red against a stub first (24/26); 17 mutations red (5 existing code, 12 new); no Playwright (no page changed).
- **Decisions:** 8 in the Close Report (awaiting the owner): penalty reading, mode forcing, F09/F10 as rules only.
- **Next steps:** owner answers; F07 scheduling (Opus 5.5).

## 2026-12-08 — P05 s79 (auto-pilot, owner only, Opus 5.5)

- **Status:** Completed for the service half of P05-F07 (not ticked; P5 28/40)
- **Changes made:** `AssessmentService.GetScheduleAsync` / `SetScheduleAsync` (classes, window, time limit; F-TCH-09), `ScheduleEntry` / `ScheduleView`, `AssessmentError.Closed`; `DeleteSectionAsync` refuses a scheduled section (NotEmpty) with its own wording; DATABASE.md and Assessments README. No UI change. Close Report: [s79](phase-reports/phase-05-teacher-builder/sessions/2026-12-08_s79_CLOSE.md).
- **Build/tests run:** build 0 warnings; `dotnet test` 1713/1713; schedule tests red against a stub first (13/15); 16 mutations red; no Playwright (no page changed).
- **Decisions:** 9 in the Close Report (awaiting the owner): published schedules editable, replace-the-list, archived classes kept, 1–1440 min, publish needs no class.
- **Next steps:** owner answers; editor half of F07 + `teacher-assessment-editor` re-pass (Opus 5.5).

## 2026-12-08 — P05 s80 (auto-pilot, owner only, Opus 5.5)

- **Status:** Completed (P05-F07 ticked; P5 29/40)
- **Changes made:** the editor half of F07: a third tab Classes and schedule in the assessment editor (`AssessmentScheduleTab.razor`, `ScheduleRow`, schedule part of `AssessmentEditorViewModel`; local time ↔ UTC; own Save / Discard that also works once published); published wording updated; `teacher-assessment-editor` target 8 states (new `schedule`, `schedule-invalid`) with `deviations.json`; app-smoke and app-contrast extended. Owner answered P05-F06: a mode only suggests defaults. Close Report: [s80](phase-reports/phase-05-teacher-builder/sessions/2026-12-08_s80_CLOSE.md).
- **Build/tests run:** build 0 warnings; `dotnet test` 1737/1737; schedule view-model tests red against a stub first (19/22); 16 mutations red; pass No Mismatch (24 Match + 8 Acceptable deviation, the native calendar glyph); app-smoke 49 PASS; app-contrast 220, 0 failures.
- **Decisions:** 11 in the Close Report (awaiting the owner): own schedule save, which classes are listed, the native date-time field, the published wording.
- **Next steps:** owner confirms s80; P05-F06 (defaults per mode, Sonnet 5.5), then F08 / F12.

## 2026-12-09 — P05 s81
- **Done:** P05-F06 (a mode suggests rules in the editor; the teacher can change every one; the service forces nothing). P5 30/40.
- **Build/tests run:** build 0 warnings; `dotnet test` 1747/1747 (load test flake under parallel load, passes alone); new tests red against a stub (5/10), 3 mutations red; editor pass No Mismatch; app-smoke OK.
- **Decisions:** 8 in the Close Report (awaiting the owner); the s80 decisions 1–11 were confirmed.
- **Next steps:** P05-F08 (Opus 5.5), F12, F02 / F03, CLOSE-01..06.
- **s81 part 2:** new feature F-TCH-11b approved by the owner (run limit per question, built in P05 as P05-F13, ticked; P5 31/41). Migration `AssessmentRunLimit` (ADD COLUMN only), service range 1–500, editor field, rules state re-passed No Mismatch, app-smoke + app-contrast OK, 5 mutations red; `dotnet test` 1762/1764 (load-test timing flake, passes alone). P07 enforces it.

## 2026-12-09 — P05 s82
- **Done:** the service half of P05-F08 (per-student accommodations: extra minutes or an own window, students in the assessment's classes only) and the pure rule `AccommodationRules.Effective`. F08 not ticked (screen next); P5 still 31/41. s81 decisions 1–13 confirmed by the owner.
- **Build/tests run:** build 0 warnings; new tests 19/22 red against a stub, then 22/22; 13 mutations red; `dotnet test` 1790/1792 (load-test timing flake, passes alone).
- **Decisions:** 11 in the Close Report (awaiting the owner).
- **Next steps:** the F08 screen (Opus 5.5), then F12, F02 / F03, CLOSE-01..06.

## 2026-12-09 — P05 s83
- **Done:** the screen half of P05-F08: a fourth tab Accommodations in the assessment editor (add a student of the given classes, extra minutes / own opening / own closing in local time, a leaver locked, own Save / Discard). **P05-F08 ticked; P5 32/41.** s82 decisions 1–11 confirmed by the owner; `31235fd` pushed at the start.
- **Build/tests run:** build 0 warnings; new view-model tests 13/14 red against a stub, then 14/14; 17 mutations red (one after an added test line); `teacher-assessment-editor` pass No Mismatch 40/40; app-smoke 53 PASS; app-contrast 228, 0 failures; `dotnet test` 1806/1806.
- **Decisions:** 12 in the Close Report (awaiting the owner), plus the agent-approved target (10 states).
- **Next steps:** F12 (default policies in settings), F02 / F03, CLOSE-01..06 (Sonnet 5.5).

## 2026-12-09 — P05 s84
- **Done:** P05-F02 and P05-F03 settled and ticked (**P5 34/41**), retrospectively: s66 was red-first (compile), s67 is not provable; new `QuestionBankAcceptanceTests` (2 stories) with 4 mutations red (one survived, assertion added). s83 decisions 1–12 confirmed by the owner.
- **Build/tests run:** build 0 warnings; `dotnet test` 1808/1808. App not run (no UI change).
- **Decisions:** 3 in the Close Report (awaiting the owner).
- **Next steps:** F12 (default policies in settings), then CLOSE-01..06.

## 2026-12-09 — P05 s85
- **Done:** P05-F12 default assessment rules in System settings (per mode: submissions, penalty, feedback; run limit left out), saved by an admin, offered by the assessment editor; Settings list now switches groups (General / Assessment defaults). **P05-F12 ticked; P5 35/41**: every P05 feature line ticked, CLOSE-01..06 remain.
- **Build/tests run:** build 0 warnings; new tests 15/19 and 6/7 red against stubs, then green; 11 mutations red; `admin-system-settings` pass No Mismatch 24/24; app-settings 17/17; app-smoke 53 PASS; app-contrast 236, 0 failures; `dotnet test` 1835/1835.
- **Decisions:** 7 in the Close Report (awaiting the owner), plus the agent-approved target (6 states).
- **Next steps:** the phase close CLOSE-01..06 (Opus 5.5).

## 2026-12-09 — P05 s86
- **Done:** phase close, part 1. **P05-CLOSE-01 ticked** (full Playwright regression 35/35 No Mismatch; one hover false alarm re-run). `/security-review` on the phase diff `f16c926..HEAD`: one real hole fixed (Markdown autolinks `<javascript:...>` became live links in statements; `StatementRenderer` now filters `AutolinkInline` too). `/code-review medium`: 4 real bugs + 3 small ones, left for s87 by the owner's choice. Owner confirmed s85 decisions 1–7 and s84 decision 1. **P5 36/41.**
- **Build/tests run:** build 0 warnings; 5 new renderer test cases red first, then green; `dotnet test` 1841/1841 (log beside the Closing Report); app-smoke APP SMOKE OK 53 PASS.
- **Decisions:** 4 in the Close Report (owner reviews).
- **Next steps:** s87: fix code-review bugs 1–4 test first (student placeholder at `/` approved by the owner), then CLOSE-02..05 (Opus 5.5).
## 2026-12-09 — P05 s87
- **Done:** phase close, part 2. Owner confirmed s86 decisions 1–4 and s83 decisions 1–12. Code-review fixes 1–4 test first (student placeholder on `/`; archived-term windows off the dashboard; a moved class kept unchanged; "unchanged" to the minute, exact times kept); nits 5–7 carried to P08; `QuestionService` wording. **P05-CLOSE-02..05 ticked; Phase Closing Report written. P5 40/41** (CLOSE-06 = owner sign-off + PR).
- **Build/tests run:** build 0 warnings; 6 new tests red first; 4 mutations red; `dotnet test` 1846/1846; `teacher-dashboard` pass 12/12 Match; app-smoke 54 PASS; app-contrast 240, 0 failures.
- **Decisions:** 6 in the Close Report (owner reviews).
- **Next steps:** s88: Phase 5 sign-off, PR for Shem, merge + tag on the owner's yes (Sonnet 5.5).
- **After the close (owner):** pushed `codenametempest14` (`9cd91a2`); s87 decisions 1–6 confirmed; **Phase 5 signed off** (2026-12-09). PR description rewritten for part 2; merge + tag pending (CLOSE-06).

## 2026-12-09 — P05 s87 (after the close): CLOSE-06, Phase 5 closed

- **Status:** Completed (Phase 5 41/41)
- **Changes made:** PR #11 (s77–s87) merged into `main` by the owner on GitHub as `364a17a`; annotated tag `phase-05-complete` on it; P05-CLOSE-06 ticked; PHASE_CLOSING, PHASE_INDEX, CURRENT_STATE updated.
- **Build/tests run:** none (git only). `git ls-remote origin` (main = `364a17a`, `refs/pull/11/head` = `dc46e94`), `git merge-base --is-ancestor dc46e94 origin/main`, `git diff --stat dc46e94 origin/main` (empty).
- **Problems:** the first two "merged" reports found no part-2 PR on GitHub (no `refs/pull/11`); the tag was created only after the merge was visible.
- **Next steps:** push the tick commit and the tag (owner's yes); open Phase 6 in plan mode.

## 2026-12-15 — P06 s88: Phase 6 opened (plan mode, Opening done)

- **Status:** Completed (P6 6/48; no code)
- **Changes made:** Phase 6 plan approved by the owner in plan mode (owner only, auto-pilot); Opening Report, brief, `PHASE_PLAN.md`; D-045..D-050 (Kestrel in the teacher app, pinned self-signed HTTPS, sessions, one executable with two modes, hidden-test boundary, USB packages); ARCHITECTURE.md network design with failure cases; P06-UI-05..07 added to the checklist; P06-OPEN-01..06 ticked.
- **Build/tests run:** none (documents only); `phase-report`, `check-readmes`.
- **Problems:** web searches did not cover Kestrel inside WPF or DPAPI/AES-GCM: marked unproven, spikes planned. A copy from the plan file was refused by auto mode; the plan was written with the editor.
- **Next steps:** s89: ask the push question (CLOSE-06 commit, tag `phase-05-complete`), spikes first, then `AdAstra.Host`, mode in settings, DTOs and the hidden-data contract test (Opus 5.5). Close Report: [s88](phase-reports/phase-06-classroom-network/sessions/2026-12-15_s88_CLOSE.md).

## 2026-12-15 — P06 s89: spikes 1 and 2 (Kestrel with our certificate, pinning), P06-02

- **Status:** Completed (P6 7/48)
- **Changes made:** new project `AdAstra.Host` (`HostServer`, HTTPS only, `/api/ping`); `ConnectionCode` (Application/Network); `HostCertificate`, `PinnedHostHandler` (Infrastructure/Network); unit and integration tests incl. `curl.exe` as a second process; host layer rule; D-046 details; P06-02 ticked; every Microsoft 10.0.15 package → 10.0.16 (GHSA-rqwp-67g9-2w53).
- **Build/tests run:** build 0 warnings; 27 new tests red against stubs first, then green; 8 pin tests after a surviving mutation; mutations M1–M6 red; `dotnet test` 1881/1882 (known P3 load test); app-smoke 54 PASS.
- **Problems:** NU1903 on a fresh restore (new advisory, not caused by the new project); this PC's ASP.NET Core runtime 10.0.14 is affected (owner installs 10.0.16); M2 survived the integration tests.
- **Decisions:** 9 in the Close Report (owner reviews).
- **Next steps:** s90: push question; `Role` setting, DTOs, `IHostClient`, hidden-data contract test (D-049); owner-run script for spike 3 (Opus 5.5).
- **After the close (owner):** pushed `976616a` to `codenametempest14`; s89 decisions 1–9 confirmed.
- **After the close (owner), later:** pushed `3090259`; s88 decisions 1–9 confirmed (D-045..D-050, UI-05..07, run sheet, pinning wording).

## 2026-12-15 — P06 s90: role setting, host contracts, hidden-data contract test (D-049), spike 3 script

- **Status:** Completed (plan step 2 finished; no tick, P6 7/48)
- **Changes made:** `AppSettings.Role` (Host | Student, text only); `HostContracts` (`IHostResponse` + requests/responses), `IHostClient` + `HostCallResult<T>`, `StudentProjection` in Application/Network; host ping uses the shared `PingResponse`; `HostContractShapeTests` (unit) and `HiddenDataContractTests` (integration); `tools/spikes/spike3-low-privilege-runner.ps1`; D-048 / D-049 details.
- **Build/tests run:** red first (settings 4, sentinels 4/5); mutations M1–M6 red; forced restore + clean build 0 warnings; `dotnet test` 1909/1909; app-smoke 54 PASS.
- **Problems:** two build errors in the new tests (enum name, xUnit2008); auto mode refused the PowerShell parse check of the spike script (left to the owner's run).
- **Decisions:** 8 in the Close Report (owner reviews).
- **Next steps:** s91: push question; spike 3 result (owner); plan step 3 data model + migration test (Opus 5.5). Close Report: [s90](phase-reports/phase-06-classroom-network/sessions/2026-12-15_s90_CLOSE.md).
- **After the close (owner):** pushed `12d709b` to `codenametempest14`; s90 decisions 1–8 confirmed.

## 2026-12-15 — P06 s91: classroom-network data model (migration ClassroomNetwork)

- **Status:** Completed (plan step 3 finished; no tick, P6 7/48)
- **Changes made:** `Domain/Network.cs` (`LabPc`, `ClientSession`, `Attempt`, `Draft`, `Submission`, `SubmissionResult` + `AttemptStatus`, `SubmissionStatus`); mapping in `AdAstraDbContext` (unique pair attempt/student, `(AttemptId, IdempotencyKey)` unique, numbered submissions, one result per frozen test, one draft per question, 64-char unique token hash, NOCASE lab PC names, status/time CHECKs, CASCADE from an attempt, RESTRICT elsewhere); migration `ClassroomNetwork`; `NetworkMigrationTests` (51); P04-22 register extended; DATABASE.md §2.3, D-048 s91 details, READMEs.
- **Build/tests run:** red first (51/51, after a key fix so the red meant "no tables"); 33 migration mutations (M06, M13 survived weak tests → fixed and red; M17 equivalent; M17b red); clean build 0 warnings; `dotnet test` 1960/1960 (first 1958/1960: the P04-22 register, by design); app-smoke 54 PASS.
- **Problems:** MSB3027 DLL lock (build started while a test host still ran); auto mode refused a PowerShell process query (`tasklist` used).
- **Decisions:** 10 in the Close Report (owner reviews).
- **Next steps:** s92: push question; spike 3 result (owner); plan step 4 security core (tokens, sign-in with lockout and audit, lab-PC registration), Opus 5.5. Close Report: [s91](phase-reports/phase-06-classroom-network/sessions/2026-12-15_s91_CLOSE.md).
- **After the close (owner):** pushed `e20d202`, `b2e89e7` to `codenametempest14`; s91 decisions 1–10 confirmed.

## 2026-12-15 — P06 s92: security core (network sign-in, session tokens, lab PCs)

- **Status:** Completed (plan step 4 finished; no tick, P6 7/48)
- **Changes made:** `NetworkSessionService` (sign-in through `AuthenticationService` + `SignInChannel`: students only, lab PC in the audit row; 32-byte token, only SHA-256 stored; 60-minute sliding expiry, 8-hour maximum; bound to the lab PC, a token from another PC refused and ended; one open session per student; lab PC registered at first successful sign-in; blocked PC refused before the account is looked up) and `LabPcService` (list, block / unblock, `Permission.ManageLabPcs`). Lockout count made atomic (one `UPDATE` in a write transaction). SECURITY.md §12, D-047 details.
- **Build/tests run:** red first (43 network tests against stubs; the race test against the old P4 count); 25 mutations (21 red, M12/M12c equivalent, M12b a stated blind spot); clean build 0 warnings; `dotnet test` 2013/2013; app-smoke OK (first run: one flaky Monaco Discard check, passed on re-run).
- **Problems:** two mutations did not run as meant (no build, text not found), reported and redone; the M12 survivor explained (the transaction alone serialises the count).
- **Decisions:** 12 in the Close Report (owner reviews; decision 12 needs an answer before step 5).
- **Next steps:** s93: push question; decision 12; spike 3 result (owner); plan step 5 API (sign-in, my assessments first), Opus 5.5. Close Report: [s92](phase-reports/phase-06-classroom-network/sessions/2026-12-15_s92_CLOSE.md).

## 2026-12-15 — P06 s93: reset-password refusal; host sign-in and sign-out endpoints
[P06 · Classroom Network and Host Service · 7/48 done · 0 blocked · templates 84/84 · unverified 0]

- **Status:** Completed (s92 decision 12 built; plan step 5 first slice; no tick, P6 7/48)
- **Changes made:** a lab sign-in of a student whose password was reset answers `PasswordChangeRequired`, only after the right password and every other check, audited as Refused, account untouched (owner's s92 decision 12). Host API in `AdAstra.Host/HostEndpoints.cs`: `POST /api/sign-in`, `POST /api/sign-out`; one `HostRefusal(Code, Message)` body with fixed sentences; `Authorization: Bearer` + `X-AdAstra-Lab-Pc`; 4 KB body limit (Kestrel, chunked too); `no-store`. Ping, sign-in and refusal are real HTTPS calls in `HiddenDataContractTests`. SECURITY.md §12, D-047 details.
- **Build/tests run:** red first (3/7 decision-12 tests, 21/21 API tests); 22 mutation runs, all survivors explained and closed (E3a: dead Content-Length check removed; E10: better test); clean build 0 warnings; `dotnet test` 2045/2045; app-smoke OK.
- **Problems:** ASP0016 caught a discarded `IResult` at build time; two weak tests found by mutations and fixed.
- **Decisions:** 9 in the Close Report (owner reviews). Spike 3 can't be run by the agent (needs elevation).
- **Next steps:** s94: push question; spike 3 result (owner); "my assessments" service + `GET /api/my-assessments`, test first, Opus 5.5. Close Report: [s93](phase-reports/phase-06-classroom-network/sessions/2026-12-15_s93_CLOSE.md).
- **After the close (owner):** pushed `0bd87cb`, `e249a60`, `e59b60c` to `codenametempest14`; s93 decisions 1–9 confirmed.

## 2026-12-15 — P06 s94: "my assessments" service and endpoint
[P06 · Classroom Network and Host Service · 7/48 done · 0 blocked · templates 84/84 · unverified 0]

- **Status:** Completed (plan step 5 second slice; no tick, P6 7/48)
- **Changes made:** `MyAssessmentsService` + `Permission.TakeAssessments` (Student only): Published assessments of the student's active-term classes, with their own window (`AccommodationRules.Effective`), upcoming listed, ended left out, one line per assessment. `GET /api/my-assessments` (401 `SignedOut` for any bad session). Spike 3 script: description shortened to Windows' 48-character limit.
- **Build/tests run:** red first (24 + 1 service, 10 endpoint); 22 mutation runs (M5b equivalent, E1 closed by a stronger test); clean build 0 warnings; `dotnet test` 2082/2082; app-smoke OK.
- **Problems:** Stop hook ran tests during a mutation (false red, re-run clean); spike 3 first owner run failed on the account description length (nothing created); an owner-approved elevated launch is refused by auto mode.
- **Decisions:** 8 in the Close Report (owner reviews).
- **Next steps:** s95: push question; spike 3 result (owner re-run); start attempt, test first, Opus 5.5. Close Report: [s94](phase-reports/phase-06-classroom-network/sessions/2026-12-15_s94_CLOSE.md).
- **After the close (owner):** pushed `af0cbf0`, `79045a5`, `2b4d1ca` to `codenametempest14`; s94 decisions 1–8 confirmed.

## 2026-12-15 — P06 s95: start attempt service and endpoint
[P06 · Classroom Network and Host Service · 7/48 done · 0 blocked · templates 84/84 · unverified 0]

- **Status:** Completed (plan step 5 third slice; no tick, P6 7/48). Auto-pilot; owner-only phase.
- **Changes made:** `StudentWindows` (shared "given to this student, own window" rule); `AttemptService.StartAsync` (one NotFound answer, NotOpenYet / Ended, start + deadline recorded once by the host, one attempt resumed, lost race returns the winner, audit row with the attempt in one transaction); `POST /api/attempts` (session before body, 1 KB, 200 / 404 / 409 / 400 / 413 / 401); `AttemptResponse` contract case is a real HTTPS call.
- **Build/tests run:** red first (26/28 service, 16/16 endpoint); 29 mutation runs, all red in the end (3 survivors closed by new tests, incl. a forced race); clean build 0 warnings; `dotnet test` 2132/2132; app-smoke OK.
- **Problems:** the parallel-start test never hit the race (M13 survived); a mutation by occurrence landed in the wrong method (E1).
- **Decisions:** 10 in the Close Report (owner reviews).
- **Next steps:** s96: push question; spike 3 result (owner re-run); save draft, test first, Opus 5.5. Close Report: [s95](phase-reports/phase-06-classroom-network/sessions/2026-12-15_s95_CLOSE.md).

## 2026-12-15 — P06 s96: save draft service and endpoint
[P06 · Classroom Network and Host Service · 7/48 done · 0 blocked · templates 84/84 · unverified 0]

- **Status:** Completed (plan step 5 fourth slice; no tick, P6 7/48). Auto-pilot; owner-only phase.
- **Changes made:** `AttemptService.SaveDraftAsync` (own attempt, still given, existing position: else one NotFound; running before the stored deadline: else Ended; 50,000-character code limit; one row per question overwritten with host time, lost insert overwrites; no audit row per save); `IsRunning` shared with the resume; `PUT /api/drafts` (session before body, body limit 304,096 bytes, `AttemptNotFound`, `CodeTooLong`); hidden-data contract case now a real call; refusal table; docs.
- **Build/tests run:** red first (18/21 service, 20/20 endpoint); 30 mutation runs (D15 survived first, assertion added; D11 equivalent; E8 race-only, as s95); clean build 0 warnings; `dotnet test` 2176/2176; app-smoke OK.
- **Problems:** the first mutation run took ~5 min per mutation; stopping it left mutation D16 in the source, found by a marker check and restored by hand before any build or commit; runner fixed.
- **Decisions:** 10 in the Close Report (owner reviews).
- **Next steps:** s97: push question; spike 3 result (owner re-run); submit, test first, Opus 5.5. Close Report: [s96](phase-reports/phase-06-classroom-network/sessions/2026-12-15_s96_CLOSE.md).

## 2026-12-15 — P06 s97: submit service and endpoint
[P06 · Classroom Network and Host Service · 7/48 done · 0 blocked · templates 84/84 · unverified 0]

- **Status:** Completed (plan step 5 fifth slice; no tick, P6 7/48). Auto-pilot; owner-only phase.
- **Changes made:** `AttemptService.SubmitAsync` (ownership first; a re-sent key returns the first receipt before deadline / Closed / limit, else `KeyReused` for other code or question; `Ended`, `CodeTooLong`, `LimitReached` per question via `SubmissionRules.CheckNext`; numbered from 1 per question; Queued + `Submit` audit row in one transaction; Ended / LimitReached audited Refused; races settled by the unique indexes and a read-again loop); `Submissions` in `IAppDbContext`; `POST /api/submissions` (session before body, 200 for new and re-sent, `SubmissionLimitReached`, `IdempotencyKeyReused`, 400 for missing code or key); hidden-data contract case now a real call; refusal table; docs.
- **Build/tests run:** red first (30/36 service, 23/23 endpoint); 43 mutation runs (41 red, 0 survived, 2 did not build, covered by S27); clean build 0 warnings; `dotnet test` 2236/2238 (2 P3 timing tests under load, 9/9 alone); app-smoke OK.
- **Problems:** the Stop hook's build collided with the background mutation runner (MSB3027, no result affected); a shell-escaped edit of the runner broke a string (fixed with the editor).
- **Decisions:** 11 in the Close Report (owner reviews).
- **Next steps:** s98: push question; results, test first, Opus 5.5. Close Report: [s97](phase-reports/phase-06-classroom-network/sessions/2026-12-15_s97_CLOSE.md).

## 2026-12-15 — P06 s98: results service and endpoint
[P06 · Classroom Network and Host Service · 9/48 done · 0 blocked · templates 84/84 · unverified 0]

- **Status:** Completed (plan step 5 sixth slice; **P06-08 and P06-09 ticked**, P6 9/48). Auto-pilot; owner-only phase; owner chose "latest graded submission".
- **Changes made:** `AttemptService.ResultsAsync` (own attempt still given, else NotFound; latest Graded submission per question; visible passes always, hidden only counted; score and hidden passes only when `FeedbackRules.MayShow`, after close = Closed or everyone's last end incl. accommodations; no audit row); contract `FeedbackReleased` + `SubmissionNumber`; `SubmissionResults` in `IAppDbContext`; `GET /api/attempts/{id}/results`; hidden-data contract: every response type a real call, samples refused; refusal table; docs.
- **Build/tests run:** red first (22/26 service, 10/10 endpoint); 27 mutation runs (25 red, M11 equivalent, E5 race-only; M2 rewritten as M2b); clean build 0 warnings; `dotnet test` 2276/2277 (1 P3 timing test under load, 13/13 alone); app-smoke OK.
- **Problems:** two `QuestionResult` types (P05 bank, P06 contract): alias in tests, rename left for P08.
- **Decisions:** 11 in the Close Report (owner reviews).
- **Next steps:** s99: push question; grading worker (P06-10), test first, Opus 5.5. Close Report: [s98](phase-reports/phase-06-classroom-network/sessions/2026-12-15_s98_CLOSE.md).

## 2026-12-16 — P06 s99: grading service and worker
[P06 · Classroom Network and Host Service · 10/48 done · 0 blocked · templates 84/84 · unverified 0]

- **Status:** Completed (**P06-10 ticked**, P6 10/48). Auto-pilot; owner-only phase. Ran on Sonnet 5.5 (Opus 5.5 was advised; owner chose to start).
- **Changes made:** `GradingService` (claim, grade against every frozen test incl. hidden, penalty, one transaction, requeue on Ad Astra's own failure, recovery at start-up), `IHiddenTestRunner` seam, `GradingWorker` loop. Not wired into a running host (P06-07).
- **Build/tests run:** red first (23/23 service, 5/5 worker against stubs); 31 mutation runs (all red but W5, explained; M3, M6, M17 survived first and got tests); build 0 warnings; `dotnet test` 2309/2310 (1 P3 timing test, 4/4 alone); app-smoke OK. No real-engine end-to-end run.
- **Problems:** a CHECK constraint on Submissions (Graded needs GradedUtc and Score) broke my first "settled elsewhere" tests (test mistake).
- **Decisions:** 11 in the Close Report (owner reviews).
- **Next steps:** s100: push question; P06-11 / P06-12 evidence; host start-up (P06-07) with the worker; Opus 5.5. Close Report: [s99](phase-reports/phase-06-classroom-network/sessions/2026-12-16_s99_CLOSE.md).

## 2026-12-16 — P06 s100: audit events and atomicity checks
[P06 · Classroom Network and Host Service · 11/48 done · 0 blocked · templates 84/84 · unverified 0]

- **Status:** Completed (**P06-12 ticked**, P6 11/48; **P06-11 left open**: "only the host process" has nothing to test until lab-PC mode, P06-13). Auto-pilot; owner-only phase; Sonnet 5.5.
- **Changes made:** `SubmissionGraded` audit row in the grading transaction; atomicity tests (submit, start attempt, grading) using a database trigger; the parallelism worker test made load-independent.
- **Build/tests run:** audit row red first (2/3); atomicity tests proven by mutation (they held already); 7 + 2 mutation runs, all red in the end; build 0 warnings; `dotnet test` 2315/2315; app-smoke OK.
- **Problems:** my s99 parallelism test failed once under load (fixed-sleep assumption); one test-data slip (2.50 vs 5.00).
- **Decisions:** 5 in the Close Report, plus one question for the owner (P06-11).
- **Next steps:** s101: push question; P06-11 answer; P06-07 host start-up with the worker; Opus 5.5. Close Report: [s100](phase-reports/phase-06-classroom-network/sessions/2026-12-16_s100_CLOSE.md).

## 2026-12-16 — P06 s101 (host starts with the teacher app)
- **Done:** `HostPort` setting; `HostCertificateStore` (DPAPI, made once, unreadable = reported never replaced); `HostRuntime` (server + grading worker, busy port reported, stop with grace); `HostFirewall` command + `tools/host-firewall.ps1` (owner, elevated); retry backoff 30 s to 5 min; wiring in `App.xaml.cs`; first real end-to-end run (real Python over pinned HTTPS); app-smoke checks the real host. P06-07 NOT ticked (firewall rule not applied or reached from a second PC).
- **Verified:** `dotnet test` 2347/2347; app-smoke OK; 25+ mutations red; new tests red first (stubs) or proven by mutation.
- **Not shown:** firewall rule from a second PC; host stopped before a restore; DPAPI with a changed Windows user.
- **Problems:** unexportable key (split creation); a mutation made a test hang (test now has a timeout).
- **Decisions:** 9 in the Close Report (port 47443, certificate never replaced, firewall by script, bind all addresses, start rules, order, backoff, new package, same Windows account until P09).
- **Next steps:** s102: push question; firewall script and port question to the owner; P06-13 lab-PC mode; Opus 5.5. Close Report: [s101](phase-reports/phase-06-classroom-network/sessions/2026-12-16_s101_CLOSE.md).

## 2026-12-16 — P06 s102 (lab client and Student role)
[P06 · Classroom Network and Host Service · 12/48 done · 0 blocked · templates 84/84 · unverified 0]

- **Status:** Completed for its slices (**P06-11 ticked**, P6 12/48; P06-13 open). Auto-pilot; owner-only phase; Opus 5.5.
- **Changes made:** `AdAstra.LabClient` project (no SQLite in its closure) with `PinnedHostHandler` (moved) and `HttpHostClient`; `HostCallResult.RefusalCode`; Student role registers no database, accounts, backup or host and shows a stand-in lab screen; `app-smoke --lab-pc`.
- **Build/tests run:** red first (22/22 unit, 5/5 integration against a stub); 2 layer + 13 client + 2 real-window mutations (C10 survived = dead catch, removed); build 0 warnings; `dotnet test` 2377/2378 (P3 load test, 4/4 alone); app-smoke OK (with two new controls), `--lab-pc` 6/6, `--visual-test` only the 2 known UTC-clock checks.
- **Problems:** a real-window mutation first not applied (LF vs CRLF), caught by the all-PASS run; one duplicated smoke run.
- **Decisions:** 11 in the Close Report (separate lab-client project, refusal code, retry/refusal mapping, strict reading, code checked at creation, Student composition, stand-in, P06-11 tick with its limit).
- **Next steps:** s103: push question; owner question on shared lab Windows accounts (draft key); encrypted drafts, then P06-UI-01; Opus 5.5. Close Report: [s102](phase-reports/phase-06-classroom-network/sessions/2026-12-16_s102_CLOSE.md).

## 2026-12-16 — P06 s103 (encrypted drafts on the lab PC)
[P06 · Classroom Network and Host Service · 12/48 done · 0 blocked · templates 84/84 · unverified 0]

- **Status:** Completed for its slices (P06-13 still open: connect screen). Auto-pilot; owner-only phase; Opus 5.5.
- **Changes made:** owner chose the draft key scope (pooled lab Windows accounts → per-attempt key made by the host, memory only on the lab PC); `Attempts.DraftKey` + migration `AttemptDraftKey`; `AttemptResponse.DraftKey`; `LabDraftStore` (AES-256-GCM, wipe, sweep); D-048, DATABASE.md, SECURITY.md §13.
- **Build/tests run:** red first (host 5/6, migration 2/2, store 23/23); 14 mutations killed (S10 survived first, test strengthened); build 0 warnings; `dotnet test` 2407/2407.
- **Problems:** Start Report written late; two mutations needed retargeting (prefix slip, CS0649).
- **Decisions:** 9 in the Close Report (key scope, base64url string, column + fill, layout, authenticated expiry, deadline exactly / 30 days, write-then-move, bad file = null, key zeroed on dispose).
- **Next steps:** s104: P06-UI-01 `lab-connect-to-host`, then tick P06-13; Sonnet 5.5. Close Report: [s103](phase-reports/phase-06-classroom-network/sessions/2026-12-16_s103_CLOSE.md).

## 2026-12-16 — P06 s104 (lab PC connect screen; P06-UI-01 and P06-13 ticked)
[P06 · Classroom Network and Host Service · 14/48 done · 0 blocked · templates 84/84 · unverified 0]

- **Status:** Completed. Auto-pilot; owner-only phase; Opus 5.5 (Sonnet 5.5 advised).
- **Changes made:** `LabConnectViewModel` + `IHostConnector` (Application/Network), `LabHostConnector` (LabClient), `LabConnectPanel` / `LabConnect` replace `LabStandIn` (template `lab-connect-to-host`); Student-role wiring with `LabDraftStore` on `<data>\drafts`, swept at lab start-up; targets 5 states × 4 themes (agent-approved); app-smoke `--lab-pc` drives the screen against a second app copy in Host role.
- **Build/tests run:** red first (41/44 against a stub); 22 mutations (M13 equivalent; M15/M16 survived first, tests added); build 0 warnings; `dotnet test` 2455/2455; UI-GATE No Mismatch 20/20; app-smoke `--lab-pc` 14/14, app-smoke 59 PASS.
- **Problems:** mutation runner hung on M4 (gate test without a timeout; restored and compared, timeouts added); a `%20` scratch path; the Stop hook reported a mutation; the first `--lab-pc` run read the previous try's messages.
- **Decisions:** 10 in the Close Report (address and code in memory only, address rules, four code boxes, checks before sending, messages, template changes, connected state, drafts folder, P06-13 tick scope, host copy in app-smoke).
- **Next steps:** s105: owner reviews s104 decisions (decision 1 is a question); P06-14 reconnect / queued submissions or P06-UI-02 status indicator; Opus 5.5 / Sonnet 5.5. Close Report: [s104](phase-reports/phase-06-classroom-network/sessions/2026-12-16_s104_CLOSE.md).

## 2026-12-16 — P06 s105 (reconnect, retry, encrypted submission queue; P06-14 ticked)
[P06 · Classroom Network and Host Service · 15/48 done · 0 blocked · templates 84/84 · unverified 0]

- **Status:** Completed. Auto-pilot; owner-only phase; Opus 5.5 (as advised).
- **Changes made:** `SubmissionOutbox` + `IOutboxStore` and `HostLink` (Application/Network); `AttemptDrafts` as the lab PC's encrypted outbox store (`{n}.outbox`; `Wipe` keeps queued submissions, `Sweep` treats them like drafts); `HostTestServer` can stop and start again on the same port and certificate; D-048 s105 details, ARCHITECTURE failure table, SECURITY.md §13, READMEs.
- **Build/tests run:** red first against stubs (outbox 16/17, store 12/13, link 12/13); `OutboxOverTheLinkTests` 4 against a real host (proven by mutations O3i, L5i); 31 mutation runs all red in the end (O4 retargeted, L10 survived first: test added); build 0 warnings; `dotnet test` 2504/2504; app-smoke `--lab-pc` 14/14.
- **Problems:** a hidden build error let `--no-build` run the runner's last mutated binaries (7 false failures); O4's target text did not exist; one store test stricter than the old behaviour.
- **Decisions:** 12 in the Close Report (encrypted queue on disk, refusals final, strict order, one round at a time, host clock decides, wipe keeps the queue, backoff 2–30 s for ever, any answer → online, back-online errors kept, link runs a delegate, tick scope, numbers never go back).
- **Next steps:** s106: owner reviews s105 decisions (5 is a question: grace period); P06-UI-02 status indicator (Sonnet 5.5) or P06-15 / P06-22 (Opus 5.5). Close Report: [s105](phase-reports/phase-06-classroom-network/sessions/2026-12-16_s105_CLOSE.md).

## 2026-12-17 — P06 s106 (connection status indicator; P06-UI-02 ticked)
- **Mode / model:** auto-pilot; owner-only phase; Sonnet 5.5 (as advised).
- **Changes made:** `ConnectionStatusViewModel` (tested), `ConnectionStatusIndicator` component (Tabler signal bars + label), specimen, target `connection-status-indicator` (4 states, agent-approved), CSS pulse.
- **Build/tests run:** view-model tests 8/9 red first; build 0 warnings; `dotnet test` 2513/2513 on two runs (the first run showed 1 unidentified failure); pass 16/16 Match (0 px), a deliberate fault turned it red; theme-check 0 failures.
- **Problems:** one unexplained failure in one full test run (output not saved).
- **Decisions:** 8 in the Close Report (a fourth look for the wrong host; red once anything is queued; bars show the link; spoken sentence; pulse off for reduced motion).
- **Next steps:** s107: owner reviews s106 decisions; P06-15 or P06-22 (Opus 5.5). Close Report: [s106](phase-reports/phase-06-classroom-network/sessions/2026-12-17_s106_CLOSE.md).

## 2026-12-17 — P06 s107: visible-test Run on the lab PC with no network (P06-15)

- **Status:** Completed (P06-15 ticked; P6 17/48, whole project 261/405, 64%). Auto-pilot, owner only, Opus 5.5.
- **Changes made:** `VisibleTestRunner` (Application/Network): visible tests only, through the lab PC's own engine, no host client; each test judged by its own rule, which now travels with `StudentTestCase` (kind + tolerances, `Policy()`); same limits and verdict as the host; compile error once; "could not run" for Ad Astra's own failure (log only); registered in Student role.
- **Files affected:** see [session close report](phase-reports/phase-06-classroom-network/sessions/2026-12-17_s107_CLOSE.md).
- **Build/tests run:** build 0 warnings; `VisibleTestRunnerTests` 12 (11/12 red first), `VisibleRunOfflineTests` 3 (real host stopped, real Python); 12 mutation runs (11 red, 1 equivalent); `dotnet test` 2528/2528; `teacher-assessment-preview` pass No Mismatch 12/12; app-smoke `--lab-pc` 14/14.
- **Problems and diagnosis:** one mutation did not compile (`if (false)` is unreachable code, and warnings are errors), so it was rewritten; a missing brace from a scripted edit was caught by the build.
- **Decisions:** 9 agent decisions in the Close Report (rule on the visible test, no host client, host limits, sequential, compile once, could-not-run, cancel throws, run limit left for P07-03, Student role only).
- **Next steps:** owner reviews decisions 1–9; next item P06-22 or P06-UI-03.
- **Owner explanation/review needed:** decision 8 (run limit while offline).

## 2026-12-17 — P06 s108: failure tests (P06-22)

- **Status:** Completed (P06-22 ticked; P6 18/48, whole project 262/405, 65%). Auto-pilot, owner only, Opus 5.5. s107 decisions 1–9 confirmed first; decision 8: the lab PC counts runs itself, network up or down.
- **Changes made:** `FailureOverTheLinkTests` (host restarted as a new process, lab app restarted while the cable is out on a PC 5 h ahead, another host on the host's port mid-exam, lab clock outside the certificate's dates); `HostTestServer.RestartAsNewProcessAsync`; **fix:** `LabDraftStore.KeepAfterDeadline` (a week): the start-up sweep compared the host's deadline with the lab PC's clock and deleted a running attempt's work when that clock ran ahead.
- **Files affected:** see [session close report](phase-reports/phase-06-classroom-network/sessions/2026-12-17_s108_CLOSE.md).
- **Build/tests run:** build 0 warnings; clock-ahead sweep tests 5 red first, then green; 4 new integration tests (5 cases); 5 mutations all red (M2, the pin checking dates, was caught by no earlier test); `dotnet test` 2538/2538; app-smoke `--lab-pc` 14/14.
- **Problems and diagnosis:** the sweep bug above.
- **Decisions:** 5 agent decisions in the Close Report (run limit on the lab PC, a week past the deadline, restart tested in one process, impostor shares the database, connect-time wrong code not repeated).
- **Next steps:** owner reviews decisions 1–5; next item P06-20, P06-21 or P06-UI-03.
- **Owner explanation/review needed:** decision 2 (changes the s103 sweep detail).

## 2026-12-17 — P06 s109: classroom exam end to end (P06-20)

- **Status:** Completed (P06-20 ticked; P6 19/48, whole project 263/405, 65%). Auto-pilot, owner only, Opus 5.5. s108 decisions 1–5 confirmed first (lab files kept a week past the deadline).
- **Changes made:** `ClassroomExamEndToEndTests`: the teacher sets up an Exam through the real services; a host made the way the app makes it; three lab PCs at once through the real lab-client stack (pinned client, encrypted drafts, outbox, Run on the lab PC); marks worked out by hand; isolation between students; a copied token ends the session; each student's own deadline (15 extra minutes for one). P07-07 note: call the host at least hourly. No product code changed.
- **Files affected:** see [session close report](phase-reports/phase-06-classroom-network/sessions/2026-12-17_s109_CLOSE.md).
- **Build/tests run:** build 0 warnings; the new test 3/3 runs; 7 mutations all red (M7, a student handed another's attempt, needs several students); `dotnet test` 2539/2539.
- **Problems and diagnosis:** three mistakes in the test itself (a 61-minute silent jump hits the 60-minute idle sign-out; the copied-token check ends the real session; the host replaces drafts), all designed behaviour, fixed in the test.
- **Decisions:** 5 agent decisions in the Close Report (one long test, PC names and folders stand for PCs, worker on the real clock, time in 5-minute steps with calls, the P07-07 note).
- **Next steps:** owner reviews decisions 1–5; next item P06-21 or P06-UI-03.
- **Owner explanation/review needed:** whether a 60-minute idle sign-out suits real exams.
- **Addendum (after the close):** the owner confirmed decisions 1–5; the 60-minute idle sign-out stays.

## 2026-12-17 — P06 s110: load test (P06-21)

- **Status:** Completed (P06-21 ticked; P6 20/48, whole project 264/405, 65%). Auto-pilot carried over from s109 (same conversation), owner only, Opus 5.5.
- **Changes made:** `ClassroomLoadTests`: 40 lab PCs press Submit at the same moment through the real lab-client stack against a host made the way the app makes it; receipts within a minute, queue drains, every mark right; two set-ups (app defaults, small teacher PC); numbers to the test output and `ADASTRA_LOAD_REPORT`. `LoadCollection` runs it alone. No product code changed.
- **Files affected:** see [session close report](phase-reports/phase-06-classroom-network/sessions/2026-12-17_s110_CLOSE.md).
- **Build/tests run:** build 0 warnings; load test 3 runs alone; 4 mutations, 3 red, 1 explained survivor; `dotnet test` 2541/2541 twice after the fix.
- **Numbers:** app defaults (8 workers, 16 slots, 16 cores): all 40 received ≤ 2.2 s, queue empty 4.8–6.1 s; 2 workers / 2 slots: queue empty ≈ 10 s; on a busy PC 13 s / 23 s.
- **Problems and diagnosis:** at full speed the load test made other timing tests beside it fail (a P3 flood test, then the worker back-off test); fixed by running it alone.
- **Decisions:** 5 agent decisions in the Close Report (burst at once, two set-ups, bounds, in the normal suite, numbers file).
- **Next steps:** owner reviews decisions 1–5; next P06-UI-03, P06-24 or the P06-01..06 decision items.
- **Owner explanation/review needed:** decision 4 (load test in the normal suite).
- **Addendum (after the close):** the owner confirmed decisions 1–5; the load test stays in the normal suite.

## 2026-12-17 — P06 s111: host network settings (P06-UI-03)

- **Status:** Completed (P06-UI-03 ticked; P6 21/48, whole project 265/405, 65%). Auto-pilot, owner only, Sonnet 5.5.
- **Changes made:** the *Classroom network* group of the System settings page (read-only): this PC's private IPv4 addresses, port, connection code, lab PCs signed in, and the Windows Firewall rule read with netsh (Open / Not set up / Wrong port / Turned off / Not checked, the exact add-rule command, Check again). `HostNetworkSettingsViewModel` with 23 tests; real address source and netsh probe; `LabPcService` registered in the Host role.
- **Files affected:** see [session close report](phase-reports/phase-06-classroom-network/sessions/2026-12-17_s111_CLOSE.md).
- **Build/tests run:** build 0 warnings; `dotnet test` 2564/2564; 8 mutations (2 survived first, tests tightened, all killed); pass `host-network-settings` 16/16 and re-taken `admin-system-settings` 24/24 No Mismatch; app-settings 25/25 and app-smoke OK on the real window; theme-check 0 failures.
- **Problems and diagnosis:** the real window showed a stale "Settings saved." on the new group and a weak "Check again" check; both fixed.
- **Decisions:** 8 agent decisions in the Close Report (third group not a new page; read-only, no Regenerate or Copy; address filter; netsh states; lab PC count; hidden note; registration; test port).
- **Next steps:** owner reviews decisions 1–8 and answers whether "Regenerate code" is wanted; then P06-24, P06-UI-04 or P06-01..06.


## 2026-12-17 — P06 s112: security review of the network work (P06-24)

- **Status:** Completed (P06-24 ticked; P6 22/48, whole project 266/405, 66%). Auto-pilot, owner only, Opus 5.5.
- **Changes made:** `/security-review` on `origin/main...HEAD -- src` (all P06 code): no HIGH or MEDIUM finding; no code changed. SECURITY.md §14 records the areas checked and the below-the-bar notes (classmate lockout mid-exam: P08 candidate, owner to decide). "Regenerate code" recommended not to build (the code is not a secret).
- **Files affected:** see [session close report](phase-reports/phase-06-classroom-network/sessions/2026-12-17_s112_CLOSE.md).
- **Build/tests run:** none needed (documentation only); last green run s111 (2564/2564).
- **Problems and diagnosis:** the local `main` ref does not exist on this PC; the review used `origin/main`.

## 2026-12-17 — P06 s113: assessment package export, USB fallback (P06-16)

- **Status:** Completed (P06-16 ticked; P6 23/48, whole project 267/407, 66%). Auto-pilot, owner only, Opus 5.5. Owner confirmed the s112 decisions 1–6.
- **Changes made:** `AssessmentPackage` (contents, an `IHostResponse`), `PackageFile` (zip + manifest bound as AES-256-GCM associated data, PBKDF2-SHA256 600,000, NFC passphrase of 10+ characters, bounds checked before the key is derived), `PackageExportService` (owner only, published only, a class it is given to, one `PackageExported` audit row). D-049 contract tests cover the package; P04-21 table extended. D-050 s113 details, SECURITY.md §15.
- **Files affected:** see [session close report](phase-reports/phase-06-classroom-network/sessions/2026-12-17_s113_CLOSE.md).
- **Build/tests run:** build 0 warnings; `PackageFileTests` 32 and `PackageExportTests` 14 (all red first); 20 mutation runs (M16 equivalent); `dotnet test` 2614/2614.
- **Problems and diagnosis:** one full run had the `GradingTests` back-off timing test fail under load (3/3 alone, then a clean full run). Two mutations did not build at first (field name, constructor) and were re-run.

## 2026-12-17 — P06 s114: the exam offline from a USB package on a lab PC (P06-17)

- **Status:** Completed (P06-17 ticked; P6 24/48, whole project 268/407, 66%). Auto-pilot, owner only, Opus 5.5. Owner confirmed the s113 decisions 1–9 and answered (b) typed username, no password and (c) results key from the same passphrase with its own label.
- **Changes made:** `OfflineExams` / `OfflineExam` (LabClient): open the package with passphrase + username, the host's window and deadline rules on the lab clock, one attempt per student and package in an encrypted `attempt.offline` record (resume keeps the first times), drafts and Submit presses in the lab store. `PackageSecret` (one PBKDF2 key, HKDF-SHA256 per label; P06-16's payload key now derived). `LabDraftStore` keeps the record in `Sweep` and `Wipe`. D-050 s114 details, SECURITY.md §15.
- **Files affected:** see [session close report](phase-reports/phase-06-classroom-network/sessions/2026-12-17_s114_CLOSE.md).
- **Build/tests run:** build 0 warnings; `OfflineExamsTests` 38 (all red first), `PackageFileTests` +6; 21 mutation runs (17 red, 3 explained survivors, M20 killed by a new assertion); `dotnet test` 2653/2658 then 2656/2658 (only `UntrustedProcessRunner*` load/timing tests, all green alone); Fast 1183/1183.
- **Problems and diagnosis:** a test row (`"jdoe\n"`) was wrong (valid after the trim) and was replaced. The first full run had 5 `UntrustedProcessRunner*` timing tests fail under load (17/17 alone; P03 code not touched).

## 2026-12-17 — P06 s115: the results package a lab PC exports for the teacher (P06-18)

- **Status:** Completed (P06-18 ticked; P6 25/48, whole project 269/407, 66%). Auto-pilot, owner only, Opus 5.5. Owner confirmed the s114 decisions 1–9 and answered (d) yes (a deleted record starts a new attempt; the import flags it).
- **Changes made:** `ResultsPackage` and `PackageFile.SealResults` / `OpenResults` (Application): kind `results`, manifest copies the assessment package's salt and iterations and names both ids, key = HKDF(package key, results label + results id), GCM tag as the signature. `OfflineExams.ExportResults` (LabClient) and the package's encrypted list of students (`students.offline`, written by every start before the record). D-050 s115 details, SECURITY.md §15.
- **Files affected:** see [session close report](phase-reports/phase-06-classroom-network/sessions/2026-12-17_s115_CLOSE.md).
- **Build/tests run:** build 0 warnings; `ResultsPackageFileTests` 15 (all red first), `OfflineResultsExportTests` 20 (18/19 red first, +1 after mutation X4); 21 mutation runs (17 red, 3 equivalent survivors, X4 killed by a new test); `dotnet test` 2693/2693 on the first full run.
- **Problems and diagnosis:** the new "results must name their assessment package" check first fired before the kind check and turned an s113 WrongKind answer into NotAPackage; moved after the kind check. Mutation X4 showed no test told "latest deadline" from "newest student's deadline" (they differ only when a lab clock is set back); test added.
