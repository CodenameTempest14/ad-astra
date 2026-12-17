using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AdAstra.Application.Assessments;
using AdAstra.Application.Execution;
using AdAstra.Application.Network;
using AdAstra.Domain;
using Xunit;

namespace AdAstra.UnitTests.Network;

/// <summary>
/// P06-16 (s113, D-050): the assessment package file. A zip with <c>manifest.json</c> (readable without the passphrase)
/// and <c>payload.bin</c> (AES-256-GCM, key from PBKDF2-SHA256 at 600,000 iterations); the exact manifest bytes are the
/// associated data, so neither half can be edited. Not <c>Fast</c>: every seal and open derives a key at the full
/// iteration count, on purpose (a test-only lower count would be a knob production could be left on).
/// </summary>
public sealed class PackageFileTests
{
    private const string Passphrase = "lab-room-3-friday";

    private static AssessmentPackage Sample(Guid? id = null) => new(
        id ?? Guid.NewGuid(), new DateTime(2026, 12, 17, 8, 0, 0, DateTimeKind.Utc), 7, 3, "CS101 BSIT-1A",
        "Loops quiz", "Answer both.", AssessmentMode.Exam,
        new DateTime(2026, 12, 18, 1, 0, 0, DateTimeKind.Utc), new DateTime(2026, 12, 18, 3, 0, 0, DateTimeKind.Utc), 60, 3, 10,
        [
            new AttemptQuestion(1, 5m, "Sum", "python", "<p>Add.</p>", "# start",
                new StudentTestView([new StudentTestCase(1, "1 2", "3", "Ignore trailing whitespace", ComparisonKind.IgnoreTrailingWhitespace, 0, 0)], 2)),
            new AttemptQuestion(2, 5m, "Shout", "c", "<p>Upper.</p>", "", new StudentTestView([], 1)),
        ]);

    private static string Json(object value) => JsonSerializer.Serialize(value, value.GetType(), JsonSerializerOptions.Web);

    /// <summary>Reads both entries of a package as raw bytes.</summary>
    private static (byte[] Manifest, byte[] Payload) Entries(byte[] file)
    {
        using var zip = new ZipArchive(new MemoryStream(file), ZipArchiveMode.Read);
        return (Read(zip.GetEntry("manifest.json")!), Read(zip.GetEntry("payload.bin")!));

        static byte[] Read(ZipArchiveEntry e)
        {
            using var s = e.Open();
            using var m = new MemoryStream();
            s.CopyTo(m);
            return m.ToArray();
        }
    }

