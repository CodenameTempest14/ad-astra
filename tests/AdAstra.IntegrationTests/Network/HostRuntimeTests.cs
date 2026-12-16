using System.Net;
using System.Net.Http.Json;
using AdAstra.Application.Accounts;
using AdAstra.Application.Network;
using AdAstra.Host;
using AdAstra.Infrastructure.Network;
using AdAstra.LabClient;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AdAstra.IntegrationTests.Network;

/// <summary>
/// P06-07: the host starts and stops as one thing. The web server and the background work (the grading worker) come up
/// together and go down together; a port someone else holds is reported and starts nothing; whatever the background work does
/// (fail, ignore the stop) the app can still exit.
/// </summary>
[Trait("Category", "Integration")]
public sealed class HostRuntimeTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "adastra-tests-" + Guid.NewGuid().ToString("N"));
    private readonly System.Security.Cryptography.X509Certificates.X509Certificate2 _cert = HostCertificate.Create("teacher-pc", DateTimeOffset.UtcNow);
    private readonly AdAstra.IntegrationTests.Academic.AcademicTestBed _bed = new();

    public void Dispose() { _cert.Dispose(); _bed.Dispose(); if (Directory.Exists(_folder)) Directory.Delete(_folder, true); }

    private HostServices Services()
    {
        var guard = new Guard(_bed.Factory, _bed.Clock);
        var auth = new AuthenticationService(_bed.Factory, HostTestServer.Hasher, _bed.Clock, guard);
        return new HostServices(new NetworkSessionService(_bed.Factory, auth, _bed.Clock), new MyAssessmentsService(_bed.Factory, guard, _bed.Clock),
            new AttemptService(_bed.Factory, guard, _bed.Clock));
    }

    private Task<HostStartResult> StartAsync(Func<CancellationToken, Task> background, int port = 0, TimeSpan? grace = null) =>
        HostRuntime.StartAsync(_cert, IPAddress.Loopback, port, Services(), background, NullLogger.Instance, grace ?? TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

    private HttpClient Client(int port) => new(PinnedHostHandler.Create(ConnectionCode.For(_cert.RawData)))
    { BaseAddress = new Uri($"https://127.0.0.1:{port}"), Timeout = TimeSpan.FromSeconds(10) };

    private static async Task<bool> WaitAsync(Func<bool> done)
    {
        var until = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < until) { if (done()) return true; await Task.Delay(10, TestContext.Current.CancellationToken); }
        return done();
    }

    [Fact]
    public async Task Starting_serves_the_student_api_over_pinned_https_and_runs_the_background_work()
    {
        var running = false;
        var result = await StartAsync(async ct => { running = true; await Task.Delay(Timeout.Infinite, ct); });

        Assert.Null(result.Problem);
        await using var runtime = result.Runtime!;
        Assert.NotEqual(0, runtime.Port);                                   // the real port, also when 0 was asked for
        using var client = Client(runtime.Port);
        var ping = await client.GetAsync(HostApi.Ping, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, ping.StatusCode);
        var signIn = await client.PostAsJsonAsync(HostApi.SignIn, new SignInRequest("nobody", "x", "LAB-01"), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, signIn.StatusCode);       // the real API is mounted, not only ping
        Assert.True(await WaitAsync(() => running));
    }

    [Fact]
    public async Task Stopping_cancels_the_background_work_waits_for_it_and_stops_listening()
    {
        var stopped = false;
        var sawCancel = false;
        var result = await StartAsync(async ct =>
        {
            try { await Task.Delay(Timeout.Infinite, ct); }
            catch (OperationCanceledException) { sawCancel = true; await Task.Delay(100, CancellationToken.None); stopped = true; }
        });
        var runtime = result.Runtime!;
        var port = runtime.Port;
        await Task.Delay(100, TestContext.Current.CancellationToken);

        await runtime.DisposeAsync();

        Assert.True(sawCancel);
        Assert.True(stopped);                                               // it waited for the work to finish, it did not just fire the token
        using var client = Client(port);
        await Assert.ThrowsAnyAsync<HttpRequestException>(() => client.GetAsync(HostApi.Ping, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Stopping_twice_is_fine()
    {
        var runtime = (await StartAsync(ct => Task.Delay(Timeout.Infinite, ct))).Runtime!;

        await runtime.DisposeAsync();
        await runtime.DisposeAsync();
    }

    [Fact]
    public async Task A_port_someone_else_holds_is_reported_and_starts_nothing()
    {
        await using var first = (await StartAsync(ct => Task.Delay(Timeout.Infinite, ct))).Runtime!;
        var secondRan = false;

        var second = await StartAsync(_ => { secondRan = true; return Task.CompletedTask; }, port: first.Port);

        Assert.Null(second.Runtime);
        Assert.False(string.IsNullOrWhiteSpace(second.Problem));
        Assert.Contains(first.Port.ToString(System.Globalization.CultureInfo.InvariantCulture), second.Problem);   // the teacher is told which port
        await Task.Delay(200, TestContext.Current.CancellationToken);
        Assert.False(secondRan);                                            // no grading without a door for students
        using var client = Client(first.Port);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(HostApi.Ping, TestContext.Current.CancellationToken)).StatusCode);   // the first host is untouched
    }

    [Fact]
    public async Task Background_work_that_fails_does_not_stop_the_server()
    {
        var result = await StartAsync(_ => throw new InvalidOperationException("boom"));
        await using var runtime = result.Runtime!;
        await Task.Delay(200, TestContext.Current.CancellationToken);

        using var client = Client(runtime.Port);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(HostApi.Ping, TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task Background_work_that_ignores_the_stop_does_not_keep_the_app_from_exiting()
    {
        var release = new TaskCompletionSource();
        var runtime = (await StartAsync(_ => release.Task, grace: TimeSpan.FromMilliseconds(300))).Runtime!;
        var port = runtime.Port;
        await Task.Delay(100, TestContext.Current.CancellationToken);

        var started = DateTime.UtcNow;
        await runtime.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);   // a stop that waits for ever fails here, it does not hang the run
        var took = DateTime.UtcNow - started;
        release.SetResult();

        Assert.True(took < TimeSpan.FromSeconds(4), $"stopping took {took}");
        using var client = Client(port);
        await Assert.ThrowsAnyAsync<HttpRequestException>(() => client.GetAsync(HostApi.Ping, TestContext.Current.CancellationToken));   // the door is closed anyway
    }
}
