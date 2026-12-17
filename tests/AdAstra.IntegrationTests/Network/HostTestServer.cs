using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using AdAstra.Application.Accounts;
using AdAstra.Application.Data;
using AdAstra.Application.Network;
using AdAstra.Domain;
using AdAstra.Host;
using AdAstra.Infrastructure.Network;
using AdAstra.LabClient;
using Xunit;

namespace AdAstra.IntegrationTests.Network;

/// <summary>
/// A real host (Kestrel, HTTPS, the host's own certificate) on a test database, and a lab client that pins it the
/// way a lab PC will (<see cref="PinnedHostHandler"/>). Passwords use <see cref="FastHasher"/> so a test does not pay
/// for PBKDF2; every rule above the hasher is the real one.
/// </summary>
internal sealed class HostTestServer : IAsyncDisposable
{
    public const string LabPc = "LAB-07";

    private readonly X509Certificate2 _certificate;
    private readonly IAppDbContextFactory _factory;
    private readonly TimeProvider _clock;
    private HostServices _services;
    private readonly int _port;
    private HostServer? _server;

    private HostTestServer(X509Certificate2 certificate, HostServer server, NetworkSessionService sessions, HostServices services,
        IAppDbContextFactory factory, TimeProvider clock)
    {
        _certificate = certificate;
        _factory = factory;
        _clock = clock;
        _server = server;
        _services = services;
        _port = server.Port;
        Sessions = sessions;
        Client = new HttpClient(PinnedHostHandler.Create(ConnectionCode.For(certificate.RawData)))
        {
            BaseAddress = new Uri($"https://127.0.0.1:{server.Port}"),
            Timeout = TimeSpan.FromSeconds(15),
        };
    }

    public HttpClient Client { get; }

    /// <summary>Where a lab client reaches this host, and the code that pins its certificate (s102: for <c>HttpHostClient</c>).</summary>
    public Uri Address => Client.BaseAddress!;
    public string Code => ConnectionCode.For(_certificate.RawData);
    public NetworkSessionService Sessions { get; private set; }

    /// <summary>The port this host listens on (P06-22, s108: an impostor can take it once the host is gone).</summary>
    public int Port => _port;
    public static FastHasher Hasher { get; } = new();

    /// <param name="certificateMadeAt">When the host's certificate was made (P06-22, s108: a lab PC clock far from it); default now.</param>
    /// <param name="port">0 = any free port; a number = that port (an impostor taking a stopped host's port).</param>
    public static async Task<HostTestServer> StartAsync(IAppDbContextFactory factory, TimeProvider clock,
        DateTimeOffset? certificateMadeAt = null, int port = 0)
    {
        var certificate = HostCertificate.Create("teacher-pc", certificateMadeAt ?? DateTimeOffset.UtcNow);
        var services = NewServices(factory, clock);
        var server = await HostServer.StartAsync(certificate, IPAddress.Loopback, port, services, TestContext.Current.CancellationToken);
        return new HostTestServer(certificate, server, services.Sessions, services, factory, clock);
    }

    /// <summary>Everything the host keeps in memory, made anew: what a restart of the teacher's app starts with.</summary>
    private static HostServices NewServices(IAppDbContextFactory factory, TimeProvider clock)
    {
        var authentication = new AuthenticationService(factory, Hasher, clock, new Guard(factory, clock));
        var sessions = new NetworkSessionService(factory, authentication, clock);
        var guard = new Guard(factory, clock);
        return new HostServices(sessions, new MyAssessmentsService(factory, guard, clock), new AttemptService(factory, guard, clock));
    }

    /// <summary>
    /// The teacher's app is closed and opened again mid-exam (P06-22, s108): nothing kept in memory survives (every service
    /// is new); only what a real restart keeps is the same: the database, the certificate (stored on disk, s101) and the port
    /// from settings.
    /// </summary>
    public async Task RestartAsNewProcessAsync()
    {
        await StopAsync();
        _services = NewServices(_factory, _clock);
        Sessions = _services.Sessions;
        _server = await HostServer.StartAsync(_certificate, IPAddress.Loopback, _port, _services, TestContext.Current.CancellationToken);
    }

    /// <summary>The teacher's PC goes away mid-exam (P06-14, s105): nothing listens on the port any more.</summary>
    public async Task StopAsync()
    {
        if (_server is null) return;
        await _server.DisposeAsync();
        _server = null;
    }

    /// <summary>The host comes back on the same port with the same certificate and the same database (sessions survive, D-047).</summary>
    public async Task StartAgainAsync()
    {
        if (_server is not null) return;
        _server = await HostServer.StartAsync(_certificate, IPAddress.Loopback, _port, _services, TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await StopAsync();
        _certificate.Dispose();
    }

    /// <summary>Gives an existing account a password the <see cref="Hasher"/> knows.</summary>
    public static void SetPassword(IAppDbContextFactory factory, long userId, string password)
    {
        using var db = factory.Create();
        db.Users.Single(u => u.Id == userId).PasswordHash = Hasher.Hash(password);
        db.SaveChanges();
    }

    public Task<HttpResponseMessage> SignInAsync(string userName, string password, string labPc = LabPc) =>
        Client.PostAsJsonAsync(HostApi.SignIn, new SignInRequest(userName, password, labPc), TestContext.Current.CancellationToken);

    /// <summary>A request that carries a session the way a lab PC sends it.</summary>
    public static HttpRequestMessage WithSession(HttpMethod method, string path, string? token, string? labPc = LabPc)
    {
        var request = new HttpRequestMessage(method, path);
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (labPc is not null) request.Headers.Add(HostApi.LabPcHeader, labPc);
        return request;
    }

    /// <summary>A fast stand-in for PBKDF2 (tests only).</summary>
    public sealed class FastHasher : IPasswordHasher
    {
        public string Hash(string password) => "FAST$" + Hex(password);

        public PasswordVerification Verify(string password, string storedHash) =>
            storedHash == Hash(password) ? PasswordVerification.Succeeded : PasswordVerification.Failed;

        private static string Hex(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
    }
}