    /// <summary>Writes a zip with the given entries, in the given order.</summary>
    private static byte[] Zip(params (string Name, byte[] Bytes)[] entries)
    {
        using var m = new MemoryStream();
        using (var zip = new ZipArchive(m, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (name, bytes) in entries)
            {
                using var s = zip.CreateEntry(name, CompressionLevel.NoCompression).Open();
                s.Write(bytes);
            }
        return m.ToArray();
    }

    private static byte[] WithManifest(byte[] file, Action<JsonObject> edit)
    {
        var (manifest, payload) = Entries(file);
        var json = JsonNode.Parse(manifest)!.AsObject();
        edit(json);
        return Zip(("manifest.json", Encoding.UTF8.GetBytes(json.ToJsonString())), ("payload.bin", payload));
    }

    [Fact]
    public void A_sealed_package_opens_with_its_passphrase_and_gives_back_the_same_contents()
    {
        var content = Sample();

        var opened = PackageFile.OpenAssessment(PackageFile.SealAssessment(content, Passphrase), Passphrase);

        Assert.True(opened.Opened, opened.Error?.ToString());
        Assert.Equal(Json(content), Json(opened.Content!));
    }

    [Fact]
    public void The_manifest_names_the_format_and_the_key_derivation_and_nothing_of_the_exam()
    {
        var content = Sample();
        var (manifest, _) = Entries(PackageFile.SealAssessment(content, Passphrase));
        var json = JsonNode.Parse(manifest)!.AsObject();

        Assert.Equal("ad-astra-package", (string?)json["format"]);
        Assert.Equal(1, (int?)json["version"]);
        Assert.Equal("assessment", (string?)json["kind"]);
        Assert.Equal(content.PackageId, Guid.Parse((string)json["packageId"]!));
        Assert.Equal("PBKDF2-SHA256", (string?)json["kdf"]);
        Assert.Equal(600_000, (int?)json["iterations"]);
        Assert.Equal(16, Convert.FromBase64String((string)json["salt"]!).Length);
        Assert.Equal("AES-256-GCM", (string?)json["cipher"]);
        Assert.Equal(12, Convert.FromBase64String((string)json["nonce"]!).Length);
        var text = Encoding.UTF8.GetString(manifest);
        Assert.DoesNotContain("Loops quiz", text);
        Assert.DoesNotContain("CS101", text);
    }

    [Fact]
    public void Nothing_of_the_exam_is_readable_in_the_file_without_the_passphrase()
    {
        var file = PackageFile.SealAssessment(Sample(), Passphrase);
        var latin = Encoding.Latin1.GetString(file);

        foreach (var s in new[] { "Loops quiz", "Answer both.", "CS101", "Add.", "# start", "1 2" })
            Assert.DoesNotContain(s, latin);
    }

    [Fact]
    public void The_same_contents_sealed_twice_give_different_files()
    {
        var content = Sample();
        var a = Entries(PackageFile.SealAssessment(content, Passphrase));
        var b = Entries(PackageFile.SealAssessment(content, Passphrase));

        Assert.NotEqual(a.Manifest, b.Manifest);   // fresh salt and nonce
        Assert.NotEqual(a.Payload, b.Payload);
    }

    [Fact]
    public void A_wrong_passphrase_does_not_open_it()
    {
        var file = PackageFile.SealAssessment(Sample(), Passphrase);

        Assert.Equal(PackageOpenError.WrongPassphraseOrDamaged, PackageFile.OpenAssessment(file, Passphrase + "x").Error);
        Assert.Equal(PackageOpenError.WrongPassphraseOrDamaged, PackageFile.OpenAssessment(file, "").Error);
    }

    [Fact]
    public void The_passphrase_is_compared_after_unicode_normalisation()
    {
        // "café" typed as one character (NFC) on one keyboard and as e + combining accent (NFD) on another.
        var nfc = "café-room-3-ok";
        var nfd = "café-room-3-ok";
        Assert.NotEqual(nfc, nfd);

        Assert.True(PackageFile.OpenAssessment(PackageFile.SealAssessment(Sample(), nfc), nfd).Opened);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(-1)]
    public void A_changed_byte_in_the_payload_does_not_open(int where)
    {
        var file = PackageFile.SealAssessment(Sample(), Passphrase);
        var (manifest, payload) = Entries(file);
        var i = where >= 0 ? where * (payload.Length / 2) : payload.Length - 1;
        payload[i] ^= 0x01;

        var opened = PackageFile.OpenAssessment(Zip(("manifest.json", manifest), ("payload.bin", payload)), Passphrase);

        Assert.Equal(PackageOpenError.WrongPassphraseOrDamaged, opened.Error);
    }

    [Fact]
    public void A_manifest_with_another_package_id_does_not_open()
    {
        var file = WithManifest(PackageFile.SealAssessment(Sample(), Passphrase), m => m["packageId"] = Guid.NewGuid().ToString());

        Assert.Equal(PackageOpenError.WrongPassphraseOrDamaged, PackageFile.OpenAssessment(file, Passphrase).Error);
    }

    [Fact]
    public void A_manifest_written_again_with_the_same_values_does_not_open_because_its_bytes_are_bound()
    {
        var file = PackageFile.SealAssessment(Sample(), Passphrase);
        var (manifest, payload) = Entries(file);
        var spaced = Encoding.UTF8.GetBytes(" " + Encoding.UTF8.GetString(manifest));

        var opened = PackageFile.OpenAssessment(Zip(("manifest.json", spaced), ("payload.bin", payload)), Passphrase);

        Assert.Equal(PackageOpenError.WrongPassphraseOrDamaged, opened.Error);
    }

    [Fact]
    public void Another_kind_of_package_is_refused_as_such()
    {
        var file = WithManifest(PackageFile.SealAssessment(Sample(), Passphrase), m => m["kind"] = "results");

        Assert.Equal(PackageOpenError.WrongKind, PackageFile.OpenAssessment(file, Passphrase).Error);
    }

    [Fact]
    public void Another_format_version_is_refused_as_such()
    {
        var file = WithManifest(PackageFile.SealAssessment(Sample(), Passphrase), m => m["version"] = 2);

        Assert.Equal(PackageOpenError.UnsupportedVersion, PackageFile.OpenAssessment(file, Passphrase).Error);
    }

    [Theory]
    [InlineData(599_999)]
    [InlineData(10_000_001)]
    [InlineData(0)]
    public void An_iteration_count_below_the_minimum_or_absurdly_high_is_refused_before_any_key_is_derived(int iterations)
    {
        var file = WithManifest(PackageFile.SealAssessment(Sample(), Passphrase), m => m["iterations"] = iterations);

        Assert.Equal(PackageOpenError.NotAPackage, PackageFile.OpenAssessment(file, Passphrase).Error);
    }

    public static TheoryData<string, byte[]> NotPackages()
    {
        var good = PackageFile.SealAssessment(Sample(), Passphrase);
        var (manifest, payload) = Entries(good);
        return new TheoryData<string, byte[]>
        {
            { "empty", [] },
            { "random bytes", Encoding.UTF8.GetBytes("this is not a zip at all") },
            { "no payload", Zip(("manifest.json", manifest)) },
            { "no manifest", Zip(("payload.bin", payload)) },
            { "a third entry", Zip(("manifest.json", manifest), ("payload.bin", payload), ("readme.txt", "hi"u8.ToArray())) },
            { "manifest not json", Zip(("manifest.json", "{not json"u8.ToArray()), ("payload.bin", payload)) },
            { "manifest of another program", Zip(("manifest.json", """{"format":"other","version":1}"""u8.ToArray()), ("payload.bin", payload)) },
            { "payload shorter than its tag", Zip(("manifest.json", manifest), ("payload.bin", new byte[10])) },
            { "salt missing", WithManifest(good, m => m.Remove("salt")) },
            { "nonce of the wrong length", WithManifest(good, m => m["nonce"] = Convert.ToBase64String(new byte[8])) },
            { "another cipher", WithManifest(good, m => m["cipher"] = "AES-128-CBC") },
        };
    }

    [Theory]
    [MemberData(nameof(NotPackages))]
    public void A_file_that_is_not_a_package_is_refused_without_an_exception(string what, byte[] file)
    {
        var opened = PackageFile.OpenAssessment(file, Passphrase);

        Assert.True(opened.Error == PackageOpenError.NotAPackage, $"{what}: {opened.Error}");
    }

    [Fact]
    public void A_file_larger_than_any_package_is_refused_before_it_is_read()
    {
        Assert.Equal(PackageOpenError.TooLarge, PackageFile.OpenAssessment(new byte[PackageFile.MaxFileBytes + 1], Passphrase).Error);
    }

    [Theory]
    [InlineData("")]
    [InlineData("short-pw1")]
    [InlineData("            ")]   // twelve spaces: only what is not blank counts
    public void Sealing_refuses_a_passphrase_shorter_than_ten_characters(string passphrase)
    {
        Assert.Throws<ArgumentException>(() => PackageFile.SealAssessment(Sample(), passphrase));
    }

    [Fact]
    public void A_ten_character_passphrase_is_enough()
    {
        Assert.True(PackageFile.OpenAssessment(PackageFile.SealAssessment(Sample(), "0123456789"), "0123456789").Opened);
    }

    // ---- the package secret (P06-17, s114): keys for the lab PC's offline work ---------------------------------

    private static byte[] KeyOf(byte[] file, string passphrase, string label)
    {
        var opened = PackageFile.OpenAssessment(file, passphrase, out var secret);
        Assert.True(opened.Opened, opened.Error?.ToString());
        using (secret)
            return secret!.DeriveKey(label);
    }

    [Fact]
    public void The_same_package_and_passphrase_give_the_same_key_for_a_label_every_time()
    {
        var file = PackageFile.SealAssessment(Sample(), Passphrase);

        Assert.Equal(KeyOf(file, Passphrase, "drafts"), KeyOf(file, Passphrase, "drafts"));
        Assert.Equal(32, KeyOf(file, Passphrase, "drafts").Length);
    }

    [Fact]
    public void Different_labels_give_different_keys()
    {
        var file = PackageFile.SealAssessment(Sample(), Passphrase);

        Assert.NotEqual(KeyOf(file, Passphrase, "drafts"), KeyOf(file, Passphrase, "folder"));
    }

    [Fact]
    public void Another_export_with_the_same_passphrase_gives_other_keys()
    {
        // Each export has its own salt, so the keys of one exam's offline work are not the keys of the next.
        var a = PackageFile.SealAssessment(Sample(), Passphrase);
        var b = PackageFile.SealAssessment(Sample(), Passphrase);

        Assert.NotEqual(KeyOf(a, Passphrase, "drafts"), KeyOf(b, Passphrase, "drafts"));
    }

    [Fact]
    public void No_secret_is_handed_out_when_the_package_does_not_open()
    {
        var opened = PackageFile.OpenAssessment(PackageFile.SealAssessment(Sample(), Passphrase), "wrong-passphrase", out var secret);

        Assert.False(opened.Opened);
        Assert.Null(secret);
    }

    [Fact]
    public void The_payload_key_is_not_handed_out()
    {
        var file = PackageFile.SealAssessment(Sample(), Passphrase);
        PackageFile.OpenAssessment(file, Passphrase, out var secret);
        using (secret)
            Assert.Throws<ArgumentException>(() => secret!.DeriveKey("ad-astra/package/v1/payload"));
    }

    [Fact]
    public void A_disposed_secret_derives_nothing()
    {
        PackageFile.OpenAssessment(PackageFile.SealAssessment(Sample(), Passphrase), Passphrase, out var secret);
        secret!.Dispose();

        Assert.Throws<ObjectDisposedException>(() => secret.DeriveKey("drafts"));
    }
}
