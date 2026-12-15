using AdAstra.Infrastructure.Network;
using Xunit;

namespace AdAstra.UnitTests.Network;

/// <summary>D-046: the host makes its own certificate at first run. These check what Kestrel and the pin need from it.</summary>
[Trait("Category", "Fast")]
public class HostCertificateTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Has_a_private_key_so_kestrel_can_serve_with_it()
    {
        using var cert = HostCertificate.Create("teacher-pc", Now);

        Assert.True(cert.HasPrivateKey);
    }

    [Fact]
    public void Names_the_host_and_is_valid_from_a_day_before_now_for_ten_years()
    {
        using var cert = HostCertificate.Create("teacher-pc", Now);

        Assert.Equal("CN=teacher-pc", cert.Subject);
        Assert.Equal(Now.AddDays(-1).UtcDateTime, cert.NotBefore.ToUniversalTime());
        Assert.Equal(Now.AddYears(10).UtcDateTime, cert.NotAfter.ToUniversalTime());
    }

    [Fact]
    public void Two_certificates_made_at_the_same_moment_differ()
    {
        // Each has its own new key, so each has its own connection code.
        using var a = HostCertificate.Create("teacher-pc", Now);
        using var b = HostCertificate.Create("teacher-pc", Now);

        Assert.NotEqual(a.RawData, b.RawData);
    }

    [Fact]
    public void Is_marked_for_server_authentication()
    {
        using var cert = HostCertificate.Create("teacher-pc", Now);
        var usage = cert.Extensions.OfType<System.Security.Cryptography.X509Certificates.X509EnhancedKeyUsageExtension>().Single();

        Assert.Contains(usage.EnhancedKeyUsages.Cast<System.Security.Cryptography.Oid>(), o => o.Value == "1.3.6.1.5.5.7.3.1");
    }
}
