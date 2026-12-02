# Continue Ad Astra (prompt generated 2026-12-02)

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
[P03 · Execution Engine · 14/32 done · 0 blocked · templates 72/72 · unverified 0]

### Phase Progress (end of the previous session)
| Phase | Done / Total | Progress | % |
|---|---|---|---|
| P0 Kickoff, Requirements, and Working System | 45 / 45 | ██████████ | 100% |
| P1 Brand, Design System, and Template Acquisition | 35 / 35 | ██████████ | 100% |
| P2 Foundation and App Shell | 50 / 50 | ██████████ | 100% |
| P3 Execution Engine | 14 / 32 | ████░░░░░░ | 44% |
| P4 Accounts and Persistence | 0 / 36 | ░░░░░░░░░░ | 0% |
| P5 Teacher Assessment Builder | 0 / 38 | ░░░░░░░░░░ | 0% |
| P6 Classroom Network and Host Service | 0 / 45 | ░░░░░░░░░░ | 0% |
| P7 Student Workspace and Exam Workflow | 0 / 46 | ░░░░░░░░░░ | 0% |
| P8 Reporting, Diagnostics, Hardening, and Recovery | 0 / 41 | ░░░░░░░░░░ | 0% |
| P9 Packaging and Classroom Deployment | 0 / 25 | ░░░░░░░░░░ | 0% |
| **Whole project** | 144 / 393 | ████░░░░░░ | **37%** |

### Recommended model for this session
**Opus 5.5** for the s21 runner fix (overlapped pipes), then **Sonnet 5.5** for C++ (P03-09), Java (P03-10) and C# (P03-11). Switch to **Opus 5.5** if C# (`dotnet` project/restore) or Java (`-Xmx`, class names) hit surprises. **Opus 5.5** for the isolation evaluation (P03-15, SECURITY.md) or if the C/C++ adapters hit native-memory or quoting surprises. **First reply: ask auto-pilot or step-by-step (HARD RULE 5 in CLAUDE.md).**

