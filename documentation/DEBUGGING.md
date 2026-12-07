# Debugging — the execution engine (Phase 3) and the database (Phase 4)

Written at the Phase 3 close (P03-CLOSE-04). Every entry says what you see, what it means, how to check, and what to do.
The engine is not wired into the app yet (P05/P07), so today you reproduce these through the tests, the stress tool
or a small console program that calls `ICodeExecutor`. Flow of a run: `documentation/ARCHITECTURE.md` ("Execution flow").

Where to look first
- **Toolchains page** (`/toolchains` in the app): which of the five languages was found, its path and version, or the problem and the fix.
- **Log files:** `%LOCALAPPDATA%\AdAstra\logs` (or the folder named by `ADASTRA_DATA_FOLDER`; tests use a temporary one).
- **`ExecutionResult.Outcome`:** `InternalError` is Ad Astra's fault; every other outcome describes the student's program.
  `InternalMessage` explains an InternalError in the log; it may contain paths and must never be shown to a student.

## 1. A compiler is missing or unusable
**You see:** `InternalError` with "Toolchain for 'c' is not usable: …" (the reason is the toolchain's own `Problem.Why`);
on the Toolchains page a red row, for example "C programs cannot be run: No C toolchain was found on this PC".
**Meaning:** detection (`ToolchainService`) looks for the tool on the PATH, runs it with its version flag (10 s limit per probe) and needs a
version number in the answer. A Microsoft Store stub, a Python 2, a program that does not answer, or a missing file
all count as "not usable". Detection runs **once**, at the first run, so a fix needs a restart of Ad Astra.
**Check:** run the tool yourself in a terminal (`gcc --version`, `g++ --version`, `javac -version`, `python --version`, `dotnet --version`).
**Fix:** install it and put its `bin` folder on the PATH, or set its full path under `ToolchainOverrides` in `settings.json`; restart Ad Astra.
A wrong override is reported as "The program set in Settings for … cannot be started": correct or remove that entry.
A test never fails because of a missing tool: it is NotGraded (excluded from the score) so no student loses marks for it.

## 2. Java fails
**"Java cannot be used":** `javac` was found but `java.exe` in the same JDK folder did not answer (a JRE-only install, or a mixed PATH).
The adapter always runs the `java.exe` next to the `javac.exe` it uses, never another one from the PATH. Install a full JDK; the
check also resolves Oracle's `javapath` stub to the real JDK folder (`javac -J-XshowSettings:properties` prints `java.home`).
**A student's Java program fails but plain Java works:**
- The public class **must be `public class Main`** (the file is `Main.java`, started with `-cp . Main`); another class name is a CompileError.
- The JVM heap is set to 3/4 of the memory cap (`-Xmx`): the JVM otherwise reserves 1/64 of RAM and could not start under a 128 MB cap.
- Output is forced to UTF-8 (`-Dstdout.encoding`, `-Dstderr.encoding`, `-Dfile.encoding`) because piped output was Cp1252.
- A JVM fatal error exits with code 1 and no Windows Error Reporting dialog: it is a RuntimeError.
- `JAVA_TOOL_OPTIONS` / `JDK_JAVA_OPTIONS` on the PC do **not** reach the program: the environment is fixed and minimal (`RunEnvironment`).
**Tested with JDK 24 only.** Older JDKs (encoding flags, JDK 8 `jre` home) are unproven.

## 3. A run was killed by the timeout
**You see:** `TimedOut`, `ExitCode` null, whatever output was read before the kill.
**Meaning:** the wall-clock limit passed (defaults: build 30 s, run 5 s). The runner called `TerminateJobObject`: the program **and every
process it started** are killed at once; a program that started children cannot dodge the limit. Programs left behind after a normal exit are killed too.
**If a correct program is TimedOut:**
1. Is the PC busy? The limit is wall-clock. `ConcurrencyLimitedExecutor` keeps at most one run per core and does not time the wait (D-036),
   but anything else on the PC still slows a run. JVM and .NET start-up are the slowest (slowest under load).
2. Did something bypass the limiter? Two `ConcurrencyLimitedExecutor` instances (or none) mean no limit: register **one** shared instance.
3. Is the machine healthy? The timeout timer needs a working .NET thread pool; a starved pool delays the kill.
4. Use `tools/stress-test` to reproduce (never run `dotnet test` at the same time: the timing tests fail under load).
**A compile TimedOut** is `TimedOut` too (30 s). A first Java or C# compile after a restart is the slowest.

## 4. Other outcomes you may meet
| You see | Meaning | Check |
|---|---|---|
| `CompileError` | The build exited non-zero (or Python's `compile()` check failed, or build output passed the output cap). `CompileOutput` holds the compiler text, line endings as LF | Compile the same file yourself |
| `RuntimeError`, exit code ≠ 0 | The program crashed or returned non-zero. A C/C++ `abort()` exits with 3 (helper compiled into every build); a C# stack overflow prints "Stack overflow." | `StdErr`, `ExitCode` |
| `RuntimeError` "needs more memory than its limit allows" | Windows refused to start a C/C++ `main.exe` whose static data is bigger than the memory cap (error 1455, E16) | The program's static arrays |
| `OutputLimitExceeded` | stdout + stderr together passed 1 MiB; the run was killed | Endless printing |
| `Cancelled` | The caller's token was cancelled, in the queue, in the build or in the run | The caller |
| `InternalError` "Could not start the program: …" | Windows could not start a tool of ours (file gone, antivirus holding a fresh exe) | The message; retry once. Never counted against the student |
| `InternalError` "Unexpected failure while running …" | An exception inside the engine. This is a bug: the full text is in `InternalMessage` | Log; add a test that reproduces it |

## 5. Run folders and leftovers
Each run uses a random folder under `<data folder>\runs`, deleted at the end (with retry; never throws). Folders older than 10 minutes are swept at app
start-up. A folder that stays means a process still holds a file; the Job Object normally prevents that. Stack-overflow / abort crashes once caused a locked
`main.exe` through Windows Error Reporting; if it comes back, look in `%LOCALAPPDATA%\Microsoft\Windows\WER\ReportArchive` for a new entry (E9).

## 6. A run seems to hang
The 2 s bounded drain (E17) ends a run whose pipe was copied out of the job. `UntrustedProcessRunner.DrainCutoffs` counts how many runs needed it; `Fallbacks`
counts runs that used anonymous pipes on dedicated threads. If a run still never ends, take a process dump of Ad Astra and look for a thread waiting on a pipe read in
the fallback transport (the one known case: a blocking read thread may stay behind; its output counts as empty).

## 7. Tests for the engine
`dotnet test --solution AdAstra.slnx` (382 tests at the Phase 3 close; the language matrices need gcc, g++, a JDK, Python and the .NET SDK on the PC).
Fast subset: `--filter-trait "Category=Fast"`. Timing tests (`UntrustedProcessRunnerLoadTests`, the tree-kill tests) can fail on a slow or busy PC: look at start-up time first.

## 8. The database will not open, or a migration failed (Phase 4)
Written at the Phase 4 close (P04-CLOSE-04). The same start-up path (`DatabaseInitializer.Initialize`) runs at every start, after a restore, and in `--visual-test` mode.

**What you see:** the error page "Ad Astra could not open its database (<full file path>)" with a *what / why / fix* text. The technical exception is in the newest file of `%LOCALAPPDATA%\AdAstra\logs` ("Database initialisation failed for ...").

| The page says (why) | What it means | What to do |
|---|---|---|
| "not a valid Ad Astra database ... damaged" | SQLite code 26 or 11: the file is not a database or is corrupt. | Do not delete it. Restore the newest file from `<data folder>\backups` (copy it over `adastra.db` with the app closed; the Backup page cannot be reached while the database does not open), or move the file aside so a new empty one is made. |
| "folder ... cannot be created or written to" / "Windows would not let Ad Astra open the file" / "read-only" / "disk is full" | A file or permission problem, not a data problem. | Fix the folder, permissions, read-only flag or free space, then start again. Nothing in the database changed. |
| "Another program or another copy ... is using the database" | Locked or busy. | Close the other copy (tray, Task Manager) and start again. |
| "An unexpected problem happened (<exception name>)" | Anything else, **including a migration that threw**. | Read the log entry for the real exception. The previous data is still in the file: EF applies each migration as one step and the history table (`__EFMigrationsHistory`) shows which were applied. Do not delete the file. |

**Checks you can make (read-only, with the app closed):** open `adastra.db` in a SQLite viewer, or run `PRAGMA integrity_check;` (must say `ok`), `PRAGMA foreign_key_check;` (must return no rows) and `SELECT MigrationId FROM __EFMigrationsHistory;`. Compare the last id with the newest file in `src/AdAstra.Infrastructure/Database/Migrations`.

**Restoring a backup:** the Backup page refuses a file that is damaged, is not an Ad Astra database, or was made by a **newer** app ("made by a newer version of Ad Astra than this one"). Update the app first, or pick an older backup. A restore always saves the live data first as `adastra-<stamp>-before-restore.db` in the backup folder; if the restored file then cannot be opened, the message names that safety copy. A daily `-scheduled` backup is made by the app itself (the newest 7 days, 4 weeks and 12 months are kept, `DATABASE.md`).

**Rules for the next migration (so this section stays short):** test it on a database made by the previous migration that already holds rows (`AccountsMigrationTests`), and check the generated script has no `DROP TABLE` or `ef_temp_` copy of a table that holds data.
