using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace AdAstra.Execution.Running;

// The runner for untrusted code: compilers and student programs (MASTER-PLAN §9, §10; P03-03).
// Named "Untrusted" (owner, s17; was "Sandboxed"): it is the one place untrusted code is started, with limits. It makes NO
// claim that the program is isolated; what is and is not isolated is decided by evidence in SECURITY.md (P03-15).
// Built in slices: P03-03 start/stdin/capture/exit code/duration; P03-04 the timeout, the Job Object tree kill and the
// memory cap; P03-05 the output cap; P03-06 cancellation (same job kill as the timeout, reported as Cancelled).

/// <summary>How a process run ended, from the runner's point of view (the adapter turns this into an <c>ExecutionOutcome</c>).</summary>
public enum ProcessEnd
{
    /// <summary>The program ran and exited by itself; <see cref="ProcessRunResult.ExitCode"/> says how.</summary>
    Exited,
    /// <summary>Windows could not start the program (missing file, bad folder). An application problem, not the student's.</summary>
    CouldNotStart,
    /// <summary>The program was still running at <see cref="ProcessSpec.Timeout"/>; it and every process it started were killed.</summary>
    TimedOut,
    /// <summary>stdout + stderr together went past <see cref="ProcessSpec.MaxOutputBytes"/>; the program and everything it
    /// started were killed. The output kept is the first <see cref="ProcessSpec.MaxOutputBytes"/> bytes.</summary>
    OutputLimitExceeded,
    /// <summary>The caller cancelled (e.g. the student pressed Stop, or the exam ended); the program and everything it
    /// started were killed. A cancel that arrives before the start means nothing was started.</summary>
    Cancelled,
}

/// <summary>What to start, and its limits.</summary>
/// <param name="FileName">Full path of the program. Never searched on PATH: the toolchain service resolves the path.</param>
/// <param name="Arguments">Handed to the program one by one: never a command line typed by anyone, never a shell.</param>
/// <param name="Timeout">Wall-clock limit. Every run has one: a program that never ends must never hang the caller.</param>
/// <param name="MaxMemoryBytes">Committed-memory cap through the Job Object, for each process <b>and</b> for all processes of
/// the run together (s30, D-034); null = no cap. Going over makes the next allocation fail (Windows does not kill the
/// program), so it usually ends with its own out-of-memory error.</param>
/// <param name="MaxOutputBytes">Cap on stdout + stderr together, in bytes as written; null = no cap. Going over kills the run.</param>
/// <param name="MaxProcesses">How many processes of the run may be alive at once, the program itself included (s30,
/// D-034). Windows refuses to start one more. Every run has a limit: a "fork bomb" must never fill the PC.</param>
public sealed record ProcessSpec(
    string FileName,
    IReadOnlyList<string> Arguments,
    string WorkingDirectory,
    string StandardInput,
    TimeSpan Timeout,
    long? MaxMemoryBytes = null,
    int? MaxOutputBytes = null,
    int MaxProcesses = ProcessSpec.DefaultMaxProcesses)
{
    /// <summary>gcc needs about three at once (driver, cc1 or as, collect2 and ld); a student's <c>system("cls")</c> one or two.</summary>
    public const int DefaultMaxProcesses = 10;
}

/// <summary>What happened. <paramref name="ExitCode"/> is null when the program never ran to an exit of its own.
/// <paramref name="StartErrorCode"/> is the Windows error code when Windows refused to start the program (null otherwise).</summary>
public sealed record ProcessRunResult(ProcessEnd End, int? ExitCode, string StdOut, string StdErr, TimeSpan Duration, string? StartError = null, int? StartErrorCode = null)
{
    public static ProcessRunResult NotStarted(string why, int? errorCode = null) => new(ProcessEnd.CouldNotStart, null, "", "", TimeSpan.Zero, why, errorCode);
}

public interface IUntrustedProcessRunner
{
    /// <summary>Runs the program to its end. Never throws for anything the program does, and not for a cancel either:
    /// cancelling <paramref name="ct"/> kills the run and returns <see cref="ProcessEnd.Cancelled"/>.</summary>
    Task<ProcessRunResult> RunAsync(ProcessSpec spec, CancellationToken ct = default);
}

/// <summary>
/// Starts the program with CreateProcessW <b>already inside</b> its own Job Object (PROC_THREAD_ATTRIBUTE_JOB_LIST,
/// Windows 10+). .NET's Process.Start cannot do that: with "start, then assign to the job" there is a moment in which a
/// program could start a child outside the job. Every program the student's program starts joins the job too, so ending
/// the job ends the whole tree.
/// </summary>
public sealed class UntrustedProcessRunner : IUntrustedProcessRunner
{
    // UTF-8 both ways, without a byte-order mark.
    private static readonly Encoding Utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    private readonly PipeTransport _preferred;
    private static long _fallbacks;

