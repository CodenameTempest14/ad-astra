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
    private readonly HostServer _server;

    private HostTestServer(X509Certificate2 certificate, HostServer server, NetworkSessionService sessions)
    {
        _certificate = certificate;
        _server = server;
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
    public NetworkSessionService Sessions { get; }
    public static FastHasher Hasher { get; } = new();

    public static async Task<HostTestServer> StartAsync(IAppDbContextFactory factory, TimeProvider clock)
    {
        var certificate = HostCertificate.Create("teacher-pc", DateTimeOffset.UtcNow);
        var authentication = new AuthenticationService(factory, Hasher, clock, new Guard(factory, clock));
        var sessions = new NetworkSessionService(factory, authentication, clock);
        var guard = new Guard(factory, clock);
        var services = new HostServices(sessions, new MyAssessmentsService(factory, guard, clock), new AttemptService(factory, guard, clock));
        var server = await HostServer.StartAsync(certificate, IPAddress.Loopback, 0, services, TestContext.Current.CancellationToken);
        return new HostTestServer(certificate, server, sessions);
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _server.DisposeAsync();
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
