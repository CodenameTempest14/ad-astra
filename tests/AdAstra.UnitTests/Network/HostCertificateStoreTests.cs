using System.Security.Cryptography.X509Certificates;
using AdAstra.Application.Network;
using AdAstra.Infrastructure.Network;
using Xunit;

namespace AdAstra.UnitTests.Network;

/// <summary>
/// P06-07, D-046: the host's certificate is made once and kept, so the connection code the lab PCs typed keeps working after a
/// restart. The file is DPAPI-protected (Windows user bound); a file that cannot be read is reported, never replaced.
/// </summary>
[Trait("Category", "Fast")]
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public sealed class HostCertificateStoreTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 8, 0, 0, TimeSpan.Zero);
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "adastra-tests-" + Guid.NewGuid().ToString("N"));
    private string CertFile => Path.Combine(_folder, "host-certificate.dat");

    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true); }

    private HostCertificateStore Store() => new(CertFile, "teacher-pc", new FixedClock(Now));

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }

    [Fact]
    public void The_first_start_makes_a_certificate_with_a_private_key_and_keeps_it_in_a_file()
    {
        var result = Store().LoadOrCreate();

        Assert.Null(result.Problem);
        Assert.True(result.Created);
        using var cert = result.Certificate!;
        Assert.True(cert.HasPrivateKey);
        Assert.Equal("CN=teacher-pc", cert.Subject);
        Assert.True(File.Exists(CertFile));
    }

    [Fact]
    public void The_second_start_gives_back_the_same_certificate_so_the_connection_code_stays_the_same()
    {
        using var first = Store().LoadOrCreate().Certificate!;
        var again = Store().LoadOrCreate();

        Assert.Null(again.Problem);
        Assert.False(again.Created);
        using var second = again.Certificate!;
        Assert.True(second.HasPrivateKey);
        Assert.Equal(first.Thumbprint, second.Thumbprint);
        Assert.Equal(ConnectionCode.For(first.RawData), ConnectionCode.For(second.RawData));
    }

    [Fact]
    public void The_file_is_not_a_readable_certificate_without_the_windows_user_it_is_protected_for()
    {
        Store().LoadOrCreate().Certificate!.Dispose();

        var bytes = File.ReadAllBytes(CertFile);

        // A plain PKCS#12 would load here (no password). DPAPI output must not.
        Assert.ThrowsAny<Exception>(() => X509CertificateLoader.LoadPkcs12(bytes, password: null));
    }

    [Fact]
    public void A_file_that_cannot_be_read_is_reported_and_left_exactly_as_it_is_never_replaced()
    {
        Directory.CreateDirectory(_folder);
        var garbage = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
        File.WriteAllBytes(CertFile, garbage);

        var result = Store().LoadOrCreate();

        Assert.Null(result.Certificate);
        Assert.False(result.Created);
        Assert.False(string.IsNullOrWhiteSpace(result.Problem));
        Assert.Equal(garbage, File.ReadAllBytes(CertFile));    // a new certificate would change the code on every lab PC
    }

    [Fact]
    public void An_empty_file_is_also_reported_not_replaced()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllBytes(CertFile, []);

        var result = Store().LoadOrCreate();

        Assert.Null(result.Certificate);
        Assert.NotNull(result.Problem);
        Assert.Empty(File.ReadAllBytes(CertFile));
    }

    [Fact]
    public void Making_the_file_leaves_no_temporary_file_behind()
    {
        Store().LoadOrCreate().Certificate!.Dispose();

        Assert.Equal([CertFile], Directory.GetFiles(_folder));
    }

    [Fact]
    public void The_problem_text_does_not_contain_the_file_content_or_any_key_material()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllBytes(CertFile, System.Text.Encoding.ASCII.GetBytes("SECRET-KEY-MATERIAL"));

        var result = Store().LoadOrCreate();

        Assert.DoesNotContain("SECRET-KEY-MATERIAL", result.Problem);
    }
}