    /// <summary>How many runs in this process had to fall back from overlapped pipes (tests check it stays 0).</summary>
    internal static long Fallbacks => Interlocked.Read(ref _fallbacks);

    private static long _drainCutoffs;

    /// <summary>How long the runner waits for the rest of the output once every process in the job has ended (s33).</summary>
    internal static readonly TimeSpan DrainLimit = TimeSpan.FromSeconds(2);

    /// <summary>How many runs had a pipe still open past <see cref="DrainLimit"/> after the job ended: a handle copied out of
    /// the job (s33 review finding 1). For diagnostics (P08 may log it); a normal run never adds to it.</summary>
    public static long DrainCutoffs => Interlocked.Read(ref _drainCutoffs);

    private static long _uiLimitFallbacks;

    /// <summary>How many runs had to start without UI limits because Ad Astra itself is in a job with UI limits (s30).
    /// For diagnostics (P08 may log it); a normal PC stays at 0.</summary>
    public static long UiLimitFallbacks => Interlocked.Read(ref _uiLimitFallbacks);

    public UntrustedProcessRunner() : this(PipeTransport.Overlapped) { }

    /// <summary>Tests force <see cref="PipeTransport.DedicatedThreads"/> to prove the fallback holds under load too.</summary>
    internal UntrustedProcessRunner(PipeTransport preferred) => _preferred = preferred;

