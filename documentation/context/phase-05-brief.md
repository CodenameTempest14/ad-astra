# Phase 5 brief — what to load, what to ignore

- **Objective:** teachers create, configure, preview and publish assessments (F-TCH-01, 03, 04, 05, 06, 08, 09, 10, 11, 13, 14; F-ADM-12 default policies carried from P04-F05b).
- **Load:** `documentation/phases/phase-05-teacher-builder.md`, this brief, `documentation/phase-reports/phase-05-teacher-builder/PHASE_OPENING.md` and the approved plan (below), DATABASE.md section 2.2, DECISIONS D-012 and D-044, MASTER-PLAN sections 9.3, 9.4 and 13 Phase 5.
- **Plan:** approved by the owner in plan mode, s63 (`PHASE_PLAN.md` in the same folder once copied from the plan file).
- **Do not load:** other phase checklists, P03 execution internals (use only the `ICodeExecutor`, `OutputComparer`, `ComparisonPolicy`, `ScoreCalculator` surface), `design/` images except for the template of the page being built.
- **Layout:** entities in `AdAstra.Domain`; services, permissions and the student-view projection in `AdAstra.Application/Assessments`; EF mapping and migrations in `AdAstra.Infrastructure`; pages in `AdAstra.UI` copying the `AcademicStructure` pattern.
- **Rules specific to this phase:**
  - Every service method starts with `Guard.Require(actor, Permission.X)`; a test as Student and as another teacher proves the refusal.
  - Hidden test input and expected output never appear in the student-view projection, audit rows, events or logs; a test scans for them.
  - One student-view projection serves the preview and (in P7) the real student path.
  - Publishing needs every question ready (reference solution passes every test) and stores the frozen copy (D-044).
  - Statement markdown is untrusted input: render with raw HTML disabled, sanitize the output, never `MarkupString` on unchecked text.
  - Every migration is tested on a previous-era database with rows; no `DROP TABLE`/`ef_temp_`.
  - No wording that claims hidden tests are protected (single-PC limit, D-035 in P6).
- **Carry-over:** register one shared `ConcurrencyLimitedExecutor` (D-036) and run toolchain detection at start-up when the executor is wired in (s21). Adding a sidebar row means re-passing every page that shows the sidebar.
