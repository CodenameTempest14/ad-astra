using System.ComponentModel;
using System.Runtime.InteropServices;

namespace AdAstra.Execution.Running;

/// <summary>
/// One Windows Job Object per run (P03-04). The program is created inside it, and every program it starts joins it
/// automatically and cannot leave (no breakaway flag is set). So "kill the job" kills the whole tree.
/// What a job does NOT do: it does not stop file or network access. See SECURITY.md (P03-15).
/// </summary>
internal sealed class JobObject : IDisposable
{
    private readonly SafeJobHandle _handle;

    private JobObject(SafeJobHandle handle) => _handle = handle;

    public SafeJobHandle Handle => _handle;

    /// <param name="maxMemoryBytes">Commit cap per process and for the whole job (the same number), or null for none.</param>
    /// <param name="maxProcesses">Processes alive at once in the job; Windows refuses to start one more.</param>
    /// <param name="uiLimits">Set the UI restrictions (s30). False only for the runner's nesting fallback.</param>
    public static JobObject Create(long? maxMemoryBytes, int maxProcesses, bool uiLimits)
    {
        var handle = Win32.CreateJobObjectW(IntPtr.Zero, null);
        if (handle.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateJobObject failed");

        var info = new Win32.JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
        // KILL_ON_JOB_CLOSE: when our handle closes (normal end, exception, even Ad Astra crashing) Windows kills every
        //   process still in the job. This is the safety net under the explicit TerminateJobObject calls.
        // DIE_ON_UNHANDLED_EXCEPTION: a crashing program ends at once instead of showing the Windows "stopped working"
        //   dialog, which on a lab PC would sit there until the timeout.
        // ACTIVE_PROCESS (s30, D-034): a "fork bomb" stops at maxProcesses instead of filling the PC until the timeout.
        info.BasicLimitInformation.LimitFlags = Win32.JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE | Win32.JOB_OBJECT_LIMIT_DIE_ON_UNHANDLED_EXCEPTION
                                                | Win32.JOB_OBJECT_LIMIT_ACTIVE_PROCESS;
        info.BasicLimitInformation.ActiveProcessLimit = (uint)maxProcesses;
        if (maxMemoryBytes is { } max)
        {
            // PROCESS_MEMORY caps each process; JOB_MEMORY (s30) caps their sum, so ten processes cannot use ten times the cap.
            info.BasicLimitInformation.LimitFlags |= Win32.JOB_OBJECT_LIMIT_PROCESS_MEMORY | Win32.JOB_OBJECT_LIMIT_JOB_MEMORY;
            info.ProcessMemoryLimit = (UIntPtr)(ulong)max;
            info.JobMemoryLimit = (UIntPtr)(ulong)max;
        }

        if (!Win32.SetInformationJobObject(handle, Win32.JobObjectExtendedLimitInformation, ref info, Marshal.SizeOf<Win32.JOBOBJECT_EXTENDED_LIMIT_INFORMATION>()))
        {
            var error = Marshal.GetLastWin32Error();
            handle.Dispose();
            throw new Win32Exception(error, "SetInformationJobObject failed");
        }

        // UI limits (s30, D-034): no clipboard, no other programs' windows, no system/display settings, no log-off.
        var ui = Win32.JOB_OBJECT_UILIMIT_ALL;
        if (uiLimits && !Win32.SetInformationJobObject(handle, Win32.JobObjectBasicUIRestrictions, ref ui, sizeof(uint)))
        {
            var error = Marshal.GetLastWin32Error();
            handle.Dispose();
            throw new Win32Exception(error, "SetInformationJobObject (UI limits) failed");
        }
        return new JobObject(handle);
    }

    /// <summary>Kills every process in the job now. Safe to call when they have all ended already.</summary>
    public void KillAll() => Win32.TerminateJobObject(_handle, exitCode: 1);
    // The return value is ignored on purpose: the only failure that matters (processes surviving) is still covered by
    // KILL_ON_JOB_CLOSE when the handle is disposed.

    public void Dispose() => _handle.Dispose();
}
