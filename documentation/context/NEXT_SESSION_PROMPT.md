# Continue Ad Astra (prompt generated 2026-12-03)

You are continuing **Ad Astra**, a Windows programming-assessment desktop app (teachers build coding assessments, students solve them in C, C++, Java, Python or C#). Repo: https://github.com/CodenameTempest14/ad-astra.git. Your branch: `codenametempest14` (work and push only there; see `git log -1` for the latest commit). Start with `git checkout codenametempest14` and `git pull`.

## HARD RULES (full text in CLAUDE.md and documentation/guides/CLAUDE-CODE-PLAYBOOK.md)
1. Read in this order and nothing more: CLAUDE.md, documentation/context/CURRENT_STATE.md, the current phase checklist in documentation/phases/, the last Session Close Report.
2. Start the session with a Session Start Report that includes the **Phase Progress table** (run `node tools/phase-report.mjs --md`) and says **which Claude model to use and why**.
3. Open every reply with the status line from `node tools/phase-report.mjs`.
4. **UI-GATE:** never continue to the next page until the current page passes its Playwright comparison with no Mismatch. No page/section/component without an Approved template.
5. No new feature is planned or built until the owner approves it in documentation/specs/FEATURES.md.
6. **Push only to your own branch** (owner: `codenametempest14`, Shem Dumpor: `shem-dumpor`) and **ask before every push**. Never push to `main` or the other person's branch.
7. **Ask before every merge to `main`**, naming the target; `main` changes only by a pull request that the other person reviews. In your first reply ask: *"Is this phase being built only by you, or is Shem also working on it?"* (Shem normally only reviews and pushes only when the owner asks).
8. **Working mode (HARD RULE 5):** in your first reply ask the owner: *"Auto-pilot or step-by-step approval for this session?"* Auto-pilot = you approve UI-GATE targets (marked as agent-approved in `approved.json`) and the owner reviews everything at the end; do not overdo it. Step-by-step = you ask for approval each time, then proceed. Either mode: if the session runs long, stop at a clean point and ask whether to refresh.
9. At the end of the session, **in this order**: Session Close Report (with the Phase Progress table), update CURRENT_STATE.md, PROGRESS_LOG.md entry, then run `node tools/continuation-prompt.mjs` and **show the generated prompt and the progress table in your final message**. This is a HARD RULE.

## Where we are
[P03 · Execution Engine · 20/32 done · 0 blocked · templates 72/72 · unverified 0]

### Phase Progress (end of the previous session)
| Phase | Done / Total | Progress | % |
|---|---|---|---|
| P0 Kickoff, Requirements, and Working System | 45 / 45 | ██████████ | 100% |
| P1 Brand, Design System, and Template Acquisition | 35 / 35 | ██████████ | 100% |
| P2 Foundation and App Shell | 50 / 50 | ██████████ | 100% |
| P3 Execution Engine | 20 / 32 | ██████░░░░ | 63% |
| P4 Accounts and Persistence | 0 / 36 | ░░░░░░░░░░ | 0% |
| P5 Teacher Assessment Builder | 0 / 38 | ░░░░░░░░░░ | 0% |
| P6 Classroom Network and Host Service | 0 / 45 | ░░░░░░░░░░ | 0% |
| P7 Student Workspace and Exam Workflow | 0 / 46 | ░░░░░░░░░░ | 0% |
| P8 Reporting, Diagnostics, Hardening, and Recovery | 0 / 41 | ░░░░░░░░░░ | 0% |
| P9 Packaging and Classroom Deployment | 0 / 25 | ░░░░░░░░░░ | 0% |
| **Whole project** | 150 / 393 | ████░░░░░░ | **38%** |

### Recommended model for this session
**Opus 5.5** for P03-14/15/16 (telling application errors from student errors, security and sandbox evidence). **First reply: ask auto-pilot or step-by-step (HARD RULE 5 in CLAUDE.md).**

### Next concrete step
**s28 done (P03-14).** Next: P03-15 isolation evaluation / SECURITY.md, P03-16, P03-17, then the closing stress test and the Phase 3 close. (The P03-14 item below is finished.)
**s27 done** (CRLF → LF in the executor; P03-13 scoring; [s27 Close Report](../phase-reports/phase-03-execution-engine/sessions/2026-12-03_s27_CLOSE.md)). Next, in order: (1) **P03-14** application errors vs student errors kept distinct in results: `ExecutionOutcome.InternalError` / `IsApplicationError` exist; add pipeline-level tests and decide (ask the owner) whether a run that ended in `InternalError` counts as a failed test or is excluded from scoring and retried (today `ScoreCalculator.Passed` returns false for it, i.e. a failed test: that would punish a student for Ad Astra's fault). (2) P03-15 isolation evaluation / SECURITY.md, P03-16 limitations tested, P03-17 `/security-review`. (3) Then the **closing stress test** (phase-only rule below) and the Phase 3 close. Optional small item: one integration assertion that real C/Java output reaches the caller as LF (the matrix tests strip CR themselves).
**PHASE-ONLY RULE (owner, 2026-12-03): when Phase 3 nears its end, run a 100-simulated-students stress test (5 executor runs each = 500, mixed languages and outcomes) and report every error/bug; full text in the phase checklist section "Phase-only rule: closing stress test".**
(Older, s26:) **s25 done** (P03-11 C#; [s25 Close Report](../phase-reports/phase-03-execution-engine/sessions/2026-12-02_s25_CLOSE.md)). Next, in order:
**PHASE-ONLY RULE (owner, 2026-12-03): when Phase 3 nears its end, run a 100-simulated-students stress test (5 executor runs each = 500, mixed languages and outcomes) and report every error/bug; full text in the phase checklist section "Phase-only rule: closing stress test".** **s26 done** (P03-12; [s26 Close Report](../phase-reports/phase-03-execution-engine/sessions/2026-12-03_s26_CLOSE.md)). Next, in order: (done in s27: decision 4 settled, P03-13 built; ignore this old line) P03-13 scoring (D-012: weight passed ÷ total weight × points, all-or-nothing switch; a test passes when the run is Success and `OutputComparer.AreEqual` is true). Then P03-14.
(Older line kept:) **s25 done** (P03-11 C#). The s25 list was: P03-12 comparison policies, then P03-13.
Watch for (s25): the runner tests `A_timeout_also_kills_the_programs_the_program_started` / `Cancelling_also_kills_the_programs_the_program_started` each failed once under full-suite load (child id not printed in time), passed in every later run; why WER joined a .NET stack overflow only under some parallel load is not understood (the guard removes that path); the guard is x64 only; `DOTNET_*` variables reach the program (SECURITY.md, P03-15). **At the start of every session check `ListAgents` and `git status` for another live session on this folder** (s25 lesson).
Watch for (s24): only JDK 24 tested (older JDKs: encoding flags, JDK 8 `jre` home); `JAVA_TOOL_OPTIONS`/`JDK_JAVA_OPTIONS` on a lab PC would be picked up (the runner passes the parent environment): note for SECURITY.md (P03-15) and consider an explicit environment for the runner. The same question applies to `DOTNET_*` variables for C#.
Watch for (s23): the C# runtime on a fatal error may also go through Windows Error Reporting (the C/C++ abort fast-fail did; Java checked in s24: no WER): test a crashing program for exit code and a deletable run folder. If the abort helper must work with clang or msvcrt MinGW, test it there (only GCC UCRT64 tested).
Still open from s21: (2) when the executor is wired in (P05/P07), run toolchain detection at start-up; (3) **ask the owner** whether to build the Python single-process option (saves ~51 ms per run; changes decision 2): **do not build without a yes**; (5) record in SECURITY.md (P03-15/16) that wall-clock limits are unfair under load and that the timeout timer depends on a healthy thread pool (s22 finding).
0. **Lessons:** (s08) pass drift came from GPU painting, not layout; `--visual-test` runs WebView2 with `--disable-gpu`. If a pass drifts again, probe boxes over CDP before changing a target. (s09) **Never run `pass` after a failed build**: chain commands so a build error stops them. Blazor re-renders after a round trip: in smoke checks, wait for elements, never read the page at once. (s10) A parameterless component serving several routes is **reused** by Blazor and never gets `OnParametersSet`: subscribe to `NavigationManager.LocationChanged` (as `SectionPage` and `ShellLayout` do). (s18) For mutation checks, never switch off warnings-as-errors: write the mutation so it compiles cleanly (e.g. a `static readonly bool` switch, not `if (false && …)`).
1. **Phase 3, next items (s20):** P03-06, 07, 08, 09 done. P03-10 done (s24). Next: **P03-11 C#** (`dotnet` build/run, long first start vs the 30 s compile limit). Register `LanguageExecutor` + adapters in DI only when something needs it (P05/P07). Old s18 note kept for reference: P03-06 cancellation: first write the failing test (cancel a `sleep 30000` run, and a `spawn-child` run, after 300 ms; expect the end within a few seconds and the child gone), then add a `CancellationToken` to `RunAsync` that kills the job (probably a new `ProcessEnd.Cancelled`). Fix carry-over #2 (`SystemProcessRunner` does not kill on cancel) with it, and #7 (`ToolchainService` java probe) in this phase. Then the **Python adapter (P03-07)**: it must pass a **full path** (the runner never searches PATH, s18 decision 4) and force UTF-8 (`PYTHONUTF8=1` / `-X utf8`). Java needs `-Xmx` below the job memory cap. Known gaps to put into SECURITY.md (P03-15): WMI-started processes escape the job; a concurrent `Process.Start` elsewhere in the app can inherit our pipe ends; no process-count limit yet (s18 decision 8); the job does not limit files or network. P03-UI-01 `dev-execution-sandbox` to be marked RULED (needs a ruling line in the checklist). Phase 3 work goes to `main` only by a PR at the phase close.
2. **Done (s11):** `/dev/components` (visual-test mode only, URL-only) shows `ToastHost`, `AppModal`, `AppSpinner`, skeleton, `AppAlert`; app-smoke checks them. Not yet seen moving: spinner and `Glow` (animations are off in visual-test mode). `AppModal` still has no full focus trap.
3. **s12:** `/toolchains` has no sidebar row or top-bar link (URL only); decide how people reach it. The error page's database title carries the full file path (P02-05 text): owner may want it moved into the "why" line. Every `ErrorPage` `Fix` must start in lower case (the component adds "What to do:").
3b. The shell runs as a placeholder "Sample Teacher" with only the Teacher rows (`NavCatalog`, `ShellRole`); sidebar links work, Sign out is not wired. The Not Found page has no shell. Administrator rows arrive with the Admin Console; roles with accounts in P04.
4. Carry-overs: `Icon.razor` lists only the icons used so far (add a line per icon, MIT Tabler Icons); the pass is visual only, so add behaviour tests where a component has logic.
5. Delete the P1 spike `tests/ui-visual/spike/` only after asking.

### Waiting on the owner
- **Review of the s27 work:** P03-13 tick and s27 decisions 1–7 in the [s27 Close Report](../phase-reports/phase-03-execution-engine/sessions/2026-12-03_s27_CLOSE.md), especially 3 (rounding to 2 decimals) and 6 (a run that crashes after printing the right answer fails). **Push of the s27 commits** to `codenametempest14`. (s26 push: already on origin.)
- **Review of the s26 work:** P03-12 tick and s26 decisions 1–4 in the [s26 Close Report](../phase-reports/phase-03-execution-engine/sessions/2026-12-03_s26_CLOSE.md), especially 4 (CRLF before comparison: a real choice) and 1 ("whitespace-normalised" is only trailing whitespace). **Push of the s26 commits** to `codenametempest14`.
- **Review of the s25 work:** P03-11 tick and s25 decisions 1–5 in the [s25 Close Report](../phase-reports/phase-03-execution-engine/sessions/2026-12-02_s25_CLOSE.md), especially 2 (`-optimize-`: exact lines, slower loops) and 4 (stack-overflow guard as machine code; students see only "Stack overflow."). ~~Push of the s25 commits~~ already on origin (confirmed s26).
- **Review of the s24 work:** P03-10 tick, carry-over #7 fix and s24 decisions 1–6 in the [s24 Close Report](../phase-reports/phase-03-execution-engine/sessions/2026-12-02_s24_CLOSE.md), especially 1 (heap 3/4 of the cap) and 2 (class must be `public class Main`). ~~Push of the s24 commits~~ done at the start of s25 (owner said yes).
- **Review of the s23 work:** P03-09 tick and s23 decisions 1–5 in the [s23 Close Report](../phase-reports/phase-03-execution-engine/sessions/2026-12-02_s23_CLOSE.md), especially 1 (C++ `-static`) and 2 (the abort helper compiled into every C/C++ program). ~~Push of the s23 commits~~ done at the start of s24 (owner said yes).
- **Review of the s22 work:** decisions 1–7 in the [s22 Close Report](../phase-reports/phase-03-execution-engine/sessions/2026-12-02_s22_CLOSE.md) (named pipes secured by one instance + random name, fallback per run, 64 KiB buffers, load test not Fast). ~~Push of the s22 commits~~ done at the start of s23 (owner said yes).
- **s20 decisions 1–8: checked against the s21 benchmark** (table in the [s21 Close Report](../phase-reports/phase-03-execution-engine/sessions/2026-12-02_s21_CLOSE.md)): 1, 3, 4, 5, 6 (C only), 8 confirmed; **2** kept but costs ~51 ms (not ~30), single-process option waits for the owner; **7 revised** (starvation turns our slowness into the student's TimedOut: the s22 fix is a requirement of it). **Accepted by the owner (s21): the evidence-based verdicts are the decisions.** Not covered: the Python single-process option still needs an explicit yes.
- **Review of the s18 work:** P03-OPEN-04, P03-04, P03-05 ticks and s18 decisions 1–8 (Close Report), especially 1 (own CreateProcessW), 4 (no PATH search), 7 (shared output budget). ~~Push of the s18 commits~~ (on origin; confirmed at the start of s23).
- ~~**Review of the s17 work:**~~ P03-02 and P03-03 ticks, s17 decisions 1–7: **all confirmed by the owner** (5 = rename, done; 1–4, 6, 7 confirmed as built). ~~Push of the s15–s17 commits~~ done at the end of s17 (owner asked: "push to codenametempest14").
- **Review of the s13/s14 work:** P02-14/21/22 and CLOSE-01..05 ticks, s13 decisions 1-5, s14 decisions 1-4, questions (b) and (c); `OnExit` fix is the one unverified change.
- **Review of the s12 work:** `shared-toolchain-status` and `shared-error-page` target approvals (agent, auto-pilot) and s12 decisions 1-7 (Close Report), esp. decision 5 (start-up failure no longer exits).
- **Review of the s11 work:** `shared-startup-splash` target approval (agent, auto-pilot) and s11 decisions 1–6 (Close Report).
- **Review of the s10 work:** `shell-content-area` target approval (agent, auto-pilot) and s10 decisions 1–8 (Close Report).
- ~~Review of the s09 work~~ and ~~push of the s09 commits~~: push done at the start of s10 (owner approved); the review of the `shell-top-bar` approval and s09 decisions 1–7 still stands unless the owner says it is confirmed.
- ~~s05 + s06 target approvals~~ confirmed by the owner (s06). s05/s06 commits were pushed (3567cc3).
- ~~data-table stretch~~ approved in s06, then **reverted to the original design at the owner's request (s07)**.
- ~~Review of the s08 work~~ (sidebar approval + decisions 1–7, incl. `--disable-gpu` in visual-test mode): confirmed by the owner (s08). ~~Push of the s08 commits~~ done.
- ~~Review the three s07 target approvals~~ (empty-state, loading-indicator, alert-validation): confirmed by the owner (s08).
- ~~Push of the s06/s07 commits~~ done (origin was up to date at the start of s08).
- ~~`data-table` target approval~~: confirmed by the owner (s06), and the reverted original design confirmed (s08).
- Push of the s04 close commit to `codenametempest14` (asked at the end of the session).
- The pull request `codenametempest14` → `main`: owner said yes (s06); `gh` is not installed, so the owner opens it via the GitHub compare link; Shem reviews.
- ~~Review of D-025…D-033~~ approved by the owner (s06).
- **Look at the real window once:** icon, title, taskbar (P02-02 and P02-20). Run `src/AdAstra.Desktop/bin/Debug/net10.0-windows10.0.17763.0/AdAstra.exe` (after `dotnet build AdAstra.slnx`).
- Decide whether to re-open the three caveats inside ticked items (Close Reports, "Unverified changes").
- Shem's GitHub username and collaborator access.
- 10 held features (V1.1/Later) are revisited after the coding portion; multiple choice is deferred.
