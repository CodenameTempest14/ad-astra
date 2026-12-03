using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AdAstra.Execution.Running;

// The Windows functions the runner calls directly (P/Invoke), and nothing else. Sources (P03-OPEN-04, read 2026-12-02):
// Microsoft Learn "Job Objects", AssignProcessToJobObject, JOBOBJECT_BASIC/EXTENDED_LIMIT_INFORMATION, "Nested Jobs",
// CreateProcessW, InitializeProcThreadAttributeList, UpdateProcThreadAttribute. Constant values are from the Windows SDK
// headers (winnt.h, winbase.h, processthreadsapi.h); the tests catch a wrong one (the process would start outside the job).
internal static class Win32
{
    // Job limit flags (JOBOBJECT_BASIC_LIMIT_INFORMATION.LimitFlags).
    public const uint JOB_OBJECT_LIMIT_ACTIVE_PROCESS = 0x00000008;
    public const uint JOB_OBJECT_LIMIT_PROCESS_MEMORY = 0x00000100;
    public const uint JOB_OBJECT_LIMIT_JOB_MEMORY = 0x00000200;
    public const uint JOB_OBJECT_LIMIT_DIE_ON_UNHANDLED_EXCEPTION = 0x00000400;
    public const uint JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE = 0x00002000;
    public const int JobObjectExtendedLimitInformation = 9;
    public const int JobObjectBasicUIRestrictions = 4;
    // JOBOBJECT_BASIC_UI_RESTRICTIONS flags (Microsoft Learn, read s30): HANDLES 0x01 (no USER handles of processes outside
    // the job: other programs' windows), READCLIPBOARD 0x02, WRITECLIPBOARD 0x04, SYSTEMPARAMETERS 0x08,
    // DISPLAYSETTINGS 0x10, GLOBALATOMS 0x20, DESKTOP 0x40 (no creating/switching desktops), EXITWINDOWS 0x80. None stops the
    // program from opening a window or message box of its own.
    public const uint JOB_OBJECT_UILIMIT_ALL = 0x000000FF;
    // What CreateProcessW returned (s30, measured) when the new job has UI limits and the runner itself is inside a job that
    // has UI limits too: the jobs cannot nest.
    public const int ERROR_NOT_SUPPORTED = 50;
    // What CreateProcessW returned (s31, measured) for a student's main.exe whose static data (a 1 GiB array) is bigger than
    // the job's memory cap: "The paging file is too small for this operation to complete." The job refuses the image itself.
    public const int ERROR_COMMITMENT_LIMIT = 1455;

    // Process creation.
    public const uint CREATE_NO_WINDOW = 0x08000000;
    public const uint CREATE_UNICODE_ENVIRONMENT = 0x00000400;
    public const uint EXTENDED_STARTUPINFO_PRESENT = 0x00080000;
    public const int STARTF_USESTDHANDLES = 0x00000100;
    public static readonly IntPtr PROC_THREAD_ATTRIBUTE_HANDLE_LIST = 0x00020002;
    public static readonly IntPtr PROC_THREAD_ATTRIBUTE_JOB_LIST = 0x0002000D;   // Windows 10 and later

