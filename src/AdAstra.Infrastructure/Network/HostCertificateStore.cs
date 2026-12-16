using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace AdAstra.Infrastructure.Network;

/// <summary>What <see cref="HostCertificateStore.LoadOrCreate"/> found. Exactly one of Certificate and Problem is set.</summary>
/// <param name="Certificate">The certificate with its private key (the caller disposes it), or null when there is a problem.</param>
/// <param name="Created">True only when this call made it (the very first start): the connection code is new.</param>
/// <param name="Problem">A sentence for the log and the teacher. Never holds file content or key material.</param>
public sealed record HostCertificateResult(X509Certificate2? Certificate, bool Created, string? Problem);

/// <summary>
/// Keeps the host's certificate in one file in the data folder (P06-07, D-046): the certificate and its private key as PKCS#12,
/// the whole file protected with Windows DPAPI for the current Windows user, so a copy of the data folder on another PC or
/// under another Windows account cannot be used to impersonate the host. Made at the first start and then kept: a new
/// certificate means a new connection code on every lab PC, so a file that cannot be read is reported, never replaced.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]   // DPAPI; Ad Astra is a Windows app
public sealed class HostCertificateStore(string file, string hostName, TimeProvider clock)
{
    public HostCertificateResult LoadOrCreate()
    {
        if (!File.Exists(file)) return Create();
        try
        {
            var protectedBytes = File.ReadAllBytes(file);
            var pkcs12 = ProtectedData.Unprotect(protectedBytes, optionalEntropy: null, DataProtectionScope.CurrentUser);
            return new HostCertificateResult(X509CertificateLoader.LoadPkcs12(pkcs12, password: null), Created: false, Problem: null);
        }
        catch (Exception ex) when (ex is CryptographicException or IOException or UnauthorizedAccessException)
        {
            // Only the type of the failure goes into the text: never the bytes, never the exception message (it can quote them).
            return new HostCertificateResult(null, false,
                $"The host certificate file {Path.GetFileName(file)} could not be read ({ex.GetType().Name}). " +
                "It was not changed. Restore it from a backup of the data folder, or delete it on purpose to get a new certificate and a new connection code.");
        }
    }

    private HostCertificateResult Create()
    {
        X509Certificate2? cert = null;
        try
        {
            var pkcs12 = HostCertificate.CreatePkcs12(hostName, clock.GetUtcNow());
            cert = X509CertificateLoader.LoadPkcs12(pkcs12, password: null);
            var protectedBytes = ProtectedData.Protect(pkcs12, optionalEntropy: null, DataProtectionScope.CurrentUser);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
            var temp = file + ".tmp";
            File.WriteAllBytes(temp, protectedBytes);
            File.Move(temp, file, overwrite: false);     // never over a file another start made a moment ago
            return new HostCertificateResult(cert, Created: true, Problem: null);
        }
        catch (Exception ex) when (ex is CryptographicException or IOException or UnauthorizedAccessException)
        {
            cert?.Dispose();
            return new HostCertificateResult(null, false,
                $"The host certificate could not be saved ({ex.GetType().Name}). The classroom host does not start until it can be kept in the data folder.");
        }
    }
}
