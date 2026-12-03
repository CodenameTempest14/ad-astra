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

    // ---------------------------------------------------------------- Gaps (SECURITY.md, "What is NOT enforced")

    [Fact]
    [Trait("Category", "Fast")]
    public async Task Gap_G1_the_program_sees_Ad_Astras_environment_variables()
    {
        var name = "ADASTRA_PROBE_" + Guid.NewGuid().ToString("N");
        Environment.SetEnvironmentVariable(name, "secret-from-parent");
        try
        {
            var r = await Run(TimeSpan.FromSeconds(15), "env", name);

            Assert.Equal(ProcessEnd.Exited, r.End);
            Assert.Equal("secret-from-parent", r.StdOut);   // SECURITY.md G1: JAVA_TOOL_OPTIONS, DOTNET_* etc. reach the program
        }
        finally { Environment.SetEnvironmentVariable(name, null); }
    }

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
    public async Task Gap_G4_there_is_no_limit_on_how_many_programs_it_starts_but_all_die_with_the_run()
    {
        // The parent ends after 0.5 s; its 20 children would sleep 30 s: the job must clean them up after the normal exit.
        var r = await Run(TimeSpan.FromSeconds(15), "spawn-many", "20", "30000", "500");
        var ids = ChildIdsFrom(r);

        Assert.Equal(ProcessEnd.Exited, r.End);
        Assert.Equal(20, ids.Count);   // SECURITY.md G4: all 20 started; no active-process limit is set
        Assert.All(ids, id => Assert.Null(UntrustedProcessRunnerLimitsTests.TryGetFakeProgram(id)));   // ...and the job killed them all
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
