# Phase 1 brief — what to load, what to ignore

- **Objective:** decide what Ad Astra looks like, element by element, before building it. No product code except the one WPF + Blazor spike (P01-18).
- **Load:** `documentation/phases/phase-01-design-system.md`, `design/DESIGN.md`, `design/TEMPLATE_REGISTRY.md`, `design/templates/template-manifest.json` (the source of the registry), `assets/branding/README.md`. Plan sections: MASTER-PLAN §3 (UI approach, UI-GATE §3.5) and the "UI inventory" lists of Phases 5 and 7 (about lines 1310 and 1380).
- **Do not load:** Phase 2–9 checklists (except the two OPEN-06 lines named below), `documentation/specs/FEATURES.md` unless a template needs a feature check, EngiRent material.
- **Templates in play:** registry holds 70 Approved elements (32 pages, 17 sections, 21 components) after s01. 30 plan-inventory elements are deferred by ruling (Opening Report).
- **Tools:** `cd tests/ui-visual && npm run capture-templates -- <id>` (captures; supports `selector` element crops), `npm run registry`, `npm run theme-check`, `npm run export-icons`.
- **How a template is added:** edit `design/templates/template-manifest.json`, capture, look at the image, set `approved`, run `npm run registry`. Never edit `TEMPLATE_REGISTRY.md` by hand (it is generated).
- **Hazard:** `npm run capture-templates -- <id>` re-captures every candidate of that element from the live demo sites, which overwrites the committed images (and `npm run registry` then copies them over `approved/`). Demo pages change over time. After a re-capture, restore any image you did not mean to change with `git checkout -- <file>` (s01 hit this on shared-login and teacher-assessment-list).
- **Out of scope:** application code, building any page, new features (FEATURES.md rule). Missing-template work for Phases 4 and 8 is deferred to each phase's own opening (ruling recorded in the Opening Report).
- **Recommended model:** Sonnet 5.5 for documents, exports and captures. Switch to Opus 5.5 for P01-18 (WPF + Blazor + CDP spike).