### Next concrete step
OWNER DECISION (s21, confirmed by the owner in their own words): **merge options (a) and (b)**: (a) give the pipe reads their own long-running threads; (b) open the pipes for overlapped I/O. Build them as one fix in the runner: overlapped (truly asynchronous) pipes as the main mechanism (b), with dedicated long-running threads (a) for whatever overlapped I/O cannot cover (for example the stdin write or the process wait) and as the fallback if overlapped pipes cannot be opened. No need to ask again; if a detail of how to combine them is genuinely open, record the choice in the Close Report. Test-first: a 64-way flood regression test that fails today, then re-run `node tools/pipeline-bench/run.mjs` (target: 0 wrong of 400 mixed runs without raising the global minimum threads; option (c) was not chosen). Model: Opus 5.5 (overlapped Win32 pipes).
**After the fix, apply the evidence follow-ups (s21 Close Report, "New findings"):** (1) measure the C run overhead (~72 ms vs 14 ms for Python; Defender on the new `main.exe` is the hypothesis) with CreateProcess and folder deletion timed separately; (2) when the executor is wired in (P05/P07) run toolchain detection at start-up, not at the first run (first run cost 590 ms); (3) ask the owner whether to build the Python single-process option (saves ~51 ms per run, about 2x Python throughput; changes decision 2); (4) re-check compile caps and times for Java and C# (P03-10/11); (5) record wall-clock fairness under load in SECURITY.md (P03-15/16). **Do not build (3) without approval.**
**s21 DEFECT (details):** the runner starves the thread pool at about 64 concurrent runs (anonymous pipes block pool threads): flood programs end `TimedOut` instead of `OutputLimitExceeded`, 18-22 of 400 mixed runs wrong; `SetMinThreads(400,400)` made it 0 of 400. Fix options and evidence: [s21 Close Report](../phase-reports/phase-03-execution-engine/sessions/2026-12-02_s21_CLOSE.md), graphs in `documentation/phase-reports/phase-03-execution-engine/performance/`. Re-measure with `node tools/pipeline-bench/run.mjs`. s19–s21 were pushed (`2aea836`).
0. **Lessons:** (s08) pass drift came from GPU painting, not layout; `--visual-test` runs WebView2 with `--disable-gpu`. If a pass drifts again, probe boxes over CDP before changing a target. (s09) **Never run `pass` after a failed build**: chain commands so a build error stops them. Blazor re-renders after a round trip: in smoke checks, wait for elements, never read the page at once. (s10) A parameterless component serving several routes is **reused** by Blazor and never gets `OnParametersSet`: subscribe to `NavigationManager.LocationChanged` (as `SectionPage` and `ShellLayout` do). (s18) For mutation checks, never switch off warnings-as-errors: write the mutation so it compiles cleanly (e.g. a `static readonly bool` switch, not `if (false && …)`).
1. **Phase 3, next items (s20):** P03-06, 07, 08 done. Next: **P03-09 C++ adapter** (copy `CAdapter`: `g++ -std=c++17`, `main.cpp`, add `CppMatrixTests`), **P03-10 Java** (`javac` then `java -Xmx..` by full path, `Main` class; the adapter must find `java.exe` next to `javac.exe`; fix carry-over #7, the `ToolchainService` java probe), **P03-11 C#** (`dotnet` build/run, long first start vs the 30 s compile limit). Register `LanguageExecutor` + adapters in DI only when something needs it (P05/P07). Old s18 note kept for reference: P03-06 cancellation: first write the failing test (cancel a `sleep 30000` run, and a `spawn-child` run, after 300 ms; expect the end within a few seconds and the child gone), then add a `CancellationToken` to `RunAsync` that kills the job (probably a new `ProcessEnd.Cancelled`). Fix carry-over #2 (`SystemProcessRunner` does not kill on cancel) with it, and #7 (`ToolchainService` java probe) in this phase. Then the **Python adapter (P03-07)**: it must pass a **full path** (the runner never searches PATH, s18 decision 4) and force UTF-8 (`PYTHONUTF8=1` / `-X utf8`). Java needs `-Xmx` below the job memory cap. Known gaps to put into SECURITY.md (P03-15): WMI-started processes escape the job; a concurrent `Process.Start` elsewhere in the app can inherit our pipe ends; no process-count limit yet (s18 decision 8); the job does not limit files or network. P03-UI-01 `dev-execution-sandbox` to be marked RULED (needs a ruling line in the checklist). Phase 3 work goes to `main` only by a PR at the phase close.
2. **Done (s11):** `/dev/components` (visual-test mode only, URL-only) shows `ToastHost`, `AppModal`, `AppSpinner`, skeleton, `AppAlert`; app-smoke checks them. Not yet seen moving: spinner and `Glow` (animations are off in visual-test mode). `AppModal` still has no full focus trap.
3. **s12:** `/toolchains` has no sidebar row or top-bar link (URL only); decide how people reach it. The error page's database title carries the full file path (P02-05 text): owner may want it moved into the "why" line. Every `ErrorPage` `Fix` must start in lower case (the component adds "What to do:").
3b. The shell runs as a placeholder "Sample Teacher" with only the Teacher rows (`NavCatalog`, `ShellRole`); sidebar links work, Sign out is not wired. The Not Found page has no shell. Administrator rows arrive with the Admin Console; roles with accounts in P04.
4. Carry-overs: `Icon.razor` lists only the icons used so far (add a line per icon, MIT Tabler Icons); the pass is visual only, so add behaviour tests where a component has logic.
5. Delete the P1 spike `tests/ui-visual/spike/` only after asking.

### Waiting on the owner
- **s20 decisions 1–8: checked against the s21 benchmark** (table in the [s21 Close Report](../phase-reports/phase-03-execution-engine/sessions/2026-12-02_s21_CLOSE.md)): 1, 3, 4, 5, 6 (C only), 8 confirmed; **2** kept but costs ~51 ms (not ~30), single-process option waits for the owner; **7 revised** (starvation turns our slowness into the student's TimedOut: the s22 fix is a requirement of it). **Accepted by the owner (s21): the evidence-based verdicts are the decisions.** Not covered: the Python single-process option still needs an explicit yes.
- **Review of the s18 work:** P03-OPEN-04, P03-04, P03-05 ticks and s18 decisions 1–8 (Close Report), especially 1 (own CreateProcessW), 4 (no PATH search), 7 (shared output budget). **Push of the s18 commits** to `codenametempest14` (asked at the end of s18).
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
