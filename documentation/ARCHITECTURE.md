# Architecture (state at the end of Phase 3)

What exists today and how it fits together. The plan is MASTER-PLAN §8; where the two differ, this file describes the code.

## Projects (`AdAstra.slnx`)

| Project | Role | Depends on |
|---|---|---|
| `AdAstra.Domain` | Rules with no I/O (empty until Phase 3+) | nothing |
| `AdAstra.Application` | Use cases and shared services: `ToastService`, `ThemeService`, `StartupState`, `VisualTestMode`, `AppPaths`, settings and toolchain interfaces; **the execution contract** (`ICodeExecutor`, `ExecutionRequest/Result/Limits/Outcome`), `ConcurrencyLimitedExecutor`, `OutputComparer`, `ScoreCalculator` (`Application/Execution`) | Domain |
| `AdAstra.Infrastructure` | `JsonSettingsStore` (settings.json), `DatabaseInitializer` (SQLite + EF Core migrations), Serilog logging | Application |
| `AdAstra.Execution` | `Toolchains/` finds and probes compilers; `Running/` is the untrusted-process runner (Job Object, pipes, limits); `Languages/` is `LanguageExecutor` + one adapter per language | Application |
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

## Execution flow (Phase 3)

Nothing in the app calls the engine yet (P05 teacher preview and P07 student Run will). It is built and tested on its own.

```
caller (P05/P07)
  -> ConcurrencyLimitedExecutor        one shared instance; at most one run per logical core; waiting is not timed (D-036)
     -> LanguageExecutor               the one door (ICodeExecutor), the same for all five languages
        1. toolchain for the language   detected once, at the first run (ToolchainService); not usable = InternalError
        2. adapter.CreatePlan           file name + argument lists only (no I/O): C, C++, Java, Python, C#
        3. RunWorkspace.Create          random folder under AppPaths.RunsFolder
        4. write source (UTF-8, no BOM) + the plan's extra files (C/C++ abort helper, C# guard)
        5. build step, if any           UntrustedProcessRunner, CompileTimeout; non-zero exit = CompileError
        6. run step                     UntrustedProcessRunner, RunTimeout, stdin from the request
        7. map ProcessEnd -> ExecutionOutcome; CRLF -> LF once; delete the folder (never throws)
```

**UntrustedProcessRunner** (`Running/`) starts a program with `CreateProcessW` *already inside* its own Job Object
(`PROC_THREAD_ATTRIBUTE_JOB_LIST`), full path only, fixed minimal environment (`RunEnvironment`), only the three pipe
ends inherited. The job holds: memory cap for the whole run, at most 10 processes, UI limits, kill-on-close. A timeout,
a cancel or the output cap calls `TerminateJobObject`: the whole process tree dies. Stdout and stderr share one byte
budget. **Bounded drain (E17):** after the job's processes have ended the runner waits at most 2 s (`DrainLimit`) for the
rest of the output, then closes its pipe ends and keeps what it read, so a program that copied its stdout handle to a
process outside the job cannot hold the run (or its `ConcurrencyLimitedExecutor` place) forever. Our pipe ends are
overlapped named pipes (one instance, random name); a run falls back to anonymous pipes on dedicated threads if that fails.

**Outcomes:** `Success`, `CompileError`, `RuntimeError`, `TimedOut`, `OutputLimitExceeded`, `Cancelled` are the student's;
`InternalError` is Ad Astra's: the test is NotGraded and left out of the score (P03-14). **Scoring:** `OutputComparer`
(Exact / IgnoreTrailingWhitespace / NumericTolerance) decides if a test passed, `ScoreCalculator` turns passed weights into
points (D-012). Safety limits and gaps: `documentation/SECURITY.md`.

**Registration rule:** P05/P07 must register **one** `ConcurrencyLimitedExecutor` around `LanguageExecutor`; two
instances have two lines and the limit means nothing.

## UI structure

