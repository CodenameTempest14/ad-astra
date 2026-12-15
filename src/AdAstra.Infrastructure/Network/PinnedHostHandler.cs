using System.Net.Http;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using AdAstra.Application.Network;

namespace AdAstra.Infrastructure.Network;

/// <summary>
/// The lab client's HTTP handler (D-046): it trusts exactly one server certificate, the one whose fingerprint is
/// the connection code the student's PC was given.
/// </summary>
public static class PinnedHostHandler
{
    /// <summary>A handler that accepts a server only when <see cref="Accepts"/> says so.</summary>
    public static SocketsHttpHandler Create(string connectionCode)
    {
        var handler = new SocketsHttpHandler
        {
            // The classroom has no proxy; a proxy set on the PC must not receive the traffic.
            UseProxy = false,
            ConnectTimeout = TimeSpan.FromSeconds(10),
        };
        handler.SslOptions.RemoteCertificateValidationCallback =
            (_, certificate, _, windowsVerdict) => Accepts(connectionCode, certificate, windowsVerdict);
        return handler;
    }

    /// <summary>
    /// The pin: true only when the server sent a certificate and it matches <paramref name="connectionCode"/>.
    /// <para><paramref name="windowsVerdict"/> is ignored on purpose, in both directions. A self-signed certificate is
    /// always "untrusted chain" and a typed IP address never matches the name, so errors there say nothing; and a
    /// certificate Windows does trust (say, issued by a CA installed on the lab PC) is still not our host unless its
    /// fingerprint matches. No certificate, a malformed code or any other certificate is refused.</para>
    /// </summary>
    public static bool Accepts(string connectionCode, X509Certificate? certificate, SslPolicyErrors windowsVerdict)
        => certificate is not null && ConnectionCode.Matches(connectionCode, certificate.GetRawCertData());
}
