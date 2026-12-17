# SECURITY — running student code

> P03-15 (isolation evaluation) and P03-16 (limitations documented and tested), written s29, 2026-12-03.
> §9 (who can read the backup files, P04-F04) added s59, 2026-12-07.
> Decision behind it: **D-014** (practical lab protection). Plan: MASTER-PLAN §10.
> Rule for this file: every "enforced" line names the test that proves it; every "not enforced" line says whether
> a test shows it, or only the code / a cited source. Nothing here is claimed from memory.

## 1. The short answer

**Ad Astra does not sandbox student code.** It runs each program with **limits** (time, memory for the whole run,
output, at most 10 processes, no stray processes, no shell, a fixed minimal environment, no clipboard; s30 added the
whole-run memory cap, the process limit, the environment and the clipboard block) inside a Windows **Job Object**. That stops accidents (endless loops, huge output, programs left
running) and casual misuse. It does **not** stop a student who writes a program on purpose to read or change files,
use the network, or start a process outside Ad Astra's control. The tests in §5 show each of these is possible today.

What Ad Astra may say to users: *"Programs run with time, memory and output limits and are stopped completely when
they end."* What it must never say: "sandboxed", "isolated", "secure execution", "safe to run any code".

## 2. Where student code runs (D-008), and why that matters

