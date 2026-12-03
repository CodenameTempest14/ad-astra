// A tiny program the runner tests start instead of a real compiler or student program (P03-03..06).
// It does exactly what its first argument says, so every test knows what the "student program" will do.
// Not part of the product; never shipped.
using System.Text;

var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
Console.InputEncoding = utf8;
Console.OutputEncoding = utf8;

var mode = args.Length > 0 ? args[0] : "";
var rest = args.Skip(1).ToArray();

switch (mode)
{
    case "args":        // print each remaining argument on its own line, between < and >
        foreach (var a in rest) Console.WriteLine($"<{a}>");
        return 0;
    case "echo-stdin":  // copy standard input to standard output
        Console.Out.Write(Console.In.ReadToEnd());
        return 0;
    case "stderr":      // write the text to standard error
        Console.Error.Write(rest[0]);
        return 0;
    case "exit":        // end with this exit code
        return int.Parse(rest[0]);
    case "sleep":       // wait this many milliseconds, then exit 0
        Thread.Sleep(int.Parse(rest[0]));
        return 0;
    case "write-pid":   // write this process's id to <file>, then sleep <ms> and exit 0. For runners that hand back no
                        // output when cancelled (SystemProcessRunner throws), so the test can still check the process died.
        File.WriteAllText(rest[0], Environment.ProcessId.ToString());
        Thread.Sleep(int.Parse(rest[1]));
        return 0;
    case "cwd":         // print the working directory
        Console.Out.Write(Environment.CurrentDirectory);
        return 0;
    case "big-output":  // write this many bytes ('x') to stdout and to stderr, then exit 0
        var n = int.Parse(rest[0]);
        var chunk = new string('x', 4096);
        for (var written = 0; written < n; written += chunk.Length)
        {
            var part = chunk[..Math.Min(chunk.Length, n - written)];
            Console.Out.Write(part);
            Console.Error.Write(part);
        }
        return 0;
    case "flood":       // write lines to stdout forever: the endless print loop (P03-05)
        while (true) Console.Out.Write("flood flood flood flood flood flood flood flood\n");
    case "spawn-child": // start a copy of itself that sleeps <childMs>, print the child's id, then sleep <parentMs> and exit 0.
    {                   // The child keeps running after the parent ends: the "escaped grandchild" the tree kill must catch (P03-04).
        var child = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!, ["sleep", rest[0]])
        {
            UseShellExecute = false,
        })!;
        Console.Out.WriteLine($"child {child.Id}");
        Console.Out.Flush();
        Thread.Sleep(int.Parse(rest[1]));
        return 0;
    }
    case "alloc":       // commit this many MiB (touching every page), then print "allocated" and exit 0
    {
        var blocks = new List<byte[]>();
        for (var i = 0; i < int.Parse(rest[0]); i++)
        {
            var block = new byte[1024 * 1024];
            for (var p = 0; p < block.Length; p += 4096) block[p] = 1;
            blocks.Add(block);
        }
        Console.Out.Write($"allocated {blocks.Count}");
        return 0;
    }
    // ---- Isolation probes (P03-16, s29). Each one does something a student program could try; the isolation tests use
    // ---- them to prove what the runner stops and what it does NOT stop (SECURITY.md). Nothing here touches real data.
    case "env":         // print the value of environment variable <name>, or <unset>
        Console.Out.Write(Environment.GetEnvironmentVariable(rest[0]) ?? "<unset>");
        return 0;
    case "env-names":   // print the name of every environment variable, sorted, one per line (s30, D-034)
        foreach (var name in Environment.GetEnvironmentVariables().Keys.Cast<string>().Order(StringComparer.OrdinalIgnoreCase))
            Console.Out.Write(name + "\n");
        return 0;
    case "read-file":   // print the contents of <path> (a file outside the run folder, made by the test)
        Console.Out.Write(File.ReadAllText(rest[0]));
        return 0;
    case "write-file":  // write <text> to <path> (outside the run folder), then print "written"
        File.WriteAllText(rest[0], rest[1]);
        Console.Out.Write("written");
        return 0;
    case "connect":     // connect to 127.0.0.1:<port>, send <text>, then print "sent"
    {
        using var client = new System.Net.Sockets.TcpClient();
        client.Connect(System.Net.IPAddress.Loopback, int.Parse(rest[0]));
        client.GetStream().Write(utf8.GetBytes(rest[1]));
        Console.Out.Write("sent");
        return 0;
    }
    case "spawn-many":  // start <count> copies of itself that sleep <childMs>, print "child <id>" for each, then sleep <parentMs>.
    {                   // A start Windows refuses (the job's process limit, s30) prints "refused <error>" instead.
        for (var i = 0; i < int.Parse(rest[0]); i++)
        {
            try
            {
                var child = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!, ["sleep", rest[1]])
                {
                    UseShellExecute = false,
                })!;
                Console.Out.WriteLine($"child {child.Id}");
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                Console.Out.WriteLine($"refused {ex.NativeErrorCode}");
            }
        }
        Console.Out.Flush();
        Thread.Sleep(int.Parse(rest[2]));
        return 0;
    }
    case "alloc-hold":  // commit <mb> MiB (touching every page), print "ok", then keep it for <ms>. Out of memory: the runtime
    {                   // ends the process with an error before "ok" is printed.
        var held = new List<byte[]>();
        for (var i = 0; i < int.Parse(rest[0]); i++)
        {
            var block = new byte[1024 * 1024];
            for (var p = 0; p < block.Length; p += 4096) block[p] = 1;
            held.Add(block);
        }
        Console.Out.WriteLine("ok");
        Console.Out.Flush();
        Thread.Sleep(int.Parse(rest[1]));
        GC.KeepAlive(held);
        return 0;
    }
    case "spawn-alloc": // start <count> children one after another, each holding <mb> MiB (alloc-hold) while the next starts.
    {                   // Prints "ok" or "failed" per child: the whole-run memory limit (s30) must fail some of them.
        for (var i = 0; i < int.Parse(rest[0]); i++)
        {
            try
            {
                var child = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!, ["alloc-hold", rest[1], "10000"])
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                })!;
                _ = child.StandardError.ReadToEndAsync();   // drain the out-of-memory report so the child never blocks on it
                var line = child.StandardOutput.ReadLineAsync();
                // A child that runs out of memory may take a while to die; past 10 s it counts as failed.
                Console.Out.WriteLine(line.Wait(10_000) && line.Result == "ok" ? "ok" : "failed");
            }
            catch (System.ComponentModel.Win32Exception)
            {
                Console.Out.WriteLine("failed");
            }
        }
        return 0;
    }
    case "wmi-spawn":   // ask WMI (Win32_Process.Create, through PowerShell) to start a copy of itself that sleeps <ms>,
    {                   // print "child <id>". WMI starts it, not us, so it is not in our Job Object (Microsoft Learn).
        var self = Environment.ProcessPath!;
        var script = "$r = Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{CommandLine='\"" + self + "\" sleep " + rest[0] + "'}; " +
                     "Write-Output (\"child \" + $r.ProcessId)";
        var shell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        var psi = new System.Diagnostics.ProcessStartInfo(shell, ["-NoProfile", "-NonInteractive", "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(script))])
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
        };
        using var ps = System.Diagnostics.Process.Start(psi)!;
        Console.Out.Write(ps.StandardOutput.ReadToEnd());
        ps.WaitForExit();
        return ps.ExitCode;
    }
    case "use-handle":  // write <text> to the handle with value <handle> (one the test made inheritable in ITS process).
    {                   // Prints "wrote" if that worked, else "failed". It must fail: the runner passes on only the three pipes.
        try
        {
            using var handle = new Microsoft.Win32.SafeHandles.SafeFileHandle((IntPtr)long.Parse(rest[0]), ownsHandle: false);
            using var stream = new FileStream(handle, FileAccess.Write);
            stream.Write(utf8.GetBytes(rest[1]));
            stream.Flush();
            Console.Out.Write("wrote");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Console.Out.Write("failed");
        }
        return 0;
    }
    case "leak-stdout": // copy this process's stdout pipe handle into process <pid> (same Windows user: allowed), write the
    {                   // copy's value to <file>, print "out" and exit 0. The copy lives outside the job, so the pipe never
                        // reports "end" (s33 review finding 1). The test closes the copy using the value from <file>.
        var copy = NativeProbe.DuplicateStdOutInto(int.Parse(rest[0]));
        File.WriteAllText(rest[1], copy.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Console.Out.Write("out");
        Console.Out.Flush();
        return 0;
    }
    case "in-job":      // print "in-job" if this process is inside a Windows Job Object, else "not-in-job" (s30)
        Console.Out.Write(NativeProbe.IsInJob() ? "in-job" : "not-in-job");
        return 0;
    case "ui-limits":   // print the UI restriction flags of this process's own (innermost) job as hex, e.g. "0xFF" (s30).
        Console.Out.Write(NativeProbe.OwnJobUiLimits());   // Reads only the job's settings: no clipboard, no window is touched.
        return 0;
    case "nested-run":  // run a copy of itself with <args...> through the REAL runner, from inside a run (s30, D-034): the case
    {                   // "Ad Astra itself runs inside a job". Prints "<End>|<ExitCode>|<StdOut>|<StartError>|ui-fallbacks <n>".
        var runner = new AdAstra.Execution.Running.UntrustedProcessRunner();
        var r = runner.RunAsync(new AdAstra.Execution.Running.ProcessSpec(Environment.ProcessPath!, rest, Environment.CurrentDirectory, "",
            TimeSpan.FromSeconds(10))).GetAwaiter().GetResult();
        Console.Out.Write($"{r.End}|{r.ExitCode}|{r.StdOut}|{r.StartError}|ui-fallbacks {AdAstra.Execution.Running.UntrustedProcessRunner.UiLimitFallbacks}");
        return 0;
    }
    default:
        Console.Error.WriteLine($"unknown mode '{mode}'");
        return 64;
}

internal static class NativeProbe
{
    [System.Runtime.InteropServices.DllImport("kernel32.dll", ExactSpelling = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool IsProcessInJob(IntPtr process, IntPtr job, [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] out bool result);

    public static bool IsInJob() => IsProcessInJob(System.Diagnostics.Process.GetCurrentProcess().Handle, IntPtr.Zero, out var inJob) && inJob;

    // JobObjectBasicUIRestrictions = 4. A null job handle means "the job this process is in" (the innermost one).
    [System.Runtime.InteropServices.DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool QueryInformationJobObject(IntPtr job, int infoClass, out uint uiRestrictions, int length, IntPtr returned);

    public static string OwnJobUiLimits() =>
        QueryInformationJobObject(IntPtr.Zero, 4, out var flags, sizeof(uint), IntPtr.Zero)
            ? $"0x{flags:X}"
            : $"error {System.Runtime.InteropServices.Marshal.GetLastWin32Error()}";

    private const uint PROCESS_DUP_HANDLE = 0x0040;
    private const uint DUPLICATE_SAME_ACCESS = 0x0002;

    [System.Runtime.InteropServices.DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] bool inherit, int pid);

    [System.Runtime.InteropServices.DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool DuplicateHandle(IntPtr sourceProcess, IntPtr source, IntPtr targetProcess, out IntPtr target,
        uint access, [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] bool inherit, uint options);

    [System.Runtime.InteropServices.DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern IntPtr GetStdHandle(int which);

    [System.Runtime.InteropServices.DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern IntPtr GetCurrentProcess();

    [System.Runtime.InteropServices.DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern bool CloseHandle(IntPtr handle);

    /// <summary>Copies this process's stdout handle into process <paramref name="pid"/>; returns the copy's value there.</summary>
    public static long DuplicateStdOutInto(int pid)
    {
        var target = OpenProcess(PROCESS_DUP_HANDLE, false, pid);
        if (target == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
        try
        {
            if (!DuplicateHandle(GetCurrentProcess(), GetStdHandle(-11), target, out var copy, 0, false, DUPLICATE_SAME_ACCESS))
                throw new System.ComponentModel.Win32Exception();
            return copy.ToInt64();
        }
        finally { CloseHandle(target); }
    }
}
