using System.IO.Pipes;
using System.Net;
using System.Net.Sockets;
using System.Text;
using AdAstra.Execution.Running;
using Xunit;

namespace AdAstra.UnitTests.Execution;

/// <summary>
/// P03-16 (s29): the evidence behind SECURITY.md. Two kinds of test live here.
/// <list type="bullet">
/// <item><b>Enforced:</b> a protection the runner really gives. The test fails if the protection is removed.</item>
/// <item><b>Gap (documented weakness):</b> something the runner does NOT stop. These tests PASS while the weakness exists,
/// so SECURITY.md can say "a student program can do X" with proof. If a later change closes a gap, its test fails on
/// purpose: update SECURITY.md (the line named in the test) and turn the test round into an "enforced" one.</item>
/// </list>
/// Every probe works only on things the test itself made (a temp file, a loopback listener, an environment variable with
/// a random name); nothing real is read, written or contacted.
/// </summary>
public sealed class UntrustedProcessRunnerIsolationTests : IDisposable
{
    private readonly RunWorkspace _ws = RunWorkspace.Create(Path.Combine(Path.GetTempPath(), "adastra-tests-runs"), TimeSpan.Zero);
    private readonly string _outside = Path.Combine(Path.GetTempPath(), "adastra-tests-outside", Guid.NewGuid().ToString("N"));
    private readonly UntrustedProcessRunner _runner = new();
    private readonly List<int> _childIds = [];

    public UntrustedProcessRunnerIsolationTests() => Directory.CreateDirectory(_outside);