| Where | What runs | Under whose Windows account | What is next to it |
|---|---|---|---|
| **Lab PC** (Student app) | **Run**: the student's code against the *visible* tests | The student's Windows account (D-014: a standard, non-admin account) | The student's own files; the lab PC's network |
| **Teacher PC** (Ad Astra Host) | **Submit**: every student's code against the *hidden* tests | **The account running Ad Astra Host** (today: the teacher's own account) | **The SQLite database (all students' work and marks), the hidden tests**, the teacher's files, the classroom network |

The lab PC risk is small: a student's program can do what that student could already do at the keyboard.

**The host is the real risk.** Hidden tests exist so that students never see them (MASTER-PLAN §12), but a submitted
program runs on the teacher's PC with the teacher's rights. With today's runner it can read the database and the
hidden test files (G2), change them, and send them out over the network (G3). §6 lists the options; choosing one is the
owner's decision before Phase 6 (the host) is built.

## 3. Threat model (what we defend against)

| Who / what | Defended? |
|---|---|
| A student's honest mistake: endless loop, endless printing, huge memory use, a crash, a stack overflow | **Yes**: limits and tests in §4 |
| A student's program that starts other programs (by mistake or to dodge the time limit) | **Yes**, for programs started the normal way; **no** for programs started through WMI (G5) |
| A curious student who tries to read other files or "look around" from their program | **No** (G2). On a lab PC that only shows their own files; on the host it shows everything (§2) |
| A student who wants the hidden tests or other students' marks, and writes code to get them | **No** on the host (G2, G3). Not solved until §6's recommendation is built |
| A determined attacker (Windows exploits, privilege escalation) | **No, and never claimed** (D-014) |

## 4. What IS enforced (with the test that proves it)

Default limits (`ExecutionLimits.Default`): compile 30 s, run 5 s, 1 MiB of output, 512 MiB per process. The
**compile step** (gcc, g++, javac, csc, Python's syntax check) runs through the same runner with the same limits:
a compiler is given untrusted input too.

| # | Protection | How | Evidence (test; "mutation" = the test failed when the protection was removed) |
|---|---|---|---|
| E1 | No shell; arguments reach the program exactly as given | `CreateProcessW` with a quoted argument list, never `cmd /c` | `UntrustedProcessRunnerTests.Arguments_arrive_exactly_as_given_and_no_shell_interprets_them` (`a & echo hacked`, `%PATH%`, `\|more` arrive as text) |
| E2 | No PATH search (a planted `gcc.exe` in the run folder is never picked) | Full path required | `A_program_name_without_a_folder_is_not_searched_on_PATH` |
| E3 | Wall-clock time limit | Timer races the program's end; then the job is killed | `UntrustedProcessRunnerLimitsTests.A_program_that_never_ends_is_stopped_at_the_timeout`; matrix tests (infinite loop) for all five languages |
| E4 | Every program it starts dies with it (timeout, cancel, **and** normal end) | Started **inside** the Job Object (`PROC_THREAD_ATTRIBUTE_JOB_LIST`), no breakaway allowed, `TerminateJobObject` | `A_timeout_also_kills_…`, `A_child_that_outlives_its_parent_is_killed_when_the_run_ends`, `Cancelling_also_kills_…`, `Gap_G4_…` (20 children, all gone) — mutations s18 |
| E5 | Memory cap **per process and for the whole run** (the same number: 512 MiB by default for all processes of a run together) | `JOB_OBJECT_LIMIT_PROCESS_MEMORY` + `JOB_OBJECT_LIMIT_JOB_MEMORY` (s30, D-034) | `A_program_over_the_memory_cap_fails_instead_of_using_the_memory` (mutation s18); Java/C# out-of-memory matrix tests; `UntrustedProcessRunnerIsolationTests.Enforced_the_memory_cap_counts_every_program_of_the_run_together` (four children of 100 MiB under a 256 MiB cap: alone `ok,ok,failed,failed`; **mutation s30**: without `JOB_MEMORY` all four fit) |
| E6 | Output cap (stdout + stderr share one budget); crossing it kills the run | Byte budget in the reader | `UntrustedProcessRunnerOutputCapTests` (mutation s18) |
| E7 | Cancel stops the program and everything it started | Same job kill | `UntrustedProcessRunnerCancellationTests` |
| E8 | **The program inherits only its three pipe ends**, none of Ad Astra's other handles (open files, database, logs) | `PROC_THREAD_ATTRIBUTE_HANDLE_LIST` | `UntrustedProcessRunnerIsolationTests.Enforced_the_program_cannot_use_a_handle_Ad_Astra_made_inheritable` — **mutation s29**: without the list the program wrote into Ad Astra's pipe |
| E9 | A crash never shows the "stopped working" dialog; C/C++ `abort()` and .NET stack overflow do not go through Windows Error Reporting | `JOB_OBJECT_LIMIT_DIE_ON_UNHANDLED_EXCEPTION`; `MinGwAbortHelper` (s23); C# stack-overflow guard (s25) | C/C++/C# matrix crash, assert, uncaught-exception and stack-overflow tests (s23, s25: red before the fix) |
| E10 | A fresh folder per run, deleted after it; old leftovers swept at start-up | `RunWorkspace` | `RunWorkspaceTests`; app-smoke saw the sweep in the real app (s17) |
| E11 | If Ad Astra itself crashes, the student's programs still die | `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE` | **Not tested** (it would need Ad Astra to be killed mid-run). Rests on Microsoft Learn: "terminates all processes when the last job handle closes" |
| E12 | Language settings from the environment cannot change Python | `python -I` (isolated mode ignores `PYTHON*` variables) | `PythonMatrixTests` isolated-flags test (s20). Since s30 E13 covers every language |
| E13 | **The program gets a fixed, minimal environment**, never Ad Astra's: `SystemRoot`, `windir`, `SystemDrive`, `NUMBER_OF_PROCESSORS`, `PROCESSOR_ARCHITECTURE`; `TEMP`/`TMP` = the run folder (temporary files are deleted with it); `PATH` = the program's own folder, System32, Windows. So `JAVA_TOOL_OPTIONS`, `DOTNET_*`, `CPATH`, `GCC_EXEC_PREFIX` on a lab PC change nothing, and no variable of Ad Astra's can be read | `RunEnvironment` + `CREATE_UNICODE_ENVIRONMENT` (s30, D-034; was gap G1) | `Enforced_the_program_does_not_see_Ad_Astras_environment_variables`, `Enforced_the_program_gets_exactly_the_minimal_environment`, `Enforced_TEMP_and_PATH_point_only_at_…` (all three red before the change, s30); the five language matrix suites pass with it |
| E14 | **At most 10 processes of a run alive at once** (the program itself included); Windows refuses the eleventh start | `JOB_OBJECT_LIMIT_ACTIVE_PROCESS`, `ProcessSpec.DefaultMaxProcesses` (s30, D-034; was gap G4) | `Enforced_a_run_cannot_have_more_than_ten_programs_at_once_and_all_die_with_it` (20 asked, 9 children started, 11 refused, all killed at the end; **mutation s30**: without the flag all 20 start). gcc, javac, csc and Python fit (matrix suites pass) |
| E15 | **UI limits** on the run's job: no reading or writing the clipboard, no use of other programs' windows (USER handles), no changing system or display settings, no new desktops, no global atoms, no log-off / shut-down | `JOBOBJECT_BASIC_UI_RESTRICTIONS` = all eight flags (`0xFF`) (s30, D-034; narrows gap G6) | `Enforced_the_programs_job_has_the_UI_limits` (the program asks Windows about its own job: `0xFF`; red `0x0` before the change). The behaviour of each flag rests on Microsoft Learn (JOBOBJECT_BASIC_UI_RESTRICTIONS); it is **not** tested by touching the real clipboard or windows. **Nesting:** if Ad Astra itself runs inside a job that has UI limits, Windows refuses to start the program in a second UI-limited job (`ERROR_NOT_SUPPORTED`, measured s30); the runner then starts it once more in a job **without** UI limits (all other limits stay) and counts it in `UntrustedProcessRunner.UiLimitFallbacks`. `Enforced_a_runner_that_itself_runs_inside_a_job_still_starts_programs` (red before the fallback). Whether the outer job's own UI limits then cover the program: likely, **not measured**. Inside an ordinary job without UI limits (VS Code, terminals, this test host) the UI limits apply normally (`0xFF`, measured from bash s30) |
| E16 | **A program the student built that is too big for the memory cap is the student's error**, not Ad Astra's: Windows refuses to start a C/C++ `main.exe` whose static data is bigger than the cap (`ERROR_COMMITMENT_LIMIT`, 1455, measured s31); the run is RuntimeError with a plain message. Before s31 it was InternalError, so the test was NotGraded and left out of the score (P03-14), which a student could trigger on purpose | `LanguageExecutor.RefusedForMemory` (only for a run program the build made, i.e. a relative name; java/python/dotnet and every other error code stay InternalError) | `CMatrixTests.A_program_too_big_for_its_memory_cap_…` (1 GiB and 1.9 GiB arrays: InternalError before, RuntimeError after; 3 GiB is a link error) and three `LanguageExecutorTests` (red before the fix) |
| E17 | **A pipe handle copied out of the job cannot hang the run**: after every process in the job has ended, the runner waits at most `DrainLimit` (2 s) for the rest of the output, then closes its ends, keeps what was read and finishes. Without this, a program that `DuplicateHandle`s its stdout into a process outside the job (same Windows user: allowed) kept the run, and its `ConcurrencyLimitedExecutor` slot, waiting forever (s33 `/code-review` finding 1) | `UntrustedProcessRunner.RunAsync` (bounded drain), `DrainCutoffs` counter | `Enforced_a_pipe_handle_copied_out_of_the_job_cannot_hang_the_run` (fake program `leak-stdout`): failed with a 20 s timeout before the fix, passes after (s33). Not covered: the blocking fallback transport (a read thread may stay behind; its output counts as empty) |

## 5. What is NOT enforced (known gaps)

"Shown by test" = a test in `tests/AdAstra.UnitTests/Execution/UntrustedProcessRunnerIsolationTests.cs` that **passes
while the gap exists**. If someone closes a gap, that test fails on purpose: update this table, then turn the test
round into an "enforced" one. All probes use only things the test made (temp files, a loopback listener, a random
variable name).

| # | Gap | Evidence | What it means |
|---|---|---|---|
| ~~G1~~ | ~~The program sees all of Ad Astra's environment variables~~ | **Closed s30** (D-034): now E13 | — |
| G2 | The program can **read and write any file the account can** (outside its run folder too) | Shown by tests (`Gap_G2_…read…`, `Gap_G2_…write…`) | On the host: the database and hidden tests (§2). Files it writes stay after the run (E10 deletes only the run folder). A C/C++ `#include "<any path>"` makes the **compiler** read a file, and part of it can come back in the compile error the student sees (not tested; follows from how compilers report errors). |
| G3 | The program can **use the network** | Shown by test (`Gap_G3_…`, loopback only) | It can reach the Host service, other lab PCs, and the internet if the room has it. A Job Object has no way to block this. |
| ~~G4~~ | ~~No limit on how many programs it starts; memory cap per process only~~ | **Closed s30** (D-034): now E14 and E5 | A run's 10 processes share one memory cap. |
| G5 | A program started **through WMI** (`Win32_Process.Create`) is **not in the job** and **outlives the run** | Shown by test (`Gap_G5_…`, not Fast: PowerShell start-up); Microsoft Learn (Job Objects): "Child processes created using Win32_Process.Create are not associated with the job." | A student can leave a program running on the PC after their run (on the host: running with the teacher's rights). Other ways to ask Windows to start a program (Task Scheduler, COM servers) are probably the same; **hypothesis, not tested**. |
| G6 | **Narrowed s30 (E15).** Still possible: the program can **open its own windows and message boxes** on the desktop (no UI flag stops that) | Microsoft Learn: none of the eight UI flags covers a process's own windows. Not tested on purpose (a test would pop up windows on the developer's desktop) | A message box waits for a click: the run then ends at the time limit (E3). Clipboard reading (the cheating path) is blocked by E15 unless the nesting fallback ran (E15) |
| G7 | Same Windows **account, privileges and integrity level** as Ad Astra | Code only: plain `CreateProcessW` (no restricted token, no AppContainer) | The root of G2, G3 and G5. |
| G8 | The time limit is **wall-clock**, not CPU time | Code (`WaitAsync(spec.Timeout)`); s21/s22 benchmarks; s29: two runner tests with a 1–1.5 s limit failed on every full test run because the PC was busy | Under heavy load (e.g. a whole class submitting at once to the host) a correct but slow program can be marked TimedOut through no fault of its own. Must be considered when P06 sets the host's parallelism; the closing stress test (Phase 3) measures it. **s31:** measured, 140–145 of 500 correct runs TimedOut with 100 students at once. **s32 (D-036):** `ConcurrencyLimitedExecutor` (at most one run per core inside the engine; the wait is not timed) brought it to 0 of 500 in two runs (control without it: 110). **Still open:** only works if every caller goes through one shared instance (wired in P05/P07, N set for the host in P06); the limit itself stays wall-clock, so a PC busy with other work can still cause it. |
| G9 | The timeout timer needs a **healthy .NET thread pool** | s22 finding (starvation made runs late) | Fixed for the pipes (s22); a different cause of starvation in the host app could delay timeouts again. |
| G10 | Another `Process.Start` elsewhere in Ad Astra, at the same moment as a run, can inherit the run's pipe ends | Code reasoning (s18); not tested | Then the run's output may not "end" until that other program ends. A correctness risk, not a data risk. |

## 6. Evaluation: what could close the gaps

Sources: Microsoft Learn pages listed in §8, read s29. "Not stated" = the page does not say, and we did not measure it.

| Option | What it would close | Available on the PCs? | Cost and risk | Unknowns |
|---|---|---|---|---|
| **Job Object (today)** | E1–E12 | Every Windows 10/11 | In place, tested | — |
| **Job Object, more flags**: explicit environment block, `ACTIVE_PROCESS` limit, `JOB_MEMORY` limit, `UILIMIT_*` flags | G1, G4, most of G6 | Every Windows 10/11 | Small change in the runner, testable with the existing probes | UI limits change job nesting: Microsoft Learn says jobs nest automatically only "if … neither job sets UI limits", so if Ad Astra itself runs inside a job (some launchers do), starting the program inside our job could fail. Must be tested. Does not touch G2, G3, G5, G7. |
| **Restricted token** (`CreateRestrictedToken`: drop privileges, deny-only SIDs, restricting SIDs) | Part of G7; G2 for files whose permissions name the user's groups | Every Windows 10/11 (API since Windows XP) | Medium. Compilers and runtimes often fail under a heavily restricted token and need trial and error per language. Microsoft Learn warns restricted-token programs should run on **another desktop** (window-message attacks): more work | Whether gcc, javac, the JVM, csc and dotnet run under it: not measured |
| **AppContainer** | G2 (no access to the user's files unless granted), G3 ("without the network capability, an AppContainer cannot access the network"), part of G6 (cannot affect other apps' windows) | Windows 8+ for the API; Windows 10/11 | Medium to high. Every toolchain folder and the run folder must be granted to the container; JVM and .NET behaviour inside one: not measured | Whether loopback is blocked for a Win32 AppContainer: **not stated** for Win32 (only for packaged apps). Whether it stops G5 (WMI): not stated |
| **Separate low-privilege Windows account** on the host (e.g. a local "AdAstraRunner" user with no rights to the data folder) | G2 and G7 on the host, by plain file permissions | Every Windows 10/11; needs a one-time admin setup per teacher PC (P09 installer) | Medium. Starting a process as another user needs its password or a service (`CreateProcessWithLogonW` / a Windows service); installer work; easy to explain to a teacher | Does not stop G3 (network) without a firewall rule for that account; G5 survives as that account (less harmful) |
| **Windows Sandbox** | Almost everything (a throwaway virtual machine) | **Not on Windows Home** ("Windows Sandbox is currently not supported on Windows Home edition"); needs Pro/Enterprise/Education, virtualization switched on in the BIOS, at least 4 GB RAM (8 recommended), 2 cores, an optional feature turned on. **This development PC runs Windows 11 Home**, so it was not tried | High. Start-up cost per run: not stated (and not measured); only `.wsb` configuration files are documented, no API for running many short jobs | Whether more than one can run at once: not stated |
| A full virtual machine (Hyper-V) | Everything | Not on Home; heavy for a teacher PC | High | — |

## 7. Recommendation (a proposal: the owner decides)

Building any of this is an **architecture change** (CLAUDE.md "Ask the owner before"), so nothing here is built yet.

1. **Phase 3 (owner: yes, s30, D-034). Done (s30): G1 → E13, G4 → E14 and E5, G6 narrowed → E15.** Original text: pass an **explicit, minimal environment** (G1), add a **process-count
   limit** and a **whole-run memory limit** (G4), and try the **UI limits** (G6) with a test for the nesting risk. All
   four are testable with the probes that already exist: the `Gap_G1` / `Gap_G4` tests would turn into "enforced" tests.
2. **Accepted by the owner (s30, D-035). Before the host runs hidden tests (P06), required:** student code on the teacher PC must **not** run with the
   teacher's rights next to the database. Recommended first choice: a **separate low-privilege local account** for
   hidden-test runs, with no access to the Ad Astra data folder (§6: works on Home, uses plain file permissions a
   teacher can understand), plus a **firewall rule** blocking that account's network (G3). Second choice to evaluate
   with a small spike: **AppContainer**. Windows Sandbox is ruled out as the base design (no Home support).
   **Spike 3 (2026-12-15, owner, Windows 11 Home):** the separate account ran, could not read a secret in the owner's
   profile nor list the real data folder (Access is denied), and could write its own work folder: the account route
   works (D-035). Still to build and prove: the firewall rule, a compiled program, the installer setup (P09).
3. **Until 2 is built, honest wording:** the host must not be described as protecting hidden tests or marks from a
   student's code. Add this to CLASSROOM-SETUP.md when P06 writes the host instructions.

## 7b. P03-17 security review (s31, 2026-12-03)

Two read-only passes, then each finding checked by hand (and measured where it could be):
1. **The s30 runner hardening** (`/security-review` on `main...HEAD`): no new vulnerability. The UI-limit fallback can be
   forced for later runs only by tampering with Ad Astra, which is G7. Environment block, PATH order, job flags on both
   job variants, struct layouts and constants checked against the SDK.
2. **All of `src/AdAstra.Execution` and `src/AdAstra.Application/Execution`**: one real finding, fixed (E16). Notes, not new gaps:
   - **Compiler planting (G2 + G5 + G7):** a program can write a fake `gcc.exe`/`python.exe` into a PATH folder the account
     can write to; toolchain detection would pick it at the next start and it would then build every later student's code.
     Covered by D-035 on the host (the low-privilege account cannot write there); on lab PCs it needs the account to have no
     writable PATH folder, or a fixed toolchain path in settings. Recorded for P06/P09.
   - **`PATHEXT`:** `PathExecutableLocator` would accept a `.cmd`/`.bat` toolchain, which runs through `cmd.exe`. Not
     injectable (no student-controlled argument), but it contradicts "no shell" in E1. Candidate for P08: accept `.exe` only.
   - **Undeletable run folder:** device names (`nul`, `aux.txt`) or names ending in a dot/space via `\\?\` paths can make
     the run folder impossible to delete (G2; a leftover, not a breach).
   - **`TrimEnd()`** in the trailing-whitespace policy trims every Unicode whitespace character, not only spaces and tabs:
     slightly more lenient than the teacher text says; no advantage to a student.
   Checked and found safe: command-line quoting, fixed file names (no student-chosen path), compile steps cannot run student
   code (csc `-noconfig` without MSBuild/analyzers, javac processor path = run folder, `python -I`), no student code runs
   between writing the files and the trusted build, `Directory.Delete` does not follow junctions/symlinks, named pipes
   (random name, one instance, first-instance flag, no remote clients), process created inside the job, output only stored,
   numeric comparison uses the invariant culture and refuses NaN/Infinity.

## 8. Sources and how to re-run the evidence

- Microsoft Learn, read s29: [Job Objects](https://learn.microsoft.com/en-us/windows/win32/procthread/job-objects)
  (WMI children not in the job; KILL_ON_JOB_CLOSE), [Nested jobs](https://learn.microsoft.com/en-us/windows/win32/procthread/nested-jobs)
  (UI limits stop automatic nesting), [JOBOBJECT_BASIC_LIMIT_INFORMATION](https://learn.microsoft.com/en-us/windows/win32/api/winnt/ns-winnt-jobobject_basic_limit_information)
  (ActiveProcessLimit, CPU-time limits), [JOBOBJECT_BASIC_UI_RESTRICTIONS](https://learn.microsoft.com/en-us/windows/win32/api/winnt/ns-winnt-jobobject_basic_ui_restrictions),
  [CreateRestrictedToken](https://learn.microsoft.com/en-us/windows/win32/api/securitybaseapi/nf-securitybaseapi-createrestrictedtoken),
  [AppContainer isolation](https://learn.microsoft.com/en-us/windows/win32/secauthz/appcontainer-isolation),
  [Implementing an AppContainer](https://learn.microsoft.com/en-us/windows/win32/secauthz/implementing-an-appcontainer),
  [Windows Sandbox](https://learn.microsoft.com/en-us/windows/security/application-security/application-isolation/windows-sandbox/)
  and [its install page](https://learn.microsoft.com/en-us/windows/security/application-security/application-isolation/windows-sandbox/windows-sandbox-install).
  Earlier (s18, Opening Report): Job Object, CreateProcessW and attribute-list pages.
- Re-run the isolation evidence: `dotnet test --project tests/AdAstra.UnitTests --filter-class "AdAstra.UnitTests.Execution.UntrustedProcessRunnerIsolationTests"`
  (7 tests; the WMI one takes a few seconds and kills the program it left behind).
- The probes are modes of the test-only stand-in `tests/AdAstra.FakeProgram` (`env`, `read-file`, `write-file`,
  `connect`, `spawn-many`, `wmi-spawn`, `use-handle`). It is never shipped.
- Re-check this file at: the Phase 3 close (P03-17 `/security-review`), any change to `UntrustedProcessRunner` or
  `JobObject`, P06 (the host), P08 (hardening), and P09 (installer: the runner account, if chosen).

## 9. Backup files: who can read them (P04-F04, s59, 2026-12-07)

**What a backup holds:** a full copy of the database, so every account's PBKDF2 password hash (D-037, never the
password), every record, and the audit trail. A restore also leaves a `-before-restore` copy of the same kind. Backups
are **not encrypted**. They have exactly the same protection as the live database next to them.

**Where:** `%LOCALAPPDATA%\AdAstra\backups\` (`AppPaths.BackupFolder`). Manual backups are `adastra-<UTC stamp>.db`, the daily
ones `-scheduled.db`, and safety copies `-before-restore.db`. Ad Astra **sets no ACL of its own**: the folder is created
with `Directory.CreateDirectory` and inherits its rights from `%LOCALAPPDATA%`.

**Checked on the development PC (s59, `icacls`):** `%LOCALAPPDATA%` and `%LOCALAPPDATA%\AdAstra` grant
`NT AUTHORITY\SYSTEM`, `BUILTIN\Administrators` and the signed-in Windows user Full control, all inherited
(`(I)(OI)(CI)(F)`). No other entries exist: **Everyone, Users and Authenticated Users get nothing**. The `backups` folder
did not exist yet on that PC (the installed build predated s59), so its rights were checked by the test below in the
same parent folder.

**Enforced by a test:** `BackupFolderAccessTests`
- **The check:** it makes a real backup under `%LOCALAPPDATA%\AdAstra-acl-test-…` (the same parent folder the app uses;
  removed afterwards). It then fails if Everyone, BUILTIN\Users or Authenticated Users may read the folder or the file, and
  it asserts the current user does have access.
- **The canary:** it grants Users read on purpose and shows the check flags it.

| Who | Can read the backups? |
|---|---|
| The Windows user who runs Ad Astra (on the teacher PC: the teacher) | Yes (needed) |
| Another standard Windows user on the same PC (for example a student who signs in to the teacher PC) | **No** (test above) |
| A Windows administrator of the PC, and SYSTEM | Yes. They own the machine; not defended (§3, D-014) |
| **A student's program run by Ad Astra on the teacher PC** (Submit, the host) | **Yes**: it runs as the teacher's account (§2, gap G2). Same exposure as the live database; closed only by §6/§7's choice before P6 |
| Anyone who copies the file to a USB stick (as the teacher) | Yes: the file is not encrypted |

**Not enforced / open:**
- No check at start-up that the folder's rights are still private: an administrator who widens them by hand is not warned.
- `ADASTRA_DATA_FOLDER` (tests only) moves all data, backups included, to a folder whose rights Ad Astra does not check
  (Known issues, revisit in P8).
- When P6 moves the host to its own low-privilege account (D-035), the data folder moves with it. This section and
  the test must then be redone for that account's folder.
- Retention (s59) deletes old *scheduled* backups (at most 23 kept, about a year), but manual backups and safety copies stay forever, and so do the old password hashes in them. `File.Delete` does not wipe the disk blocks (DATABASE.md §4).
- Encrypting backups is not planned; it would need a key the teacher must keep, and it is not in FEATURES.md.

Re-run: `dotnet test --project tests/AdAstra.IntegrationTests -- --filter-class "*BackupFolderAccessTests"` and
`icacls "%LOCALAPPDATA%\AdAstra"`.

## 10. Who may do what: the services decide (P04-21, s60, 2026-12-07)

**Rule (CLAUDE.md):** hiding a button is not security. Every Phase 4 operation is a service method that takes the
`Actor` and starts with `Guard.RequireAsync(actor, permission, action)`. The role → permission table is
`RoleRules` in `Application/Accounts/Authorization.cs` (Student: own password; Teacher: + own classes; Administrator:
+ accounts, academic structure, import, settings, backups, audit log).

**The Guard checks the account as it is now (s60).** Before s60 it trusted the roles the actor carried since sign-in.
Since s60 it reads the account on every check, and refuses when:
- nobody is signed in;
- the account id does not exist (the audit row then names nobody, because the column is a foreign key);
- the account is not active (deactivated while signed in);
- none of the account's *current* roles grants the permission (demoted while signed in, or an actor made up in code).

Each refusal writes one `Refused` audit row saying which of these it was and the permission needed, then throws
`NotAuthorizedException`. Every screen catches it and shows a refusal. Cost: one small read per guarded call.

**Enforced by a test:** `UnauthorisedOperationsAcceptanceTests` (`tests/AdAstra.IntegrationTests/Acceptance/`).
- **Every guarded method (36, 7 services)** is called by nobody, a Student and a Teacher, whenever that caller lacks the
  permission (98 calls). Each must be refused, leave exactly one `Refused` row, and leave every other table (read with
  plain SQL) and the backup folder unchanged.
- **The control:** the same 36 calls by a caller who has the permission are not refused.
- **Reflection keeps the list complete.** The test fails on a new public method that takes an `Actor` but is not in the
  table. It also fails on a new public method of these services that takes no actor and is not on the named list below.
- **The stale session:** deactivated, demoted, forged roles, an unknown id.

**Public methods without an actor, on purpose:**

| Method | Why |
|---|---|
| `NeedsFirstAdministratorAsync`, `CreateFirstAdministratorAsync` | first run, only while there are no accounts (D-038) |
| `SignInAsync` | signing in is how a person becomes an actor |
| `SystemSettingsService.PublicAsync`, `PasswordMinimumLengthAsync` | school name and password length, needed before sign-in (s57) |
| `SqliteBackupService.CreateScheduledBackupAsync` | the daily backup; only adds a file (s59) |
| `SqliteBackupService.ListBackups` | file names, dates and sizes. **Not guarded** (s60 finding); only the administrator's backup screen asks for it. Guarding it would change `IBackupService` (left for the owner to decide) |

**Network requests (P6, s92):** a lab PC proves who it is with a session token; `NetworkSessionService.AuthenticateAsync`
turns it into an `Actor`, and the same Guard then applies (§12). The HTTP endpoints that call it come in plan step 5.

Re-run: `dotnet test --project tests/AdAstra.IntegrationTests -- --filter-class "*UnauthorisedOperationsAcceptanceTests"`.

## 11. What teachers write, and who sees it (P05, s66 / s86 / s87, 2026-12-09)

**Question statements are Markdown shown as HTML** (`StatementRenderer`, `Application/Assessments/StatementRenderer.cs`, Markdig 1.6.0).
They reach the screen through Blazor's `MarkupString`, so the renderer is the only thing between what one teacher types and what
another teacher (a shared question), the teacher's preview, and later every student (P07) sees. Its rules:

| Rule | How | Proof |
|---|---|---|
| Raw HTML is shown as text, never as markup | `DisableHtml()` | `StatementRendererTests` (raw `<script>`, `<img onerror>`) |
| A link works only for `http`, `https` and `mailto`; any other target keeps its words as plain text | every `LinkInline` checked | `StatementRendererTests` (javascript, vbscript, data, file) |
| **The same rule for autolinks** (`<javascript:...>`). s86 security review: an autolink is its own node type (`AutolinkInline`), which the link loop never saw, so `<javascript:alert(1)>` became a live link. A stored XSS through a shared question, fixed s86 | every `AutolinkInline` checked (e-mail autolinks kept) | `An_autolink_with_an_unsafe_target_keeps_its_words_but_loses_the_link` (5 cases, red against the old code), `A_web_or_mail_autolink_stays_a_link` |
| No images | image links dropped, words kept | `StatementRendererTests` |
| Only the pipe-tables extension | `UsePipeTables()` only | mutation (s66: advanced extensions turned tests red) |

**Rule for later work:** a new Markdown extension, or any new place that shows teacher text through `MarkupString`, must go
through `StatementRenderer` and must filter **every** link node type it can produce.
**Not added:** a Content-Security-Policy in `index.html` as a second layer (it would need its own check of Monaco and Blazor).

**Hidden tests and reference solutions:**
- A student never gets a hidden test's input or expected output: `TestCaseVisibility.ForStudent` gives only the visible tests and
  the hidden *count*. No P5 screen shows a question to a student; **P07 must call it** (no student caller yet).
- Audit rows name a question by its title only, never its statement, tests or solution.
- Another teacher **reading** a shared question never sees its reference solution. **Cloning** a shared question copies the
  reference solution and every test, hidden ones included, into the cloner's own private copy. This is on purpose (owner
  decision s66 #3: teachers are trusted with each other's shared questions), was filtered as "not a vulnerability" in the s86
  security review, and is stated in `QuestionService`'s summary since s87.

**The P5 services are in the refusal table** of §10 (`UnauthorisedOperationsAcceptanceTests`); its reflection check fails on any
public `Actor` method not listed, so the counts in §10 (written in P4) have grown with every P5 service.

## 12. Lab PCs signing in through the host (P06 plan step 4, s92, 2026-12-15)

D-047 in code: `NetworkSessionService` and `LabPcService` (`Application/Network`), on the s91 tables `ClientSessions` and
`LabPcs`. Tests: `NetworkSessionServiceTests` (43, real SQLite, all red against a stub first) and the new race test in
`AuthenticationServiceTests`.

| Rule | How | Proof |
|---|---|---|
| The password check is the desktop's: one hash check always, lockout after 5, one generic failure (D-042) | `AuthenticationService.SignInAsync` with a `SignInChannel` | `Every_account_failure_gets_the_same_answer_…` (5 reasons), `Five_wrong_passwords_from_a_lab_pc_lock_…` |
| **Wrong passwords arriving at the same moment each count.** The P4 code read the count, added 1 in .NET and wrote it back, so two requests could both write "4": twice the guesses before the lock. Harmless on one desktop, real on a host serving a room | the database adds 1 in one `UPDATE` inside a write transaction, then reads the count | `Two_wrong_passwords_at_the_same_moment_both_count_so_the_fifth_still_locks` (two requests held together by a barrier; red against the old code: not locked). **Its limit:** it catches a count read before the password check (the P4 code). A read-then-write placed right after the check races only in a microsecond window, which the test cannot hit on demand (mutation M12b survived); the atomic `UPDATE` and the write transaction each prevent it on their own (M12, M12c: equivalent) |
| Only Student accounts sign in from a lab PC; a teacher's right password there is refused the same way and not counted as wrong | `SignInChannel.StudentsOnly` | `A_teacher_with_the_right_password_is_refused_…` |
| Every sign-in audit row names the lab PC | `SignInChannel.Origin` | `Every_sign_in_audit_row_names_the_lab_pc` |
| The token is 32 random bytes; **only its SHA-256 is stored**, the token is in no table and no audit row | `RandomNumberGenerator`, `HashToken` | `Only_the_sha256_of_the_token_is_stored_…` (searches the raw database file for the token) |
| A session ends after 60 minutes unused and at the latest 8 hours after sign-in | `IdleTimeout`, `MaxLifetime`, host clock (D-030) | `An_unused_session_expires_…`, `Each_use_moves_the_expiry_…`, `A_session_in_constant_use_still_ends_…` |
| A token sent from another lab PC is refused **and ended**, and audited (`SessionRefused`) | name compared, letter case ignored | `A_token_sent_from_another_lab_pc_is_refused_burned_and_audited` |
| One open session per student: a new sign-in ends the earlier one | ended in the sign-in's transaction | `Signing_in_again_ends_the_earlier_session_…`, `Another_students_session_is_left_alone` |
| A deactivated student or a blocked lab PC is refused at the next request | checked on every `AuthenticateAsync` | `A_student_deactivated_after_signing_in_…`, `A_session_on_a_lab_pc_blocked_directly_in_the_database_…` |
| A blocked lab PC refuses sign-ins **before** the account is looked up: the answer says nothing about the account and counts no failure | checked first | `A_blocked_lab_pc_refuses_sign_ins_without_touching_the_account` |
| A lab PC name is 1–63 of A–Z a–z 0–9 `-` `_` `.` (letter or digit first), so it is safe to store, audit and show | `LabPcName.IsValid` | `An_invalid_lab_pc_name_is_refused_…` (7 cases, incl. a line break and `<script>`) |
| Only administrators list, block and unblock lab PCs | `Permission.ManageLabPcs`, Guard | §10 refusal table (`LabPcService.*`), `RolePermissionTests` |

**Known limits (stated, not hidden):**
- The lab PC reports its own name. Binding a token to it stops a token carried to another PC; it does not stop someone who
  copies the token AND sends the right name. The pinned HTTPS link (D-046) is what keeps the token off the wire.
- A lab PC is registered by any student's first successful sign-in on it, so a student at home with their own password could
  register a made-up name if they could reach the host. The host is only on the classroom network (D-008).
- The token travels in a header of every request (plan step 5); the lab PC keeps it in memory only (P06-13).

**s93 additions (2026-12-15):**

| Rule | How | Proof |
|---|---|---|
| **A reset password (`MustChangePassword`) refuses the lab sign-in** with its own answer (owner, s92 decision 12): the change happens at the teacher's PC; the host has no change-password endpoint | `SignInChannel.RefuseWhilePasswordMustChange`, checked **last** (after the password, lockout, status and the student check), so only someone who knows the password learns it; audited `SignInFailed` / `Refused`; the account is left as it was (no count, no reset, no last-sign-in) | `A_student_whose_password_was_reset_gets_its_own_answer_…`, `A_reset_account_still_gets_the_generic_answer_for_every_other_reason` (5 reasons), `The_reset_refusal_is_audited_…_leaves_the_account_as_it_was`, `The_desktop_sign_in_of_a_reset_account_is_unchanged`; mutations D12-M1..M6 red (M1: the answer given before the password check, 6 tests red) |
| The host API (`HostEndpoints`): every refusal is one `HostRefusal` body with a **fixed sentence per code**, so an answer cannot carry a typed value, an account detail or an exception text; every account reason is the same 401 **byte for byte** | thin endpoints over `NetworkSessionService` | `HostApiTests.Every_account_failure_gets_401_and_the_same_body_…` (4 reasons; E11: the typed name added to the message, red) |
| A body that cannot be read is 400, one over 4 KB is 413, both before any account rule (no audit row); the limit holds with a Content-Length and for a chunked body | Kestrel's `IHttpMaxRequestBodySizeFeature`, set per endpoint | `A_body_that_is_not_a_sign_in_gets_400_…` (5 bodies), `A_body_over_the_limit_gets_413_…`, `…_sent_without_a_length_also_gets_413`; E3d/E3e red |
| A call that needs a session reads `Authorization: Bearer` (the scheme checked, not just its length) and `X-AdAstra-Lab-Pc`, each exactly once; anything else is 401 `SignedOut` with `WWW-Authenticate: Bearer`, and a bad call leaves the real session alone | `HostEndpoints.SessionOf` | `Sign_out_without_its_own_session_gets_401_…` (5 cases); E5, E6, E7, E10 red |
| No answer is cached (`Cache-Control: no-store`): it can hold a token | `NoStore` | `A_student_signs_in_over_https_…`; E2 red |
| An unexpected exception is a 500 with an empty body (the empty builder adds no error page) | `WebApplication.CreateEmptyBuilder` | not tested by a forced fault (stated) |

**s94 additions (2026-12-15):**

| Rule | How | Proof |
|---|---|---|
| A student sees only assessments **Published** and given to a class of an **Active** term they are **enrolled** in: no draft, no closed assessment, no other class's work, no archived term | `MyAssessmentsService.ListAsync`, one query joined from the student's own enrolments | `MyAssessmentsServiceTests` (draft, closed, other class, no class, left class, archived term, classmate); mutations M2a, M2b, M3, M4 red |
| The window shown is the student's own: their accommodation only, never another student's or another assessment's | `AccommodationRules.Effective` with the row of (this student, this assessment) | `Another_students_accommodation_is_not_applied`, `An_accommodation_on_another_assessment_is_not_applied`, the extra-minutes and own-window tests; M5, M6 red |
| Only students may list (`Permission.TakeAssessments`), checked by the service even behind a student-only session; a refusal is audited | `Guard.RequireAsync` | `A_teacher_or_administrator_is_refused`, `Nobody_signed_in_is_refused`, `A_deactivated_student_is_refused`, `RolePermissionTests.Only_students_may_take_assessments`, the refusal table (`StudentsOnly`); M1, M15 red |
| `GET /api/my-assessments` answers 401 `SignedOut` for any session that does not count (no token, unknown, other lab PC, no lab PC header, not Bearer, signed out, account deactivated) and never reaches the service then; a service refusal after the session check is the same 401 | `HostEndpoints.MyAssessmentsAsync` | `HostApiTests.My_assessments_*` (8 cases, incl. no listing audit row on a bad session); E1–E4 red |
| The list holds no hidden test, solution or question text | only `StudentAssessmentSummary` fields (id, title, mode, window, limit) | `HiddenDataContractTests` now calls the endpoint for real from the sentinel database (`PendingEndpoint` removed for `MyAssessmentsResponse`); E4 red |

**s95 additions (2026-12-15): start attempt**

| Rule | How | Proof |
|---|---|---|
| A student may start only an assessment they are given (Published or Closed, a class of an Active term they are enrolled in); anything else, an unknown id and a draft included, is ONE answer (404 `AssessmentNotFound`, the same bytes), so another class's assessments cannot be probed | `AttemptService.StartAsync` through `StudentWindows`, the rule "my assessments" uses (one place, so the list and the start cannot disagree) | `AttemptServiceTests` (draft / unknown / no class, other class, archived term, left class); `HostApiTests.Start_attempt_of_an_assessment_not_given_…` (same body for both); M17, M18, E4 red |
| The window is the student's own and the host's clock decides: before the own opening = `NotOpenYet` (opening moment open); at or after the own closing = `Ended`; a Closed assessment = `Ended`, for a resume too | `StudentWindow.NotOpenYet`, `Ended`; `TimeProvider` | the window tests; M2–M7, M16 red; E2, E5 red |
| The start and the deadline are recorded once by the host: deadline = earlier of start + own limit and own closing time (none if neither). A resume returns them as stored (a later schedule or accommodation change does not move them); at or after the deadline, or of an attempt no longer in progress, the resume is refused | `Attempts.StartedUtc` / `DeadlineUtc`, `DeadlineOf` | the deadline and resume tests; M8–M12, M14, M15 red |
| One attempt per student and assessment, also under concurrent starts: the unique pair refuses the second insert, which then returns the first row and writes no audit row | unique index + catch + re-read | `A_start_that_loses_the_race_…` (the race forced on every run by a wrapping factory), `Starts_sent_at_the_same_time_…`; M13 red (first survived: the parallel test alone never hit the race) |
| A new attempt and its audit row commit together (one transaction); a resume and a window refusal write none; a Guard refusal writes its own | `BeginTransactionAsync` | the audit tests; M19, M20 red |
| `POST /api/attempts` checks the session BEFORE it reads the body (a caller without one gets 401 whatever it sends); body over 1 KB = 413, unreadable = 400, both write nothing | `HostEndpoints.StartAttemptAsync` | `HostApiTests.Start_attempt_*` (16 cases); E1b, E3 red |
| The attempt holds no hidden test, solution or question text beyond the student's view | `StudentProjection.Attempt` (frozen copy) | `HiddenDataContractTests` now starts the attempt over the link from the sentinel database (case kind `Endpoint`) and searches its audit row |

**s96 additions (2026-12-15): save draft**

| Rule | How | Proof |
|---|---|---|
| A student may write a draft only into their OWN attempt, of an assessment still given to them, for a question position the attempt has; anything else (unknown attempt, another student's, left the class, no such position) is ONE answer (404 `AttemptNotFound`, the same bytes), and another student's draft is left untouched | `AttemptService.SaveDraftAsync`: the attempt looked up by id AND student; `StudentWindows` as for a resume; the question looked up by the attempt's own assessment and position | `SaveDraftTests` (unknown, another student's, left the class, positions 0 / 3 / -1, the attempt's own assessment); `HostApiTests.Save_draft_*` (classmate's attempt, one body for both); mutations in the s96 Close Report |
| Only while the attempt is running: in progress, before its STORED deadline, the assessment not Closed; else 409 `AssessmentEnded`. A window moved after the start neither locks the student out nor extends the attempt | `IsRunning` (shared with the resume), the stored `DeadlineUtc` | the deadline, moved-window, finished / timed-out and closed tests |
| Code at most 50,000 characters (`QuestionRules.MaxCodeLength`, the limit of a question's own code): else 413 `CodeTooLong`. Body at most `HostApi.MaxDraftBodyBytes` (6 x 50,000 + 4 KB, room for every character as a JSON escape): else 413 `TooLarge`, read no further | service check; Kestrel's per-request limit | `Code_up_to_the_limit_…`, `Save_draft_keeps_a_full_length_program_even_when_every_character_is_escaped_in_json`, the over-limit tests |
| One row per question, overwritten, stamped with the host's clock; two saves of the same question at once cannot crash or leave two rows: an insert refused by the key overwrites the row that won | `ExecuteUpdate` first, then insert, then (lost race) `ExecuteUpdate` again; no raw SQL (`RawSqlConventionTests`) | `A_save_that_meets_a_row_written_a_moment_earlier_overwrites_it` (the race forced by a wrapping factory), `Saves_sent_at_the_same_time_leave_one_row` |
| Students only (`Permission.TakeAssessments`) checked by the service; a save writes no audit row (autosave is ordinary use), a Guard refusal writes its own | `Guard.RequireAsync` | the refusal table (`StudentsOnly`), `A_save_writes_no_audit_row_and_a_guard_refusal_writes_one` |
| `PUT /api/drafts` checks the session BEFORE it reads the body; a missing or null `code` is 400 | `HostEndpoints.SaveDraftAsync` | `HostApiTests.Save_draft_*` (20 cases) |
| The answer holds only the time saved | `DraftSavedResponse(SavedUtc)` | `HiddenDataContractTests` now saves a draft over the link from the sentinel database (case kind `Endpoint`) |

**s97 additions (2026-12-15): submit**

| Rule | How | Proof |
|---|---|---|
| A student may submit only into their OWN attempt, of an assessment still given to them, for a question position it has; anything else is ONE answer (404 `AttemptNotFound`, the same bytes). This is checked BEFORE the idempotency key, so a key sent to another student's attempt never returns their receipt | `AttemptService.SubmitAsync`: the same lookup as the draft, first | `SubmitTests` (unknown, another student's, left the class, positions 0 / 3, `Another_students_key_sent_to_their_attempt_is_not_found_not_their_receipt`, `A_resent_key_from_a_student_who_left_the_class_is_not_found`); `HostApiTests.Submit_*` (three cases, one body) |
| Idempotent per attempt (D-048): a key already used in THIS attempt returns the first receipt (same id, number and time) and writes nothing, also after the deadline, after the attempt finished, after the assessment closed and after the limit is used up. The same key for another question or other code is 409 `IdempotencyKeyReused` and writes nothing. A key is scoped to its attempt: another attempt's identical key is a new submission | the key looked up before the running / limit checks; `Resent` compares question and code; unique index `(AttemptId, IdempotencyKey)` | the `A_resent_key_*` tests, `The_same_key_for_other_code_or_another_question_is_refused_and_writes_nothing`, `A_key_is_scoped_to_its_attempt` |
| A new submission only while the attempt is running (as for a draft): else 409 `AssessmentEnded` | `IsRunning`, stored `DeadlineUtc`, Closed | the deadline (29:59 accepted, 30:00 refused), moved-window, finished / timed-out, closed tests; Ended wins over a used-up limit |
| Numbered from 1 per attempt and question; the assessment's frozen `MaxSubmissions` per question through `SubmissionRules.CheckNext`: else 409 `SubmissionLimitReached` | count of the attempt's rows for that question | `Submissions_are_numbered_per_question`, `Another_students_submissions_do_not_count_towards_my_numbers`, the limit tests |
| Two submissions at once never share a number and never pass the limit together; the same key at once makes one row. The database decides: an insert refused by a unique index reads again (at most 10 rounds) and then answers with the winner's receipt, the next number, or the limit | unique `(AttemptId, AssessmentQuestionId, Number)` and `(AttemptId, IdempotencyKey)`; retry loop | three races forced by a wrapping factory (key, number, last allowed number) and two parallel tests (6 keys → numbers 1..6; one key six times → one row) |
| Code at most 50,000 characters (413 `CodeTooLong`); body at most `HostApi.MaxSubmitBodyBytes` (the draft's 304,096 bytes, 413 `TooLarge`); a missing code or idempotency key (a missing field reads as the empty key, which would fold every submission into one) is 400 and the service is not asked; the service treats both as programming errors | endpoint check; service `ArgumentException` | `Submit_with_a_body_that_is_not_a_submission_gets_400_*` (8 bodies), `An_empty_key_or_missing_code_is_a_programming_error` |
| The row (Queued, host time) and one Succeeded `Submit` audit row (target the submission; details: attempt, position, number; never the code) are written in ONE transaction; a submission that lost its race leaves no audit row. Ended and LimitReached write a Refused audit row (target the attempt); NotFound, KeyReused and CodeTooLong write none; a Guard refusal writes its own | explicit transaction | `A_new_submission_writes_one_succeeded_audit_row_naming_it`, `Ended_and_limit_refusals_write_a_refused_audit_row_and_other_refusals_none`, the race tests' audit assertions |
| `POST /api/submissions` checks the session BEFORE it reads the body; the answer holds only id, number and time | `HostEndpoints.SubmitAsync`, `SubmissionReceipt` | `HostApiTests.Submit_*` (23 cases); `HiddenDataContractTests` now submits over the link from the sentinel database (case kind `Endpoint`) and searches its audit row |

**s98 additions (2026-12-15): results**

| Rule | How | Proof |
|---|---|---|
| A student may read results only of their OWN attempt, of an assessment still given to them; anything else (unknown, another student's, left the class, an id that is not a whole number) is ONE answer (404 `AttemptNotFound`, the same bytes) | `AttemptService.ResultsAsync`: the lookup of draft and submit; the endpoint parses the id itself (no route constraint, whose own 404 would answer before the session check with another body) | `ResultsTests` (unknown, another student's, left the class); `HostApiTests.Results_of_another_students_or_an_unknown_or_unreadable_attempt_get_one_404_AttemptNotFound` (4 cases, one body) |
| Hidden tests leave the host as counts only: `HiddenTotal` always, `HiddenPassed` only once released; never input, expected output, program output or which hidden test passed | `QuestionResult` holds only numbers; passes counted from verdicts | `HostContractShapeTests`; `HiddenDataContractTests` reads results over the link from the sentinel database **with the feedback released and the sentinel hidden tests graded** (the fullest answer a student can get) |
| The score and the hidden pass count are shown only when `FeedbackRules.MayShow` allows it. "After close" = the assessment is Closed, or the LAST end of every class window, each taken with and without every accommodation of the assessment, has passed (the end itself counts). A window with no end keeps it shut until the teacher closes the assessment. Applying an accommodation to every class over-counts: it can only make the release later, never earlier | `AfterCloseReachedAsync`, `AccommodationRules.Effective` | `ResultsTests.After_close_*` (open, closed, the closing tick, a classmate's extra minutes, a classmate's own later end, another class closing later, a class with no end, no end at all), `Never_*`, `Immediately_*` |
| Per question the LATEST graded submission (highest number with status Graded; owner, s98); a later Queued or Grading one does not hide it; only a `Passed` verdict is a pass (`NotGraded` is not) | `MaxBy(Number)` over Graded rows; `Verdict == Passed` | `The_latest_*`, `A_later_submission_not_graded_yet_*`, `Not_graded_and_failed_verdicts_are_not_passes`, `Another_students_graded_submission_is_not_mine` |
| `GET /api/attempts/{id}/results` checks the session BEFORE it reads the id; students only (`TakeAssessments`); no audit row (reading one's own results is ordinary use) | `HostEndpoints.ResultsAsync`, `Guard.RequireAsync` | `HostApiTests.Results_*` (10 cases), the refusal table (`StudentsOnly`), `Reading_results_writes_no_audit_row` |
| **P06-09:** every response type the host can send is now checked from a REAL host answer; the completeness test fails if any case is a hand-made sample | `HiddenDataContractTests.Every_response_type_the_host_can_send_has_a_case_and_none_leaks` | all 8 response types, kind `Endpoint` |

**s101 additions (2026-12-16): the host starts with the app**

| Rule | How | Proof |
|---|---|---|
| The host's private key is never stored in the clear: one PKCS#12 blob protected with DPAPI for the current Windows user | `HostCertificateStore` (`ProtectedData.Protect`, `CurrentUser`) | `The_file_is_not_a_readable_certificate_without_the_windows_user_it_is_protected_for`; mutation M2 (no DPAPI) red |
| A certificate file that cannot be read is never replaced (a new one would change the connection code on every lab PC, and could hide a swap) | `LoadOrCreate` returns a problem and leaves the file | `A_file_that_cannot_be_read_is_reported_and_left_exactly_as_it_is_never_replaced`; mutation M1 red |
| A problem text never holds file bytes, key material or an exception message | type name only | `The_problem_text_does_not_contain_the_file_content_or_any_key_material`; mutation M3 red |
| HTTPS only: plain HTTP on the host port is not answered | Kestrel `UseHttps` only | app-smoke "plain HTTP is not answered" on the real app |
| The firewall rule is narrow: TCP, one port, local subnet, private and domain networks only, never public | `HostFirewall.AddRuleCommand` | `HostFirewallTests`; 5 mutations red. **Not applied by the app (not elevated) and not yet shown from a second PC.** |
| A busy or failing host start never stops the teacher's app; grading never runs without the door for students | `HostRuntime.StartAsync` | `HostRuntimeTests` (6), 6 mutations red |
| **Not claimed:** student code on the host still runs under the SAME Windows account as the app until the P09 installer sets up the low-privilege account (D-035, section 7.3). The first real run (`HostEndToEndTests`) does not change that. | | |

## 13. Drafts on a lab PC (P06-13, s103, 2026-12-16)

Lab Windows accounts are **pooled** (owner, 2026-12-16): the next student may sign in to Windows with the same account, so
nothing tied to the Windows user (DPAPI "current user", the profile folder's rights) separates one student's drafts from the
next. The key comes from the host instead (D-048, s103 change).

| Rule | How | Proof |
|---|---|---|
| Each attempt has its own random 32-byte draft key, made by the host and stored with the attempt; a resume gives the same key; it is not in the audit row | `AttemptService` (`RandomNumberGenerator`), `Attempts.DraftKey` | `AttemptServiceTests.A_new_attempt_gets_a_random_32_byte_draft_key…`, `…resumed_attempt_gives_back_the_same…`, `Every_attempt_has_its_own_draft_key`, `The_draft_key_is_not_written_into_the_audit_row`; mutations H2 (one fixed key) and H4 (projection ignores the key) red |
| Only the attempt's own student receives the key (the start / resume answer is built for the signed-in student's own attempt only) | `StudentProjection.Attempt`, ownership rules of s95 | `AttemptServiceTests` (one attempt per student, NotFound for anything not given) |
| The lab PC writes only AES-256-GCM files: no code, key, token, password or connection code in any file or path | `LabDraftStore` | `Neither_the_code_nor_the_key_is_on_disk_and_nothing_but_draft_files_is_written`, `The_same_code_saved_twice_gives_different_bytes`; mutation S5 (fixed nonce) red |
| A wrong key, a changed byte, a cut-off file, or a file moved to another question, attempt or host reads as "no draft", never as someone else's code | host, attempt, question, version and expiry bound as associated data | `Another_key_reads_nothing`, `A_changed_byte_anywhere_in_the_file_reads_nothing` (every byte), `A_file_copied_to_another_…` (×2); mutations S1–S3 red |
| Drafts are wiped when the attempt is handed in or over, and swept a week after the deadline (s108: the deadline is host time, the lab PC's clock may be off; no deadline: 30 days after the last save); leftover temporary files and unreadable files are swept | `AttemptDrafts.Wipe`, `LabDraftStore.Sweep`, `LabDraftStore.KeepAfterDeadline` | sweep / wipe tests; mutations S4, S7, S8, S10b red; s108 clock-ahead tests, mutation M1 red |

**Known limits (stated, not hidden):**
- The key is in the lab PC's memory while the attempt is open. Someone with administrator rights on that PC (or a program
  running as the same Windows account during the exam) could read it from memory; the files are protected at rest, not
  against a live attacker on the same session.
- Until the host is reachable again after a restart, the drafts cannot be opened (by design: the key is not on the PC).
- The store is built and tested; since s104 it lives in `<data folder>\drafts` (`%LOCALAPPDATA%\AdAstra\drafts` of the Windows
  account) and a lab PC sweeps it at every start-up (app-smoke `--lab-pc`). Saving while typing and the wipe on hand-in come
  with the P07 workspace; until then nothing on a lab PC writes drafts.
- The connect screen (P06-UI-01) keeps the teacher PC's address and the connection code in memory only: nothing about the host
  is written on a lab PC (checked by app-smoke), so a restart asks for them again.
- **Queued submissions (s105, P06-14)** are kept the same way: one AES-256-GCM file per queued submission
  (`{sequence}.outbox`, bound to host, attempt and its number, same attempt key), nothing readable on disk
  (`LabOutboxStoreTests.Nothing_readable_is_written…`; a renamed or moved file reads as nothing, mutations S3 / S3b red). The
  wipe at hand-in leaves them (they are work already handed in); they go when the host answers or with the sweep after the
  deadline. The same limits apply: readable only with the key in memory, so after a restart they wait until the student
  signs in again.

## 14. P06-24 security review of the network work (s112, 2026-12-17)

`/security-review` on `origin/main...HEAD -- src` (all of P06, s88–s111): one read-only pass over the changed source, then
the main claims re-read by hand. **No HIGH or MEDIUM vulnerability found; no code changed.**

| Area | Where it is enforced | Why it holds |
|---|---|---|
| Session tokens | `NetworkSessionService` | §12: 32 random bytes, SHA-256 only stored, 60 min idle / 8 h max, bound to the lab PC name, one session per student, blocked PC / deactivated / non-student refused on every call |
| Teacher or admin signing in from a lab PC | `SignInChannel.StudentsOnly`, `AuthenticateAsync` | refused at sign-in and again on every request |
| Every endpoint but sign-in checks the session before reading the body | `HostEndpoints.cs` (each handler calls `AuthenticateAsync` first) | then each service calls the Guard (`TakeAssessments`, account re-read) |
| A student cannot reach another student's attempt, draft, submission or results | `AttemptService` looks attempts up by `Id` **and** `StudentUserId == me` (`AttemptService.cs` results, drafts, submit) | every miss is the same NotFound (§12 tables, `HiddenDataContractTests`, `ClassroomExamEndToEndTests` M1/M2/M7) |
| No attempt outside what was given | `StudentWindows` (Published, given to the student's section, Active term, inside the window) and the stored deadline | §12 tables |
| A re-sent idempotency key cannot get around the deadline or the submission limit | `AttemptService.Resent`: the first receipt only for the same question **and** the same code, otherwise `KeyReused` | `SubmitTests` |
| Hidden tests never leave the teacher's PC | `TestCaseVisibility.ForStudent` (one filter), `StudentProjection`, `FeedbackRules.MayShow` | `HiddenDataContractTests` (all 8 answers, sentinels); refusals are fixed sentences; a 500 has no body; grading errors go to the host's log only |
| Pin | `PinnedHostHandler.Accepts` ignores Windows' verdict; `ConnectionCode.Matches` compares in fixed time; addresses are always `https`; `UseProxy = false` | `HostTransportTests`, `PinnedHostHandlerTests` |
| Lab files | `LabDraftStore` AES-256-GCM, fresh nonce, associated data; file names from a hash and numeric ids only (no path traversal) | §13 |
| No command injection | `NetshFirewallProbe` fixed argument list, constant rule name, no shell; `HostFirewall.AddRuleCommand` only shown, from a range-checked `int` | `HostNetworkSettingsTests`, `HostFirewallTests` |
| Request bodies | `System.Text.Json` into fixed sealed records, a size limit per endpoint, no type names read | `HostApiTests` |

**Below the bar (not vulnerabilities by the review's rules, recorded for the owner):**
- **A classmate can lock a student out for 15 minutes in the middle of an exam** by typing that student's username with
  wrong passwords 5 times from any lab PC (lockout is per account, §12). The usual way out does not help during an exam: a
  reset sets "must change password", and a lab PC refuses that account until the password is changed on the teacher's PC
  (s93). The audit row names the lab PC the guesses came from. A denial of service (the review excludes it), but real in a
  classroom. **Owner decided (s112): both fixes, as F-ADM-18 → P08-F12 (lock per lab PC and account, with an overall
  cap per account so invented lab PC names cannot give unlimited guesses) and P08-F13 (Unlock without a password reset).**
- The lab PC reports its own name (§12 known limit, unchanged).
- `HostNetworkSettingsViewModel` has no Guard of its own; it is used only on the teacher PC's own window, never over the
  network (the page is behind the administrator's settings permission).
- Student code runs under the host's Windows account until D-035 (§7.3, P09), unchanged.

## 15. USB assessment packages (P06-16, s113, 2026-12-17)

The assessment package (F-PLT-03, D-050) is the one way exam content leaves the teacher's PC without the network. File
format and rules: D-050 "Details settled in s113"; code: `PackageFile`, `PackageExportService` (Application/Network).

| Threat | What stops it | Evidence |
|---|---|---|
| Hidden tests or the reference solution on a lab PC | the questions go through `StudentProjection.Question` (the one filter, D-049); `AssessmentPackage` is an `IHostResponse`, so the shape test walks it and the sentinel test exports a real package from a database full of sentinels, opens it and searches both the opened JSON and the raw file | `HostContractShapeTests`, `HiddenDataContractTests`, `PackageExportTests` (mutation M1: hidden tests sent as visible, red) |
| Someone who finds the stick reads the exam before it starts | AES-256-GCM with a key from the teacher's passphrase (PBKDF2-SHA256, 600,000 iterations, 16-byte random salt); the readable manifest holds no title, class or question | `PackageFileTests` (nothing of the exam readable in the file bytes; manifest fields) |
| A changed package (other questions, other window, a lowered iteration count) | the exact manifest bytes are the GCM associated data; one wrong byte anywhere = `WrongPassphraseOrDamaged` | `PackageFileTests` (payload bytes, package id, a re-spaced manifest) |
| A crafted file that hangs or floods a lab PC | 32 MB cap before reading; exactly two entries; each entry read with its own byte limit whatever the zip claims; iterations 600,000–10,000,000 checked before any key is derived | `PackageFileTests` (not-a-package cases, size, iteration bounds) |
| Exporting someone else's exam | `ManageAssessments`, owner only, a class the assessment is given to; the same NotFound for every miss | `PackageExportTests` |

**Honest limits:** the secrecy is only as strong as the passphrase (at least 10 characters is a floor, not a guarantee);
anyone the teacher tells the passphrase, or who sees it typed on a lab PC, can open the package; a lab PC that opens a
package has the visible tests and statements in memory, as over the network. The results package (P06-18) is below.

**Taking the exam offline (P06-17, s114).** A lab PC opens the package with the passphrase and the student's typed
username (no password, owner's answer (b), s114); `OfflineExams` (LabClient) keeps the attempt's record, drafts and Submit
presses encrypted in the lab store. Keys: the passphrase gives ONE key (PBKDF2), from which HKDF-SHA256 derives a key per
use and label (`PackageSecret`): the payload key (never handed out), the offline folder key and the offline drafts key
(the latter per username), so no key does two jobs.

| Threat | What stops it | Evidence |
|---|---|---|
| The next student on a pooled lab account reads the last one's offline work | every file AES-256-GCM with a key from the passphrase AND the username; folder = keyed hash of package id and username, so no path names the student | `OfflineExamsTests` (another student sees no draft or submission; no username, package id, title or code in any path or file byte, UTF-8 and UTF-16) |
| A restart gives a student a fresh time limit | the first start and deadline are kept in an encrypted record bound to this student's folder; a resumed attempt past its deadline does not start | `OfflineExamsTests` (resume keeps the first start, UTC; past the deadline = Ended; mutations M7, M8, M19 red) |
| A record copied from a classmate's folder | the record is bound (GCM associated data) to its folder's host string; it does not open elsewhere and a new attempt starts | `OfflineExamsTests` (copied record) |
| Work after the deadline, or past the submission limit | the host's rules on the lab clock: closing moment = ended, deadline = earlier of start + limit and close, `SubmissionRules.CheckNext`, `QuestionRules.MaxCodeLength` | `OfflineExamsTests` (one tick before / at the deadline; limit per question) |

**Honest limits (owner-accepted with (b), s114):** anyone who knows the class passphrase and types a classmate's
username on the same lab PC opens and continues that classmate's offline attempt; deleting the record file (or the
whole folder) starts a new attempt with a new start time; the lab PC's clock decides the deadline, so a student who can
change the clock gets more time. The import (P06-19) shows the lab times, and the teacher's review stays the control (D-010).

**Results back to the teacher (P06-18, s115).** Whoever collects the results (normally the teacher, at the end) picks
the assessment package on a lab PC and types the class passphrase; `OfflineExams.ExportResults` (LabClient) writes ONE
results file for that lab PC: every student on the package's list with their first start and deadline (lab clock), latest
drafts and every Submit press with its idempotency key. File: the same zip as the assessment package, kind `results`, the
manifest naming the results id and the assessment package id and copying that package's salt and iteration count, so the
teacher's PC opens it with the passphrase alone and keeps no new secret (owner's (c), s114). Key: HKDF-SHA256 of the
package key with the label `ad-astra/package/v1/results` and the results id, so every results file has its own key.
"Signed" (D-050) is the AES-GCM tag over the bound manifest and the payload: a MAC under a key only a passphrase holder can
derive; a separate HMAC would use a key from the same secret and add nothing.

| Threat | What stops it | Evidence |
|---|---|---|
| Someone who finds the stick reads the students' names or code | AES-256-GCM; the readable manifest holds ids, salt, nonce and nothing else | `ResultsPackageFileTests` (no username, code or lab PC name in the file bytes) |
| Results changed on the way (another student's code, other times, another exam) | the exact manifest bytes are the associated data; one changed byte, another results id or another assessment package id in the manifest = `WrongPassphraseOrDamaged` | `ResultsPackageFileTests` (payload byte, both ids; mutations R1, R3, R4, R7 red) |
| An assessment package passed off as results, or the reverse | the kind is checked first and bound; relabelling it lets the file past the check and the tag refuses it | `ResultsPackageFileTests` (both directions, relabelled kind) |
| The lab PC's list of students tells who took the exam | the list (`students.offline`) is encrypted with its own label's key, in a folder named by a keyed hash of the package id | `OfflineResultsExportTests` (no username in any path or file byte; mutation X9 red) |

**Honest limits:** everyone in the class knows the passphrase, so a student can make or change a results file that opens
(D-050: the teacher's review is the control); a student's work is exported only while their files and the package's list
are on the lab PC (deleting them loses it, as deleting the folder did before); the times are the lab PC's clock.
