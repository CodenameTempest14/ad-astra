# CLAUDE.md — Ad Astra

Windows desktop programming-assessment app (teachers create coding assessments,
students solve them in C, C++, Java, Python, C#). Offline; teacher PC hosts, lab PCs connect (D-008).
Stack: **C# / .NET (LTS) · WPF host + Blazor Hybrid (WebView2) · SQLite · Monaco**.
The owner is learning: explain before/while implementing (MASTER-PLAN §2).
Two people work here: the owner (CodenameTempest14) and Shem Dumpor. Each has their own branch.

## ⛔ HARD RULES (owner, 2026-10-29): never skip these
1. **Session start AND end: show the Phase Progress table** (`node tools/phase-report.mjs --md`) with
   percentages, and put it in the Start and Close Reports.
2. **Session end: leave a continuation prompt** the owner can copy and paste into the next session.
   Generate it with `node tools/continuation-prompt.mjs` (writes
   `documentation/context/NEXT_SESSION_PROMPT.md`) and **show it in your final message**. No prompt, no
   finished session.
3. **Push only to your own branch; no need to ask first (owner, 2026-12-16).** Owner = `codenametempest14`,
   Shem Dumpor = `shem-dumpor` (check `git config user.email` and `git branch --show-current` before pushing). Push your
   own branch after each commit that leaves the build and the tests green (never with a mutation or a half-done change in
   the tree), and say in the reply what was pushed (branch and commit range). Never push to `main` or the other person's
   branch, never force-push. A pre-push hook enforces this (`.githooks/`).
4. **Ask before every merge to `main`, naming the target** ("merge into `main`?"), even if the owner approved one earlier. `main` changes only through a pull request that the other person reviews (COLLABORATION.md); pushing straight to `main` is blocked. If the owner asks for it anyway, the agent explains this and asks them to confirm the merge route instead.

5. **Working mode: ask the owner at the start of every session (owner, 2026-12-01).** In the first reply ask:
   *"Auto-pilot or step-by-step approval for this session?"* and record the answer in the Start Report.
   - **Step-by-step (the method used so far):** the agent does the work, **stops and asks the owner for approval
     each time** (every UI-GATE target, every design choice the owner must see), and proceeds only after the owner approves.
   - **Auto-pilot:** the agent approves the UI-GATE targets itself, marks each one in `design/targets/approved.json`
     as "agent (approval delegated by the owner for session sNN; owner reviews at session end)", and the **owner reviews
     everything at the end of the session** and confirms or rejects. **Don't overdo it:** do a few checklist items, not
     the whole phase. Auto-pilot never covers merges to `main`, force-pushes, new features, scope or architecture changes
     (rules 3–4 and "Ask the owner before" still apply).
   - **Either mode:** if the session gets too far along or is taking too long (long context, many elements done,
     repeated fixes), **stop at a clean point and ask the owner whether to refresh the session** (write the Close Report
     and continuation prompt first). The owner's choice applies to that session only; ask again next session.

## Read these, in this order, at the start of every session — and nothing more
1. `documentation/context/CURRENT_STATE.md` — where we are, next step, blockers
2. The current phase checklist in `documentation/phases/`
3. The previous Session Close Report (linked from CURRENT_STATE)
Then only the files your task touches. Load MASTER-PLAN sections only when the
phase brief says so. Re-reading every document fills the context for nothing.

## Every session
- **Model advice (MDL):** the first reply of every session says which Claude model to use and why
  (*"Based on this session's work, you are advised to use Sonnet 5.5 because …"*). The Close Report
  recommends the model for the next session. Guide: playbook §4b.
- **Phase-owner question (owner, 2026-10-30):** in the first reply, ask: *"Is this phase being built only by you, or is Shem also working on it?"* Shem normally only reviews the owner's code and pushes only when the owner asks for his help (COLLABORATION.md). Record the answer in the Start Report.
- **Start:** write the Session Start Report *before* any change
  (`documentation/phase-reports/_templates/SESSION_START.md`).
- **Open every reply with the status line** from `node tools/phase-report.mjs`:
  `[P01 · Brand, Design System… · 9/25 done · 1 blocked · templates 45/45 · unverified 0]`
- **End:** Session Close Report (with Phase Progress table), update CURRENT_STATE.md, PROGRESS_LOG.md
  entry, answer *"Which parts did you actually run, and what are you unsure about?"*, commit, then
  **generate and show the continuation prompt** (hard rule 2).

## Hard rules
- **UI-GATE: never continue to the next page until the current page passes its
  Playwright comparison with no Mismatch** (MASTER-PLAN §3.5). One page at a time.
- No page, section or component is built without an **Approved** template in
  `design/TEMPLATE_REGISTRY.md`. Missing one? Search online, capture it, record it.
- At most **one** unverified change at a time (TST-7). A blocked check still counts.
- Tick checklist items in the **same commit** as the work, with evidence. Never from memory.
- Test-first for anything with a correct answer; watch the test fail first.
- A green test is not a fix — look at the running app.
- The repo wins over the docs: flag conflicts, fix the doc, continue.
- Service layer is authoritative; hiding a UI control is not security.
- Student code is untrusted (MASTER-PLAN §10). Never claim sandboxing without evidence.
- No real student data in screenshots, fixtures or logs.
- Ask the owner before: merge to main, force-push, history rewrite, deleting data,
  architecture/scope changes. Template choice does **not** need approval.
- Every folder has a README.md (`node tools/check-readmes.mjs`).
- **Themes (D-020):** several selectable themes (`design/themes/themes.json`); each must work with the
  templates. Use semantic colours only. After theme changes run `npm run theme-check` in `tests/ui-visual`.
- **No new feature is planned, templated or built until the owner approves it** in
  `documentation/specs/FEATURES.md`. Propose, then wait.
- Deployment: teacher PC = Ad Astra Host (only database, hidden tests); lab PCs = Student app (D-008).

## Working mode: autonomous inside a phase (owner, 2026-12-01) — the session mode in HARD RULE 5 decides how much of this applies
The owner approves the **design** before a phase starts and **decides at the end of it**. In between,
the agent works on its own.
- **Before the phase (owner approves):** the agent presents the phase plan (scope from the phase
  checklist, the templates it will use, the design decisions that matter) and waits for approval.
  Use plan mode for this.
- **During the phase (no need to ask):** implementation details, file layout, naming, refactors inside
  the phase's scope, bug fixes, test choices and template choices. Keep going through the checklist
  without stopping for confirmation. Record each non-obvious decision (what, why, alternatives) in the
  Session Close Report so the owner can review it later. Keep explaining while you work (owner is learning).
- **Still stop and ask** for everything in the "Ask the owner before" list above, for anything outside
  the approved phase plan, for new features (FEATURES.md rule), and when blocked or the plan turns out wrong.
- **At the end of the phase (owner decides):** give a phase review — what was built, decisions made,
  what was run vs. unverified, the Phase Progress table — then wait for the owner to accept, request
  changes, or start the next phase. Never start the next phase on your own.
- **Sdlc Assist plugin:** use it to identify the current SDLC phase and its QA gate. When its process
  conflicts with this file, `documentation/phases/` or the UI-GATE, **this project's rules win**.

## Commands
| What | Command |
|---|---|
| Phase report + status line | `node tools/phase-report.mjs` |
| Phase Progress table (markdown) | `node tools/phase-report.mjs --md` |
| Continuation prompt for next session | `node tools/continuation-prompt.mjs` |
| Check every folder has a README | `node tools/check-readmes.mjs` |
| Capture template candidates | `cd tests/ui-visual && npm run capture-templates [-- <id>]` |
| Rebuild template registry | `cd tests/ui-visual && npm run registry` |
| Build (warnings are errors) | `dotnet build AdAstra.slnx` |
| All tests (xUnit v3, Microsoft.Testing.Platform) | `dotnet test --solution AdAstra.slnx` |
| Fast tests only (what the Stop hook runs) | `dotnet test --solution AdAstra.slnx --filter-trait "Category=Fast" --ignore-exit-code 8` |
| Run the app | `src/AdAstra.Desktop/bin/Debug/net10.0-windows10.0.17763.0/AdAstra.exe` · add `--visual-test [--cdp-port=N]` for the repeatable mode (P02-08) |
| Smoke-test the real app (Playwright over CDP) | `cd tests/ui-visual && npm run app-smoke` (also `-- --visual-test`, `-- --expect-closed`) |
| Contrast scan of our own pages | `cd tests/ui-visual && npm run app-contrast` (also `-- --inject-fault`); app-smoke also takes `--broken-db-path` and `--hide-java` with `--visual-test` |
| EF Core migration | `dotnet dotnet-ef migrations add <Name> --project src/AdAstra.Infrastructure --output-dir Database/Migrations` |

## Context management (details: documentation/guides/CLAUDE-CODE-PLAYBOOK.md §4)
- New unrelated task → `/clear`. Long session → `/compact focus on <task>` early.
- Finish the unit of work before clearing; write the reports first.
- Use subagents for noisy read-only research; never for parallel writes.
- Watch for the six degradation symptoms (playbook CTX-7); say so out loud and clear.

## Where things live
`src/` app code · `tests/` tests + Playwright · `design/` templates, captures, baselines ·
`documentation/` plan, phases, reports, guides · `tools/` project scripts ·
`assets/branding/` icon · `deployment/` installer.