    [StructLayout(LayoutKind.Sequential)]
    public struct JOBOBJECT_BASIC_LIMIT_INFORMATION
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize;
        public UIntPtr MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct IO_COUNTERS
    {
        public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount;
        public ulong ReadTransferCount, WriteTransferCount, OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
    {
        public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
        public IO_COUNTERS IoInfo;
        public UIntPtr ProcessMemoryLimit;
        public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryUsed;
        public UIntPtr PeakJobMemoryUsed;
    }

    // Strings are IntPtr so the struct stays plain memory; we never set them.
    [StructLayout(LayoutKind.Sequential)]
    public struct STARTUPINFO
    {
        public int cb;
        public IntPtr lpReserved, lpDesktop, lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2;
        public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct STARTUPINFOEX
    {
        public STARTUPINFO StartupInfo;
        public IntPtr lpAttributeList;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PROCESS_INFORMATION
    {
        public IntPtr hProcess, hThread;
        public int dwProcessId, dwThreadId;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, ExactSpelling = true)]
    public static extern SafeJobHandle CreateJobObjectW(IntPtr lpJobAttributes, string? lpName);

    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetInformationJobObject(SafeJobHandle hJob, int infoClass, ref JOBOBJECT_EXTENDED_LIMIT_INFORMATION info, int length);

    // JOBOBJECT_BASIC_UI_RESTRICTIONS is one DWORD.
    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetInformationJobObject(SafeJobHandle hJob, int infoClass, ref uint uiRestrictionsClass, int length);

    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool TerminateJobObject(SafeJobHandle hJob, uint exitCode);

    // lpCommandLine is a char[] because CreateProcessW may write into it (Microsoft Learn: not read-only memory).
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool CreateProcessW(
        string lpApplicationName, [In, Out] char[] lpCommandLine, IntPtr lpProcessAttributes, IntPtr lpThreadAttributes,
        [MarshalAs(UnmanagedType.Bool)] bool bInheritHandles, uint dwCreationFlags, IntPtr lpEnvironment, string lpCurrentDirectory,
        ref STARTUPINFOEX lpStartupInfo, out PROCESS_INFORMATION lpProcessInformation);

    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool InitializeProcThreadAttributeList(IntPtr lpAttributeList, int dwAttributeCount, int dwFlags, ref IntPtr lpSize);

    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool UpdateProcThreadAttribute(
        IntPtr lpAttributeList, uint dwFlags, IntPtr attribute, IntPtr lpValue, IntPtr cbSize, IntPtr lpPreviousValue, IntPtr lpReturnSize);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    public static extern void DeleteProcThreadAttributeList(IntPtr lpAttributeList);

    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetExitCodeProcess(SafeProcessHandle hProcess, out uint exitCode);

    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool CloseHandle(IntPtr handle);

    // Named pipes for the program's stdin/stdout/stderr (s22): our end overlapped, the program's end synchronous.
    // Sources (read 2026-12-02): Microsoft Learn CreateNamedPipeW, CreateFileW, "Named Pipe Type, Read, and Wait Modes",
    // "Synchronous and Overlapped Input and Output". The same layout libuv uses for child-process stdio.
    public const uint PIPE_ACCESS_INBOUND = 0x00000001;
    public const uint PIPE_ACCESS_OUTBOUND = 0x00000002;
    public const uint FILE_FLAG_FIRST_PIPE_INSTANCE = 0x00080000;
    public const uint FILE_FLAG_OVERLAPPED = 0x40000000;
    public const uint PIPE_TYPE_BYTE_READMODE_BYTE_WAIT = 0x00000000;
    public const uint PIPE_REJECT_REMOTE_CLIENTS = 0x00000008;
    public const uint GENERIC_READ = 0x80000000;
    public const uint GENERIC_WRITE = 0x40000000;
    public const uint FILE_READ_ATTRIBUTES = 0x00000080;
    public const uint FILE_WRITE_ATTRIBUTES = 0x00000100;
    public const uint OPEN_EXISTING = 3;
    public static readonly IntPtr INVALID_HANDLE_VALUE = -1;

    [StructLayout(LayoutKind.Sequential)]
    public struct SECURITY_ATTRIBUTES
    {
        public int nLength;
        public IntPtr lpSecurityDescriptor;
        [MarshalAs(UnmanagedType.Bool)] public bool bInheritHandle;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, ExactSpelling = true)]
    public static extern IntPtr CreateNamedPipeW(
        string lpName, uint dwOpenMode, uint dwPipeMode, uint nMaxInstances, uint nOutBufferSize, uint nInBufferSize,
        uint nDefaultTimeOut, IntPtr lpSecurityAttributes);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, ExactSpelling = true)]
    public static extern IntPtr CreateFileW(
        string lpFileName, uint dwDesiredAccess, uint dwShareMode, ref SECURITY_ATTRIBUTES lpSecurityAttributes,
        uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);
}

/// <summary>Owns a Job Object handle; closing it is what triggers KILL_ON_JOB_CLOSE.</summary>
internal sealed class SafeJobHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    public SafeJobHandle() : base(ownsHandle: true) { }
    protected override bool ReleaseHandle() => Win32.CloseHandle(handle);
}
