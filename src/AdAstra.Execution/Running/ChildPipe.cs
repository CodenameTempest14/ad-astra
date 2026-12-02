using System.ComponentModel;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AdAstra.Execution.Running;

/// <summary>How the runner moves bytes to and from the program (s22, owner decision: (b) with (a) as the fallback).</summary>
internal enum PipeTransport
{
    /// <summary>(b) Named pipes whose <b>our</b> end is overlapped: Windows completes reads and writes through the I/O
    /// completion port, so no thread waits while the program is silent. The normal path.</summary>
    Overlapped,
    /// <summary>(a) Anonymous pipes read and written on threads of their own (long-running, outside the thread pool), so a
    /// silent program still cannot starve the pool. Used when the named pipes cannot be created.</summary>
    DedicatedThreads,
}

/// <summary>
/// One of the program's three standard streams: our end (a <see cref="Stream"/>) and the program's end (an inheritable
/// handle that goes into CreateProcessW). Why not <see cref="AnonymousPipeServerStream"/> alone: it has no real
/// asynchronous I/O, so every awaited read holds a thread-pool thread until data arrives. With 64 silent programs that
/// starved the pool (s21 defect; s22 probe: 112 reads queued behind 20 threads).
/// </summary>
internal sealed class ChildPipe : IDisposable
{
    private const uint BufferBytes = 64 * 1024;

    private ChildPipe(Stream ours, SafePipeHandle theirs, Action? disposeTheirs = null)
    {
        Ours = ours;
        Theirs = theirs;
        _disposeTheirs = disposeTheirs ?? theirs.Dispose;
    }

    private readonly Action _disposeTheirs;

    /// <summary>Our end. With <see cref="PipeTransport.Overlapped"/> its async reads/writes hold no thread.</summary>
    public Stream Ours { get; }

    /// <summary>The program's end: synchronous (C runtimes expect that) and inheritable.</summary>
    public SafePipeHandle Theirs { get; }

    /// <summary>Closes our copy of the program's end, once the program has it. Until then, a stdout reader never sees "end".</summary>
    public void ReleaseTheirs() => _disposeTheirs();

    public void Dispose()
    {
        ReleaseTheirs();
        Ours.Dispose();
    }

    /// <param name="programReads">true for stdin (we write, the program reads); false for stdout/stderr.</param>
    public static ChildPipe Create(bool programReads, PipeTransport transport) => transport switch
    {
        PipeTransport.Overlapped => CreateOverlapped(programReads),
        _ => CreateAnonymous(programReads),
    };

    private static ChildPipe CreateAnonymous(bool programReads)
    {
        var server = new AnonymousPipeServerStream(programReads ? PipeDirection.Out : PipeDirection.In, HandleInheritability.Inheritable);
        return new ChildPipe(server, server.ClientSafePipeHandle, server.DisposeLocalCopyOfClientHandle);
    }

    /// <summary>
    /// Our end: a named pipe with exactly one instance (FIRST_PIPE_INSTANCE, max 1), a random name, remote clients refused,
    /// not inheritable. The program's end: opened by us straight away, synchronous, inheritable. With one instance, nobody
    /// else can be connected once our own open succeeded; if a stranger got in first, our open fails and we throw.
    /// </summary>
    private static ChildPipe CreateOverlapped(bool programReads)
    {
        var name = $@"\\.\pipe\AdAstra-run-{Environment.ProcessId}-{Guid.NewGuid():N}";
        var ourAccess = programReads ? Win32.PIPE_ACCESS_OUTBOUND : Win32.PIPE_ACCESS_INBOUND;

        var server = Win32.CreateNamedPipeW(name, ourAccess | Win32.FILE_FLAG_OVERLAPPED | Win32.FILE_FLAG_FIRST_PIPE_INSTANCE,
            Win32.PIPE_TYPE_BYTE_READMODE_BYTE_WAIT | Win32.PIPE_REJECT_REMOTE_CLIENTS, 1, BufferBytes, BufferBytes, 0, IntPtr.Zero);
        if (server == Win32.INVALID_HANDLE_VALUE)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateNamedPipeW failed");
        var serverHandle = new SafePipeHandle(server, ownsHandle: true);

        try
        {
            // The program's end. The extra *_ATTRIBUTES right is what libuv asks for too: some runtimes query or set the
            // pipe state on their standard handles.
            var theirAccess = programReads ? Win32.GENERIC_READ | Win32.FILE_WRITE_ATTRIBUTES : Win32.GENERIC_WRITE | Win32.FILE_READ_ATTRIBUTES;
            var inheritable = new Win32.SECURITY_ATTRIBUTES { nLength = Marshal.SizeOf<Win32.SECURITY_ATTRIBUTES>(), bInheritHandle = true };
            var client = Win32.CreateFileW(name, theirAccess, 0, ref inheritable, Win32.OPEN_EXISTING, 0, IntPtr.Zero);
            if (client == Win32.INVALID_HANDLE_VALUE)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "opening the program's end of the pipe failed");
            var clientHandle = new SafePipeHandle(client, ownsHandle: true);

            // isAsync: true binds our handle to the thread pool's I/O completion port (it was opened overlapped).
            var ours = new NamedPipeServerStream(programReads ? PipeDirection.Out : PipeDirection.In, isAsync: true, isConnected: true, serverHandle);
            return new ChildPipe(ours, clientHandle);
        }
        catch
        {
            serverHandle.Dispose();
            throw;
        }
    }
}