    public async Task<ProcessRunResult> RunAsync(ProcessSpec spec, CancellationToken ct = default)
    {
        // Cancelled before we began: start nothing at all.
        if (ct.IsCancellationRequested) return new ProcessRunResult(ProcessEnd.Cancelled, null, "", "", TimeSpan.Zero);

        // A bare name like "gcc.exe" would make Windows search folders, starting with ours; a planted file could run instead.
        if (!Path.IsPathFullyQualified(spec.FileName))
            return ProcessRunResult.NotStarted($"'{spec.FileName}' is not a full path; the runner never searches PATH.");

        var (transport, stdinPipe, stdoutPipe, stderrPipe) = CreatePipes(_preferred);
        using (stdinPipe)
        using (stdoutPipe)
        using (stderrPipe)
        {
            JobObject job;
            SafeProcessHandle process;
            try
            {
                (job, process) = StartInJob(spec, stdinPipe.Theirs, stdoutPipe.Theirs, stderrPipe.Theirs);
            }
            catch (Win32Exception ex)
            {
                return ProcessRunResult.NotStarted(ex.Message, ex.NativeErrorCode);
            }
            finally
            {
                // Our copies of the program's pipe ends must go, or the output pipes never report "end" to our readers.
                stdinPipe.ReleaseTheirs();
                stdoutPipe.ReleaseTheirs();
                stderrPipe.ReleaseTheirs();
            }

            using (job)   // disposing the job is the safety net: KILL_ON_JOB_CLOSE ends anything still alive, even on an exception
            using (process)
            {
                var clock = Stopwatch.StartNew();   // real elapsed time, not the app clock (visual-test mode freezes that one)
                // All three pipes at once. One after another can deadlock: the program blocks writing a full stdout pipe
                // while we block writing its stdin (pipe buffers are only a few KiB).
                var budget = new OutputBudget(spec.MaxOutputBytes, job);
                var stdout = ReadAll(stdoutPipe.Ours, budget, transport);
                var stderr = ReadAll(stderrPipe.Ours, budget, transport);
                var stdin = WriteInput(stdinPipe.Ours, spec.StandardInput, transport);
                var exited = WaitForExitAsync(process);

                // Wait for whichever comes first: the program's own end, the timeout, or the caller's cancel.
                var timedOut = false;
                var cancelled = false;
                try { await exited.WaitAsync(spec.Timeout, ct); }
                catch (TimeoutException) { timedOut = true; }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { cancelled = true; }

                // The run is over either way. On a timeout or a cancel this kills the program and everything it started;
                // after a normal exit it kills only what the program left running (such a leftover also holds our output
                // pipes open, so without this the reads below would wait for it).
                job.KillAll();
                await exited;
                clock.Stop();

                // Every process in the job is dead now, so the pipes normally report "end" at once. A program can, however, copy
                // a pipe handle into a process OUTSIDE the job (same Windows user: DuplicateHandle is allowed); that copy keeps
                // the pipe open for as long as the other process wants. So the wait for the rest of the output is limited: past
                // DrainLimit we close our ends, keep what was read and finish the run (s33 review finding 1, SECURITY.md E17).
                var pipes = Task.WhenAll(stdin, stdout, stderr);
                if (await Task.WhenAny(pipes, Task.Delay(DrainLimit)) != pipes)
                {
                    Interlocked.Increment(ref _drainCutoffs);
                    ClosePipe(stdinPipe.Ours);
                    ClosePipe(stdoutPipe.Ours);
                    ClosePipe(stderrPipe.Ours);
                    // Overlapped reads end as soon as the handle closes. A blocking read on a fallback thread may not; that
                    // thread is left behind (it is not a pool thread) and its output counts as empty.
                    await Task.WhenAny(pipes, Task.Delay(DrainLimit));
                }
                var output = stdout.IsCompletedSuccessfully ? stdout.Result : "";
                var errors = stderr.IsCompletedSuccessfully ? stderr.Result : "";
                // The cap kills the job the moment it is crossed, so the process "exits" before the timeout: check it first.
                if (budget.Exceeded) return new ProcessRunResult(ProcessEnd.OutputLimitExceeded, null, output, errors, clock.Elapsed);
                if (cancelled) return new ProcessRunResult(ProcessEnd.Cancelled, null, output, errors, clock.Elapsed);
                if (timedOut) return new ProcessRunResult(ProcessEnd.TimedOut, null, output, errors, clock.Elapsed);

                if (!Win32.GetExitCodeProcess(process, out var code))
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "GetExitCodeProcess failed");
                return new ProcessRunResult(ProcessEnd.Exited, unchecked((int)code), output, errors, clock.Elapsed);
            }
        }
    }

    /// <summary>
    /// Makes the run's job and starts the program inside it. The job has UI limits (s30, D-034). If Ad Astra itself runs
    /// inside a job that has UI limits too, Windows cannot nest the two and CreateProcessW fails with ERROR_NOT_SUPPORTED
    /// (measured s30; Microsoft Learn "Nested Jobs": jobs nest if "neither job sets UI limits", though a parent job WITHOUT
    /// them nested fine here). Then the run starts once more in a job without UI limits, so a program never fails to start
    /// because of them (SECURITY.md E15). Every other limit stays.
    /// </summary>
    private static (JobObject, SafeProcessHandle) StartInJob(ProcessSpec spec, SafePipeHandle stdin, SafePipeHandle stdout, SafePipeHandle stderr)
    {
        var job = JobObject.Create(spec.MaxMemoryBytes, spec.MaxProcesses, uiLimits: true);
        try
        {
            return (job, Launch(spec, job, stdin, stdout, stderr));
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == Win32.ERROR_NOT_SUPPORTED)
        {
            job.Dispose();
            Interlocked.Increment(ref _uiLimitFallbacks);
        }
        catch
        {
            job.Dispose();
            throw;
        }

        var plain = JobObject.Create(spec.MaxMemoryBytes, spec.MaxProcesses, uiLimits: false);
        try
        {
            return (plain, Launch(spec, plain, stdin, stdout, stderr));
        }
        catch
        {
            plain.Dispose();
            throw;
        }
    }

    /// <summary>
    /// CreateProcessW with two attributes: the job list (born inside the job) and the handle list (the program inherits
    /// only its three pipe ends, none of Ad Astra's other handles). No shell, no PATH search, no window.
    /// </summary>
    private static SafeProcessHandle Launch(ProcessSpec spec, JobObject job, SafePipeHandle stdin, SafePipeHandle stdout, SafePipeHandle stderr)
    {
        var commandLine = (CommandLine.Build(spec.FileName, spec.Arguments) + '\0').ToCharArray();

        IntPtr size = 0;
        Win32.InitializeProcThreadAttributeList(IntPtr.Zero, 2, 0, ref size);   // first call only asks for the size
        var attributes = Marshal.AllocHGlobal(size);
        var handleList = Marshal.AllocHGlobal(3 * IntPtr.Size);
        var jobList = Marshal.AllocHGlobal(IntPtr.Size);
        // Our own minimal environment, never Ad Astra's (D-034, SECURITY.md E13).
        var environment = Marshal.StringToHGlobalUni(RunEnvironment.Block(RunEnvironment.For(spec.FileName, spec.WorkingDirectory)));
        var attributesReady = false;
        try
        {
            if (!Win32.InitializeProcThreadAttributeList(attributes, 2, 0, ref size))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "InitializeProcThreadAttributeList failed");
            attributesReady = true;

            Marshal.WriteIntPtr(handleList, 0 * IntPtr.Size, stdin.DangerousGetHandle());
            Marshal.WriteIntPtr(handleList, 1 * IntPtr.Size, stdout.DangerousGetHandle());
            Marshal.WriteIntPtr(handleList, 2 * IntPtr.Size, stderr.DangerousGetHandle());
            Marshal.WriteIntPtr(jobList, job.Handle.DangerousGetHandle());

            if (!Win32.UpdateProcThreadAttribute(attributes, 0, Win32.PROC_THREAD_ATTRIBUTE_HANDLE_LIST, handleList, 3 * IntPtr.Size, IntPtr.Zero, IntPtr.Zero))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "UpdateProcThreadAttribute (handle list) failed");
            if (!Win32.UpdateProcThreadAttribute(attributes, 0, Win32.PROC_THREAD_ATTRIBUTE_JOB_LIST, jobList, IntPtr.Size, IntPtr.Zero, IntPtr.Zero))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "UpdateProcThreadAttribute (job list) failed");

            var startup = new Win32.STARTUPINFOEX();
            startup.StartupInfo.cb = Marshal.SizeOf<Win32.STARTUPINFOEX>();
            startup.StartupInfo.dwFlags = Win32.STARTF_USESTDHANDLES;
            startup.StartupInfo.hStdInput = stdin.DangerousGetHandle();
            startup.StartupInfo.hStdOutput = stdout.DangerousGetHandle();
            startup.StartupInfo.hStdError = stderr.DangerousGetHandle();
            startup.lpAttributeList = attributes;

            // bInheritHandles must be true for the handle list to apply; the list then limits inheritance to those three.
            if (!Win32.CreateProcessW(spec.FileName, commandLine, IntPtr.Zero, IntPtr.Zero, true,
                    Win32.CREATE_NO_WINDOW | Win32.EXTENDED_STARTUPINFO_PRESENT | Win32.CREATE_UNICODE_ENVIRONMENT, environment, spec.WorkingDirectory,
                    ref startup, out var info))
                throw new Win32Exception(Marshal.GetLastWin32Error());

            Win32.CloseHandle(info.hThread);   // we never need the main thread's handle
            return new SafeProcessHandle(info.hProcess, ownsHandle: true);
        }
        finally
        {
            if (attributesReady) Win32.DeleteProcThreadAttributeList(attributes);
            Marshal.FreeHGlobal(attributes);
            Marshal.FreeHGlobal(handleList);
            Marshal.FreeHGlobal(jobList);
            Marshal.FreeHGlobal(environment);
            GC.KeepAlive(stdin);
            GC.KeepAlive(stdout);
            GC.KeepAlive(stderr);
            GC.KeepAlive(job);
        }
    }

    /// <summary>Completes when the process ends, without tying up a thread while it runs.</summary>
    private static Task WaitForExitAsync(SafeProcessHandle process)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var waitHandle = new ProcessWaitHandle(process);
        var registration = ThreadPool.RegisterWaitForSingleObject(waitHandle, (_, _) => done.TrySetResult(), null, -1, executeOnlyOnce: true);
        return done.Task.ContinueWith(_ =>
        {
            registration.Unregister(null);
            waitHandle.Dispose();
        }, TaskScheduler.Default);
    }

    /// <summary>Lets the thread pool wait on a process handle. Does not own the handle (the SafeProcessHandle does).</summary>
    private sealed class ProcessWaitHandle : WaitHandle
    {
        public ProcessWaitHandle(SafeProcessHandle process) =>
            SafeWaitHandle = new SafeWaitHandle(process.DangerousGetHandle(), ownsHandle: false);
    }

    /// <summary>
    /// The three pipes, overlapped if possible. Any failure (named pipes unavailable, or a stranger opened one of ours
    /// first) falls back to anonymous pipes on dedicated threads for this run: never a reason not to run the program.
    /// </summary>
    private static (PipeTransport, ChildPipe StdIn, ChildPipe StdOut, ChildPipe StdErr) CreatePipes(PipeTransport preferred)
    {
        if (preferred == PipeTransport.Overlapped)
        {
            var made = new List<ChildPipe>(3);
            try
            {
                made.Add(ChildPipe.Create(programReads: true, PipeTransport.Overlapped));
                made.Add(ChildPipe.Create(programReads: false, PipeTransport.Overlapped));
                made.Add(ChildPipe.Create(programReads: false, PipeTransport.Overlapped));
                return (PipeTransport.Overlapped, made[0], made[1], made[2]);
            }
            catch (Exception ex) when (ex is Win32Exception or IOException)
            {
                foreach (var pipe in made) pipe.Dispose();
                Interlocked.Increment(ref _fallbacks);
            }
        }
        return (PipeTransport.DedicatedThreads,
            ChildPipe.Create(programReads: true, PipeTransport.DedicatedThreads),
            ChildPipe.Create(programReads: false, PipeTransport.DedicatedThreads),
            ChildPipe.Create(programReads: false, PipeTransport.DedicatedThreads));
    }

    /// <summary>Runs blocking pipe work on a thread of its own (LongRunning = a new thread, not a pool thread).</summary>
    private static Task<T> OnOwnThread<T>(Func<T> work) =>
        Task.Factory.StartNew(work, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    /// <summary>Writes the input, then closes the pipe so a program reading "until end of input" finishes.</summary>
    private static Task WriteInput(Stream pipe, string input, PipeTransport transport)
    {
        if (input.Length == 0) { ClosePipe(pipe); return Task.CompletedTask; }   // nothing to send: no thread, no I/O
        return transport == PipeTransport.Overlapped ? WriteInputAsync(pipe, input) : OnOwnThread(() => WriteInputBlocking(pipe, input));
    }

    private static async Task WriteInputAsync(Stream pipe, string input)
    {
        try
        {
            await pipe.WriteAsync(Utf8.GetBytes(input));
            await pipe.FlushAsync();
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException) { /* the program exited without reading all of it, or our end was closed after DrainLimit: normal, not an error */ }
        finally { ClosePipe(pipe); }
    }

    private static bool WriteInputBlocking(Stream pipe, string input)
    {
        try
        {
            pipe.Write(Utf8.GetBytes(input));
            pipe.Flush();
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException) { /* same as above */ }
        finally { ClosePipe(pipe); }
        return true;
    }

    private static void ClosePipe(Stream pipe)
    {
        try { pipe.Dispose(); } catch (IOException) { /* pipe already closed by the other end */ }
    }

    /// <summary>
    /// Reads a pipe to its end, keeping only what the shared budget allows. Bytes, not characters: the cap is about what the
    /// program wrote. Text is decoded once at the end (a multi-byte character cut by the cap becomes U+FFFD).
    /// </summary>
    private static Task<string> ReadAll(Stream pipe, OutputBudget budget, PipeTransport transport) =>
        transport == PipeTransport.Overlapped ? ReadAllAsync(pipe, budget) : OnOwnThread(() => ReadAllBlocking(pipe, budget));

    private static async Task<string> ReadAllAsync(Stream pipe, OutputBudget budget)
    {
        var kept = new MemoryStream();
        var buffer = new byte[8192];
        int read;
        try
        {
            while ((read = await pipe.ReadAsync(buffer)) > 0)
                kept.Write(buffer, 0, budget.Take(read));   // past the cap we keep reading (and dropping) until the killed program's pipe closes
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException)
        {
            // Our end was closed after DrainLimit (see RunAsync): keep what was read.
        }
        return Decode(kept);
    }

    private static string ReadAllBlocking(Stream pipe, OutputBudget budget)
    {
        var kept = new MemoryStream();
        var buffer = new byte[8192];
        int read;
        try
        {
            while ((read = pipe.Read(buffer)) > 0)
                kept.Write(buffer, 0, budget.Take(read));
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException)
        {
            // Our end was closed after DrainLimit (see RunAsync): keep what was read.
        }
        return Decode(kept);
    }

    private static string Decode(MemoryStream kept)
    {
        kept.Position = 0;
        using var reader = new StreamReader(kept, Utf8);   // also drops a UTF-8 byte-order mark, as the P03-03 reader did
        return reader.ReadToEnd();
    }

    /// <summary>One byte budget shared by stdout and stderr (each read on its own thread, hence Interlocked).</summary>
    private sealed class OutputBudget(int? max, JobObject job)
    {
        private long _used;
        private int _exceeded;

        public bool Exceeded => Volatile.Read(ref _exceeded) == 1;

        /// <summary>Counts <paramref name="count"/> new bytes; returns how many of them may be kept. Kills the run on the first byte over.</summary>
        public int Take(int count)
        {
            if (max is not { } limit) return count;
            var after = Interlocked.Add(ref _used, count);
            var before = after - count;
            if (after <= limit) return count;
            if (Interlocked.Exchange(ref _exceeded, 1) == 0) job.KillAll();
            return (int)Math.Clamp(limit - before, 0, count);
        }
    }
}