- Folder names under `AdAstra.UI/Components` and `Pages` follow template IDs in `design/TEMPLATE_REGISTRY.md`.
- `NavCatalog` lists the sidebar rows; the shell currently runs as a placeholder teacher until accounts (Phase 4).
- `Pages/Specimens/*` and `VisualSpecimen.razor` exist only for visual passes; they render in `--visual-test` mode. `/dev/components` and `/dev/editor` are test-only pages.
- Themes: `design/themes/themes.json` → `tools/build-themes.mjs` → `themes.css`; `ThemeService` stores the choice in settings.json.

## Cross-cutting decisions

Execution: practical isolation D-014 · runner hardening D-034 · host plan D-035 · concurrency limit D-036. Logging D-025 · settings JSON D-026 · EF Core + SQLite D-027 · `TimeProvider` for all time D-030 · native dark title bar D-031 · UI-GATE target images D-032 · icons as inline SVG D-033. Full list: `documentation/DECISIONS.md`.

## Known gaps (carried to later phases)

Accounts, the host service and the network: Phases 4, 6. The execution engine is not yet wired into the app (P05/P07); hidden-test runs need the host plan in SECURITY.md §7 (D-035) before P06. The six `/code-review` findings carried from Phase 3 are in its Closing Report. `AppModal` has no full focus trap. Review findings not fixed in Phase 2 are listed in the Phase 2 Closing Report.

## Classroom network (Phase 6 design, s88, not built yet)

Decisions D-045..D-050; plan `phase-reports/phase-06-classroom-network/PHASE_PLAN.md`.

```
Lab PC (Student mode)                                   Teacher PC (Host mode)
  Blazor UI + IHostClient  --- HTTPS, pinned cert --->  AdAstra.Host (Kestrel, minimal APIs)
  local engine: Run on visible tests                      |  guarded service methods (Guard.Require)
  encrypted drafts + submission queue                     |  SQLite (only copy), audit
  no database, no password, no token on disk              |  student-view projection (no hidden data)
                                                          |  submission queue -> grading worker
                                                          |     -> ConcurrencyLimitedExecutor -> IHiddenTestRunner (low-privilege account, D-035)
                                                          +  Admin / Teacher console (same process)
```

**Messages (all JSON over HTTPS, bearer token):** `POST /sign-in` (username, password, lab PC id) → token · `GET /assessments` (mine, with effective window and time limit) · `POST /attempts` (start; the host records the start time) · `PUT /attempts/{id}/draft` · `POST /attempts/{id}/submissions` (idempotency key; answers 202 with a submission id) · `GET /submissions/{id}` (permitted result only) · `POST /clarifications` · `GET /clarifications` · `GET /ping` (no token; used by the status indicator). Nothing returns hidden test data (D-049).

**Failure cases the design must answer (P06-22):**

| Case | What happens |
|---|---|
| Wrong connection code or another server | pinning fails closed; "Could not verify the host"; nothing is sent (s108: another host taking the host's address mid-exam gets nothing, the queue waits for the real host: `FailureOverTheLinkTests`) |
| Host unreachable / cable pulled | status "reconnecting"; typing and Run keep working; draft saved encrypted locally; Submit goes to the queue |
| Link returns | queued submissions are sent in order; the same idempotency key never makes a second submission (s105: `SubmissionOutbox` + `HostLink`, pings after 2, 4, 8, 16, then every 30 s; a queued submission that reaches the host after the deadline is refused there and reported) |
| Host restarted mid-exam | the token store is in the database, so sessions survive; submissions in "Grading" go back to "Queued" at start (s99 `RecoverInterruptedAsync`); s108: a restart as a new process keeps the session, the attempt's start, deadline and draft key, and takes the queue once |
| Token expired | the student signs in again; the draft is still there |
| Lab PC clock wrong | ignored: the host's start time and server clock decide the timer; the pin ignores certificate dates (s108: tested both ways); lab files are kept a week past the host's deadline so a lab clock that runs ahead does not sweep a running attempt's work at start-up (s108 fix) |
| Two submissions at once | one transaction per attempt; the second returns the first |
| 40 students submit in one minute | queue grows, worker drains it at N runs at once (N from the load test); the student sees "Queued" |
| Host closed by the teacher | lab PCs show "offline"; USB packages remain the fallback |

**Mode:** `Role = Host | Student` in settings.json; Student mode registers no `AppDbContext`, no admin pages, no `AdAstra.Host`.
