using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace AdAstra.Infrastructure.Network;

/// <summary>
/// The host's self-signed certificate (D-046). Made once at first run; its fingerprint is the connection code the
/// lab PCs type (<see cref="AdAstra.Application.Network.ConnectionCode"/>). Replacing it means a new code everywhere.
/// </summary>
public static class HostCertificate
{
    /// <summary>Server authentication (RFC 5280 id-kp-serverAuth).</summary>
    private const string ServerAuthentication = "1.3.6.1.5.5.7.3.1";

    /// <summary>
    /// Makes a new certificate: ECDSA P-256, subject <c>CN=hostName</c>, valid from a day before <paramref name="now"/>
    /// (a lab PC clock a little behind still sees it as started) for ten years (it is pinned, not chain-checked,
    /// so a long life only saves re-typing codes).
    /// </summary>
    public static X509Certificate2 Create(string hostName, DateTimeOffset now)
        => X509CertificateLoader.LoadPkcs12(CreatePkcs12(hostName, now), password: null);

    /// <summary>
    /// The same certificate as PKCS#12 bytes (no password), with its private key: the form the host stores, DPAPI-protected
    /// (<see cref="HostCertificateStore"/>). The key of a certificate loaded from these bytes cannot be exported again, so
    /// this is the only moment the bytes exist.
    /// </summary>
    public static byte[] CreatePkcs12(string hostName, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(hostName);

        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest($"CN={hostName}", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid(ServerAuthentication)], false));
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName(hostName);
        request.CertificateExtensions.Add(names.Build());

        using var made = request.CreateSelfSigned(now.AddDays(-1), now.AddYears(10));

        // CreateSelfSigned keeps the private key in memory only ("ephemeral"). Windows' TLS (Schannel) cannot serve
        // with such a key, so the certificate goes out as PKCS#12 and is loaded back in (Create), which gives the key a
        // real container. The same bytes are what the host stores, DPAPI-protected, in the data folder.
        return made.Export(X509ContentType.Pkcs12);
    }
}
