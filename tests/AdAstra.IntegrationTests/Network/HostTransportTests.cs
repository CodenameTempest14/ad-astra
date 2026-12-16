using System.Diagnostics;
using System.Net;
using System.Security.Cryptography.X509Certificates;
using AdAstra.Application.Network;
using AdAstra.Host;
using AdAstra.Infrastructure.Network;
using AdAstra.LabClient;
using Xunit;

namespace AdAstra.IntegrationTests.Network;

/// <summary>
/// Spikes 1 and 2 of Phase 6 (PHASE_PLAN step 2, D-045, D-046), kept as tests: Kestrel serves HTTPS with our own
/// self-signed certificate; the lab client's handler accepts the server only when the connection code matches
/// the certificate, and fails closed otherwise; a second OS process reaches the host over loopback.
/// </summary>
[Trait("Category", "Integration")]
public sealed class HostTransportTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private readonly X509Certificate2 _hostCertificate = HostCertificate.Create("teacher-pc", Now);
    private readonly X509Certificate2 _otherCertificate = HostCertificate.Create("teacher-pc", Now);
    private HostServer _server = null!;

    private Uri Ping => new($"https://127.0.0.1:{_server.Port}/api/ping");

    public async ValueTask InitializeAsync()
        => _server = await HostServer.StartAsync(_hostCertificate, IPAddress.Loopback, 0, TestContext.Current.CancellationToken);

    public async ValueTask DisposeAsync()
    {
        await _server.DisposeAsync();
        _hostCertificate.Dispose();
        _otherCertificate.Dispose();
    }

    private static HttpClient PinnedClient(string code) => new(PinnedHostHandler.Create(code)) { Timeout = TimeSpan.FromSeconds(10) };

    [Fact]
    public async Task Client_with_the_right_code_reaches_the_host_over_https()
    {
        using var client = PinnedClient(ConnectionCode.For(_hostCertificate.RawData));

        using var response = await client.GetAsync(Ping, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("AdAstra.Host", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Client_with_another_certificates_code_is_refused()
    {
        using var client = PinnedClient(ConnectionCode.For(_otherCertificate.RawData));

        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync(Ping, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-code")]
    public async Task Client_with_a_malformed_code_is_refused(string code)
    {
        using var client = PinnedClient(code);

        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync(Ping, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Client_refuses_a_server_that_swapped_its_certificate()
    {
        // A second "host" (an impostor on the same network) serves a different certificate. The lab PC still holds
        // the code of the real host, so it must refuse the impostor.
        await using var impostor = await HostServer.StartAsync(_otherCertificate, IPAddress.Loopback, 0, TestContext.Current.CancellationToken);
        using var client = PinnedClient(ConnectionCode.For(_hostCertificate.RawData));

        await Assert.ThrowsAsync<HttpRequestException>(
            () => client.GetAsync(new Uri($"https://127.0.0.1:{impostor.Port}/api/ping"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Host_serves_no_plain_http()
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };

        HttpResponseMessage? response = null;
        try
        {
            response = await client.GetAsync(new Uri($"http://127.0.0.1:{_server.Port}/api/ping"), TestContext.Current.CancellationToken);
        }
        catch (HttpRequestException)
        {
            // Refused at the connection: also fine.
        }

        Assert.True(response is null || !response.IsSuccessStatusCode, "the host answered plain HTTP");
        response?.Dispose();
    }

    [Fact]
    public async Task A_second_process_reaches_the_host_and_does_not_trust_its_certificate_on_its_own()
    {
        // curl.exe ships with Windows 10+ and uses Windows' own TLS (Schannel), like a separate lab program would.
        var curl = Path.Combine(Environment.SystemDirectory, "curl.exe");
        Assert.True(File.Exists(curl), $"{curl} not found");

        // Without -k: Windows does not trust a self-signed certificate, so the handshake is refused. This is why
        // the lab client pins the certificate instead of relying on the Windows certificate store.
        var (trustedExit, _) = await RunAsync(curl, "-s", "-S", "--max-time", "10", Ping.ToString());
        Assert.NotEqual(0, trustedExit);

        // With -k (skip the trust check): the TLS connection works and the ping comes back from another process.
        var (exit, output) = await RunAsync(curl, "-s", "-k", "--max-time", "10", Ping.ToString());
        Assert.Equal(0, exit);
        Assert.Contains("AdAstra.Host", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Disposed_host_stops_listening()
    {
        var port = _server.Port;
        await _server.DisposeAsync();
        using var client = PinnedClient(ConnectionCode.For(_hostCertificate.RawData));

        await Assert.ThrowsAsync<HttpRequestException>(
            () => client.GetAsync(new Uri($"https://127.0.0.1:{port}/api/ping"), TestContext.Current.CancellationToken));
    }

    private static async Task<(int Exit, string Output)> RunAsync(string file, params string[] args)
    {
        var info = new ProcessStartInfo(file) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var a in args) info.ArgumentList.Add(a);
        using var process = Process.Start(info)!;
        var output = await process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        return (process.ExitCode, output);
    }
}
