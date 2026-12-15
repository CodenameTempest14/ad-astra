using System.Net;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;

namespace AdAstra.Host;

/// <summary>
/// The classroom host's web server (D-045): Kestrel inside the teacher app's process, HTTPS only with the host's
/// own certificate (D-046). Started by the app in Host mode, stopped before a restore and at exit.
/// </summary>
public sealed class HostServer : IAsyncDisposable
{
    private readonly WebApplication _app;
    private bool _disposed;

    private HostServer(WebApplication app, int port)
    {
        _app = app;
        Port = port;
    }

    /// <summary>The port actually listened on (useful when 0 was asked for: the system picks a free one).</summary>
    public int Port { get; }

    /// <summary>Starts listening on <paramref name="address"/>:<paramref name="port"/> with HTTPS only.</summary>
    public static async Task<HostServer> StartAsync(X509Certificate2 certificate, IPAddress address, int port, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        ArgumentNullException.ThrowIfNull(address);

        // The empty builder reads no appsettings.json, environment variables or command line, and adds no logging
        // provider: inside a desktop app nothing outside our own settings may change how the host listens.
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.WebHost.UseKestrelCore().UseKestrelHttpsConfiguration().ConfigureKestrel(kestrel =>
        {
            kestrel.AddServerHeader = false;
            kestrel.Listen(address, port, listen =>
            {
                listen.Protocols = HttpProtocols.Http1AndHttp2;
                listen.UseHttps(certificate);
            });
        });
        builder.Services.AddRoutingCore();

        var app = builder.Build();
        app.UseRouting();
        app.MapGet("/api/ping", () => Results.Json(new PingResponse("AdAstra.Host")));

        await app.StartAsync(cancellationToken).ConfigureAwait(false);

        var bound = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        return new HostServer(app, new Uri(bound).Port);
    }

    /// <summary>Stops listening; safe to call twice.</summary>
    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        await _app.StopAsync().ConfigureAwait(false);
        await _app.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>Answer of <c>GET /api/ping</c>: lets a lab PC check it reached an Ad Astra host.</summary>
    private sealed record PingResponse(string Service);
}
