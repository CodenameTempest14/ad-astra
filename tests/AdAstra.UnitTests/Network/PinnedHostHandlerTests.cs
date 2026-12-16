using System.Net.Security;
using AdAstra.Application.Network;
using AdAstra.Infrastructure.Network;
using AdAstra.LabClient;
using Xunit;

namespace AdAstra.UnitTests.Network;

/// <summary>
/// D-046: the pin decides alone; Windows' verdict on the certificate counts for nothing either way. The integration
/// tests cannot show a certificate Windows trusts, so the "Windows is happy, fingerprint is wrong" case lives here
/// (mutation M2 survived the integration tests, s89).
/// </summary>
[Trait("Category", "Fast")]
public class PinnedHostHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 8, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(SslPolicyErrors.None)]
    [InlineData(SslPolicyErrors.RemoteCertificateChainErrors)]
    [InlineData(SslPolicyErrors.RemoteCertificateChainErrors | SslPolicyErrors.RemoteCertificateNameMismatch)]
    public void Accepts_the_pinned_certificate_whatever_windows_says(SslPolicyErrors verdict)
    {
        using var host = HostCertificate.Create("teacher-pc", Now);

        Assert.True(PinnedHostHandler.Accepts(ConnectionCode.For(host.RawData), host, verdict));
    }

    [Theory]
    [InlineData(SslPolicyErrors.None)]
    [InlineData(SslPolicyErrors.RemoteCertificateChainErrors)]
    [InlineData(SslPolicyErrors.RemoteCertificateNameMismatch)]
    public void Refuses_another_certificate_even_when_windows_trusts_it(SslPolicyErrors verdict)
    {
        using var host = HostCertificate.Create("teacher-pc", Now);
        using var other = HostCertificate.Create("teacher-pc", Now);

        Assert.False(PinnedHostHandler.Accepts(ConnectionCode.For(host.RawData), other, verdict));
    }

    [Fact]
    public void Refuses_when_the_server_sends_no_certificate()
    {
        using var host = HostCertificate.Create("teacher-pc", Now);

        Assert.False(PinnedHostHandler.Accepts(ConnectionCode.For(host.RawData), null, SslPolicyErrors.None));
        Assert.False(PinnedHostHandler.Accepts(ConnectionCode.For(host.RawData), null, SslPolicyErrors.RemoteCertificateNotAvailable));
    }

    [Fact]
    public void Refuses_a_malformed_code_even_when_windows_trusts_the_certificate()
    {
        using var host = HostCertificate.Create("teacher-pc", Now);

        Assert.False(PinnedHostHandler.Accepts("", host, SslPolicyErrors.None));
    }
}