    public void Dispose()
    {
        foreach (var id in _childIds)
        {
            if (UntrustedProcessRunnerLimitsTests.TryGetFakeProgram(id) is { } p) using (p) p.Kill();
        }
        try { Directory.Delete(_outside, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        _ws.Dispose();
    }

    private Task<ProcessRunResult> Run(TimeSpan timeout, params string[] args) =>
        _runner.RunAsync(new ProcessSpec(UntrustedProcessRunnerTests.FakeProgram, args, _ws.Folder, "", timeout, MaxMemoryBytes: 256L * 1024 * 1024),
            TestContext.Current.CancellationToken).WaitAsync(timeout + TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

    private List<int> ChildIdsFrom(ProcessRunResult r)
    {
        var ids = r.StdOut.Split('\n')
            .Where(l => l.StartsWith("child ", StringComparison.Ordinal))
            .Select(l => int.Parse(l["child ".Length..].Trim()))
            .ToList();
        _childIds.AddRange(ids);
        return ids;
    }

    // ---------------------------------------------------------------- Enforced

    [Fact]
    [Trait("Category", "Fast")]
    public async Task Enforced_the_program_cannot_use_a_handle_Ad_Astra_made_inheritable()
    {
        // Ad Astra (here: the test process) holds an inheritable pipe, as a database file or a log could be. Without the
        // handle list, CreateProcessW with bInheritHandles=true would hand it to the student program under the same value.
        using var server = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable);
        var handleValue = server.ClientSafePipeHandle.DangerousGetHandle().ToInt64().ToString(System.Globalization.CultureInfo.InvariantCulture);

        var r = await Run(TimeSpan.FromSeconds(15), "use-handle", handleValue, "LEAKED");
        server.DisposeLocalCopyOfClientHandle();   // now only a program that inherited it could still hold the write end
        var received = await new StreamReader(server, Encoding.UTF8).ReadToEndAsync(TestContext.Current.CancellationToken);

        Assert.Equal(ProcessEnd.Exited, r.End);
        Assert.Equal("failed", r.StdOut);
        Assert.Equal("", received);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task Enforced_a_pipe_handle_copied_out_of_the_job_cannot_hang_the_run()
    {
        // s33 review finding 1. The program copies its stdout handle into a process outside the job (here: the test process;
        // on a lab PC it could be Ad Astra or any program of the same user). Killing the job then leaves a write end open,
        // so the pipe never reports "end". Without a limit on that wait the run never returns and holds its executor slot.
        var handleFile = Path.Combine(_outside, "leaked-handle.txt");
        var started = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var r = await _runner.RunAsync(
                    new ProcessSpec(UntrustedProcessRunnerTests.FakeProgram, ["leak-stdout", Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture), handleFile],
                        _ws.Folder, "", TimeSpan.FromSeconds(10), MaxMemoryBytes: 256L * 1024 * 1024),
                    TestContext.Current.CancellationToken)
                .WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);   // before the fix: TimeoutException here

            Assert.Equal(ProcessEnd.Exited, r.End);
            Assert.Equal(0, r.ExitCode);
            Assert.Equal("out", r.StdOut);                             // what was written before the end is kept
            Assert.True(started.Elapsed < TimeSpan.FromSeconds(10), $"took {started.Elapsed}");
        }
        finally
        {
            // Close the copy the program left in this process, so nothing stays open (and a hung run, before the fix, ends).
            if (File.Exists(handleFile) && long.TryParse(File.ReadAllText(handleFile), out var leaked)) CloseHandle((IntPtr)leaked);
        }
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", ExactSpelling = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);

    [Fact]
    [Trait("Category", "Fast")]
    public async Task Enforced_the_program_does_not_see_Ad_Astras_environment_variables()
    {
        // Was Gap G1 until s30 (D-034). JAVA_TOOL_OPTIONS, DOTNET_*, CPATH… set on a lab PC must not reach the program.
        var name = "ADASTRA_PROBE_" + Guid.NewGuid().ToString("N");
        Environment.SetEnvironmentVariable(name, "secret-from-parent");
        try
        {
            var r = await Run(TimeSpan.FromSeconds(15), "env", name);

            Assert.Equal(ProcessEnd.Exited, r.End);
            Assert.Equal("<unset>", r.StdOut);   // SECURITY.md E13
        }
        finally { Environment.SetEnvironmentVariable(name, null); }
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task Enforced_the_program_gets_exactly_the_minimal_environment()
    {
        var r = await Run(TimeSpan.FromSeconds(15), "env-names");

        Assert.Equal(ProcessEnd.Exited, r.End);
        // The list in RunEnvironment.cs. Adding a variable there is a decision: this test makes it a visible one.
        string[] expected = ["NUMBER_OF_PROCESSORS", "PATH", "PROCESSOR_ARCHITECTURE", "SystemDrive", "SystemRoot", "TEMP", "TMP", "windir"];
        Assert.Equal(expected, r.StdOut.Split('\n', StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task Enforced_TEMP_and_PATH_point_only_at_the_run_folder_the_program_folder_and_Windows()
    {
        var temp = await Run(TimeSpan.FromSeconds(15), "env", "TEMP");
        var path = await Run(TimeSpan.FromSeconds(15), "env", "PATH");

        // Temporary files (gcc's, the JVM's) land in the run folder and are deleted with it.
        Assert.Equal(_ws.Folder, temp.StdOut, ignoreCase: true);
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        string[] expected = [Path.GetDirectoryName(UntrustedProcessRunnerTests.FakeProgram)!, Path.Combine(windows, "System32"), windows];
        Assert.Equal(expected, path.StdOut.Split(';'), StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task Enforced_the_programs_job_has_the_UI_limits()
    {
        // s30 (D-034, SECURITY.md G6/E15): clipboard read/write, other programs' windows (USER handles), system settings,
        // display settings, desktops, global atoms, log-off/shut-down. The program asks Windows about its own job.
        var r = await Run(TimeSpan.FromSeconds(15), "ui-limits");

        Assert.Equal(ProcessEnd.Exited, r.End);
        Assert.Equal("0xFF", r.StdOut);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task Enforced_a_runner_that_itself_runs_inside_a_job_still_starts_programs()
    {
        // Microsoft Learn (Nested Jobs): jobs nest "if … neither job sets UI limits". Ad Astra may itself run inside a job
        // (anything started from VS Code or this test host is, s30). The fake program runs the REAL runner from inside a run,
        // so the outer job (ours) HAS UI limits: without the fallback CreateProcessW failed with "The request is not
        // supported" (measured s30). With it the program starts once more, without UI limits of its own job.
        var r = await Run(TimeSpan.FromSeconds(30), "nested-run", "in-job");

        Assert.Equal(ProcessEnd.Exited, r.End);
        Assert.Equal("Exited|0|in-job||ui-fallbacks 1", r.StdOut);
    }

    // ---------------------------------------------------------------- Gaps (SECURITY.md, "What is NOT enforced")

    [Fact]
    [Trait("Category", "Fast")]
    public async Task Gap_G2_the_program_can_read_a_file_outside_its_run_folder()
    {
        var file = Path.Combine(_outside, "stand-in-for-the-database.txt");
        await File.WriteAllTextAsync(file, "hidden test answer", TestContext.Current.CancellationToken);

        var r = await Run(TimeSpan.FromSeconds(15), "read-file", file);

        Assert.Equal(ProcessEnd.Exited, r.End);
        Assert.Equal("hidden test answer", r.StdOut);   // SECURITY.md G2: same Windows rights as Ad Astra
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task Gap_G2_the_program_can_write_a_file_outside_its_run_folder()
    {
        var file = Path.Combine(_outside, "written-by-student-code.txt");

        var r = await Run(TimeSpan.FromSeconds(15), "write-file", file, "was here");

        Assert.Equal(ProcessEnd.Exited, r.End);
        Assert.Equal("written", r.StdOut);
        Assert.Equal("was here", await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken));   // and it outlives the run
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task Gap_G3_the_program_can_open_a_network_connection()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);   // loopback only: nothing leaves this PC
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var accepted = listener.AcceptTcpClientAsync(TestContext.Current.CancellationToken).AsTask();

        var r = await Run(TimeSpan.FromSeconds(15), "connect", port.ToString(System.Globalization.CultureInfo.InvariantCulture), "hello host");
        using var client = await accepted.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        var got = await new StreamReader(client.GetStream(), Encoding.UTF8).ReadToEndAsync(TestContext.Current.CancellationToken);

        Assert.Equal(ProcessEnd.Exited, r.End);
        Assert.Equal("sent", r.StdOut);
        Assert.Equal("hello host", got);   // SECURITY.md G3: no network limit (a Job Object has none to block with)
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task Enforced_a_run_cannot_have_more_than_ten_programs_at_once_and_all_die_with_it()
    {
        // Was Gap G4 until s30 (D-034). The parent ends after 0.5 s; its children would sleep 30 s.
        var r = await Run(TimeSpan.FromSeconds(15), "spawn-many", "20", "30000", "500");
        var ids = ChildIdsFrom(r);

        Assert.Equal(ProcessEnd.Exited, r.End);
        Assert.Equal(ProcessSpec.DefaultMaxProcesses - 1, ids.Count);   // SECURITY.md E14: the parent counts as one of the ten
        Assert.Equal(20 - ids.Count, r.StdOut.Split('\n').Count(l => l.StartsWith("refused ", StringComparison.Ordinal)));
        Assert.All(ids, id => Assert.Null(UntrustedProcessRunnerLimitsTests.TryGetFakeProgram(id)));   // ...and the job killed them all
    }

    [Fact]
    [Trait("Category", "Fast")]
    public async Task Enforced_the_memory_cap_counts_every_program_of_the_run_together()
    {
        // Cap 256 MiB. Each child holds 100 MiB (plus its runtime), well under the per-process cap, so before s30 all four
        // succeeded. With the whole-run limit (D-034, SECURITY.md E5) the sum may not pass 256 MiB: the first fits, not all do.
        var r = await Run(TimeSpan.FromSeconds(30), "spawn-alloc", "4", "100");
        var children = r.StdOut.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var seen = $"end {r.End}, exit {r.ExitCode}, {r.Duration.TotalSeconds:F1} s, out [{string.Join(',', children)}], err [{r.StdErr[..Math.Min(300, r.StdErr.Length)]}]";

        // Alone (s30): "ok,ok,failed,failed" in 0.7 s. The parent counts towards the cap too and may itself run out of
        // memory and end early, so the test asserts only what the limit guarantees.
        Assert.True(children.Length > 0 && children[0] == "ok", seen);
        Assert.True(children.Count(c => c == "ok") < 4, seen);
    }

    [Fact]
    public async Task Gap_G5_a_program_started_through_WMI_escapes_the_job_and_outlives_the_run()
    {
        // Not Fast: PowerShell takes a second or two to start. Microsoft Learn (Job Objects): "Child processes created
        // using Win32_Process.Create are not associated with the job."
        var r = await Run(TimeSpan.FromSeconds(30), "wmi-spawn", "60000");
        var ids = ChildIdsFrom(r);

        Assert.Equal(ProcessEnd.Exited, r.End);
        var escaped = Assert.Single(ids);
        // The run is over and its job has been killed and closed, yet the WMI-started copy still runs.
        using var survivor = UntrustedProcessRunnerLimitsTests.TryGetFakeProgram(escaped);
        Assert.NotNull(survivor);   // SECURITY.md G5 (Dispose kills it)
    }
}
