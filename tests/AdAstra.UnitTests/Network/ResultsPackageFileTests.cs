using System.IO.Compression;
using System.Security.Cryptography;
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
/// P06-18 (s115, D-050; owner's answer (c), s114): the results package file a lab PC writes for the teacher's PC. The same
/// zip as the assessment package (<c>manifest.json</c> + <c>payload.bin</c>, the exact manifest bytes bound as associated
/// data), kind <c>results</c>. Its key comes from the SAME passphrase: the manifest copies the assessment package's salt and
/// iteration count, so the teacher types the class passphrase and the teacher's PC stores no new secret. The key is HKDF of
/// the package key with the label <c>ad-astra/package/v1/results</c> and the results id, so each results file has its own.
/// "Signed" is the AES-GCM tag: a MAC under a key only someone with the passphrase can derive.
/// Not <c>Fast</c>: every open derives a key at the full PBKDF2 count.
/// </summary>
public sealed class ResultsPackageFileTests
{
    private const string Passphrase = "lab-room-3-friday";
    private static readonly DateTime T0 = new(2026, 12, 18, 1, 0, 0, DateTimeKind.Utc);

    private static AssessmentPackage Assessment() => new(
        Guid.NewGuid(), T0.AddDays(-1), 7, 3, "CS101 BSIT-1A", "Loops quiz", "Answer both.", AssessmentMode.Exam,
        T0, T0.AddHours(2), 60, 3, 10,
        [
            new AttemptQuestion(1, 5m, "Sum", "python", "<p>Add.</p>", "# start",
                new StudentTestView([new StudentTestCase(1, "1 2", "3", "Exact", ComparisonKind.Exact, 0, 0)], 2)),
        ]);

    private static ResultsPackage Results(AssessmentPackage a, Guid? resultsId = null) => new(
        resultsId ?? Guid.NewGuid(), a.PackageId, a.AssessmentId, a.SectionId, "LAB-07", T0.AddHours(3),
        [
            new OfflineAttemptResult("jdoe", T0.AddMinutes(5), T0.AddMinutes(65),
                [new OfflineDraft(1, "print(sum_of_jdoe)")],
                [
                    new OfflineSubmission(1, 1, "print(first_press_of_jdoe)", Guid.NewGuid(), T0.AddMinutes(20)),
                    new OfflineSubmission(2, 1, "print(second_press_of_jdoe)", Guid.NewGuid(), T0.AddMinutes(30)),
                ]),
            new OfflineAttemptResult("mreyes", null, null, [], [new OfflineSubmission(1, 1, "print(mreyes)", Guid.NewGuid(), T0.AddMinutes(9))]),
        ]);

    /// <summary>What the lab PC does: open the teacher's package, then seal its results with the package's secret.</summary>
    private static byte[] SealOnLabPc(byte[] assessmentFile, ResultsPackage results)
    {
        var opened = PackageFile.OpenAssessment(assessmentFile, Passphrase, out var secret);
        Assert.True(opened.Opened, opened.Error?.ToString());
        using (secret)
            return PackageFile.SealResults(results, secret!);
    }

    private static string Json(object value) => JsonSerializer.Serialize(value, value.GetType(), JsonSerializerOptions.Web);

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

    private static byte[] Zip(byte[] manifest, byte[] payload)
    {
        using var m = new MemoryStream();
        using (var zip = new ZipArchive(m, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (name, bytes) in new[] { ("manifest.json", manifest), ("payload.bin", payload) })
            {
                using var s = zip.CreateEntry(name, CompressionLevel.NoCompression).Open();
                s.Write(bytes);
            }
        return m.ToArray();
    }

    private static JsonObject Manifest(byte[] file) => JsonNode.Parse(Entries(file).Manifest)!.AsObject();

    private static byte[] WithManifest(byte[] file, Action<JsonObject> edit)
    {
        var (manifest, payload) = Entries(file);
        var json = JsonNode.Parse(manifest)!.AsObject();
        edit(json);
        return Zip(Encoding.UTF8.GetBytes(json.ToJsonString()), payload);
    }

    // ---- sealing and opening ------------------------------------------------------------------------------

    [Fact]
    public void Results_sealed_on_the_lab_pc_open_on_the_teachers_pc_with_the_passphrase_alone()
    {
        var assessment = Assessment();
        var results = Results(assessment);

        var opened = PackageFile.OpenResults(SealOnLabPc(PackageFile.SealAssessment(assessment, Passphrase), results), Passphrase);

        Assert.True(opened.Opened, opened.Error?.ToString());
        Assert.Equal(Json(results), Json(opened.Content!));
        Assert.Equal(DateTimeKind.Utc, opened.Content!.ExportedUtc.Kind);
        Assert.Equal(DateTimeKind.Utc, opened.Content.Attempts[0].StartedUtc!.Value.Kind);
        Assert.Equal(DateTimeKind.Utc, opened.Content.Attempts[0].Submissions[0].SubmittedUtc.Kind);
    }

    [Fact]
    public void The_manifest_names_the_results_and_its_assessment_package_and_reuses_the_assessment_salt()
    {
        var assessment = Assessment();
        var assessmentFile = PackageFile.SealAssessment(assessment, Passphrase);
        var results = Results(assessment);

        var manifest = Manifest(SealOnLabPc(assessmentFile, results));
        var from = Manifest(assessmentFile);

        Assert.Equal("ad-astra-package", (string?)manifest["format"]);
        Assert.Equal(1, (int?)manifest["version"]);
        Assert.Equal("results", (string?)manifest["kind"]);
        Assert.Equal(results.ResultsId.ToString("D"), (string?)manifest["packageId"]);
        Assert.Equal(assessment.PackageId.ToString("D"), (string?)manifest["assessmentPackageId"]);
        Assert.Equal("PBKDF2-SHA256", (string?)manifest["kdf"]);
        Assert.Equal((string?)from["salt"], (string?)manifest["salt"]);
        Assert.Equal((int?)from["iterations"], (int?)manifest["iterations"]);
        Assert.Equal("AES-256-GCM", (string?)manifest["cipher"]);
        Assert.NotEqual((string?)from["nonce"], (string?)manifest["nonce"]);
    }

    [Fact]
    public void Nothing_of_the_results_is_readable_in_the_file_without_the_passphrase()
    {
        var assessment = Assessment();
        var file = SealOnLabPc(PackageFile.SealAssessment(assessment, Passphrase), Results(assessment));

        var text = Encoding.UTF8.GetString(file) + Encoding.Unicode.GetString(file);
        foreach (var secret in new[] { "jdoe", "mreyes", "first_press", "sum_of_jdoe", "LAB-07" })
            Assert.DoesNotContain(secret, text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void The_key_is_the_package_key_expanded_with_the_results_label_and_the_results_id()
    {
        var assessment = Assessment();
        var assessmentFile = PackageFile.SealAssessment(assessment, Passphrase);
        var results = Results(assessment);
        var (manifest, payload) = Entries(SealOnLabPc(assessmentFile, results));
        var nonce = Convert.FromBase64String((string)JsonNode.Parse(manifest)!["nonce"]!);

        PackageFile.OpenAssessment(assessmentFile, Passphrase, out var secret);
        using (secret)
        {
            Assert.True(Decrypts(secret!.DeriveKey("ad-astra/package/v1/results\0" + results.ResultsId.ToString("D"))));
            Assert.False(Decrypts(secret.DeriveKey("ad-astra/package/v1/results")));   // one key per results file
        }

        bool Decrypts(byte[] key)
        {
            using var aes = new AesGcm(key, 16);
            var plain = new byte[payload.Length - 16];
            try
            {
                aes.Decrypt(nonce, payload.AsSpan(16), payload.AsSpan(0, 16), plain, manifest);
                return true;
            }
            catch (AuthenticationTagMismatchException)
            {
                return false;
            }
        }
    }

    [Fact]
    public void Two_exports_give_different_files_that_both_open()
    {
        var assessment = Assessment();
        var assessmentFile = PackageFile.SealAssessment(assessment, Passphrase);

        var a = SealOnLabPc(assessmentFile, Results(assessment));
        var b = SealOnLabPc(assessmentFile, Results(assessment));

        Assert.NotEqual(a, b);
        Assert.True(PackageFile.OpenResults(a, Passphrase).Opened);
        Assert.True(PackageFile.OpenResults(b, Passphrase).Opened);
    }

    [Fact]
    public void Results_cannot_be_sealed_with_the_secret_of_another_assessment_package()
    {
        var assessment = Assessment();
        var other = PackageFile.SealAssessment(Assessment(), Passphrase);

        Assert.Throws<ArgumentException>(() => SealOnLabPc(other, Results(assessment)));
    }

    // ---- refusals -----------------------------------------------------------------------------------------

    [Fact]
    public void A_wrong_passphrase_does_not_open_results()
    {
        var assessment = Assessment();
        var file = SealOnLabPc(PackageFile.SealAssessment(assessment, Passphrase), Results(assessment));

        var opened = PackageFile.OpenResults(file, "another-passphrase");

        Assert.Equal(PackageOpenError.WrongPassphraseOrDamaged, opened.Error);
        Assert.Null(opened.Content);
    }

    [Fact]
    public void An_assessment_package_is_not_taken_for_results_nor_results_for_an_assessment_package()
    {
        var assessment = Assessment();
        var assessmentFile = PackageFile.SealAssessment(assessment, Passphrase);
        var resultsFile = SealOnLabPc(assessmentFile, Results(assessment));

        Assert.Equal(PackageOpenError.WrongKind, PackageFile.OpenResults(assessmentFile, Passphrase).Error);
        Assert.Equal(PackageOpenError.WrongKind, PackageFile.OpenAssessment(resultsFile, Passphrase).Error);
    }

    [Fact]
    public void A_results_file_relabelled_as_an_assessment_package_does_not_open()
    {
        // The kind is bound: changing it lets the file past the kind check, then the tag refuses it.
        var assessment = Assessment();
        var file = SealOnLabPc(PackageFile.SealAssessment(assessment, Passphrase), Results(assessment));

        var relabelled = WithManifest(file, m => m["kind"] = "assessment");

        Assert.Equal(PackageOpenError.WrongPassphraseOrDamaged, PackageFile.OpenAssessment(relabelled, Passphrase).Error);
    }

    [Fact]
    public void A_manifest_naming_another_assessment_package_does_not_open()
    {
        var assessment = Assessment();
        var file = SealOnLabPc(PackageFile.SealAssessment(assessment, Passphrase), Results(assessment));

        var edited = WithManifest(file, m => m["assessmentPackageId"] = Guid.NewGuid().ToString("D"));

        Assert.Equal(PackageOpenError.WrongPassphraseOrDamaged, PackageFile.OpenResults(edited, Passphrase).Error);
    }

    [Fact]
    public void A_manifest_naming_another_results_id_does_not_open()
    {
        var assessment = Assessment();
        var file = SealOnLabPc(PackageFile.SealAssessment(assessment, Passphrase), Results(assessment));

        var edited = WithManifest(file, m => m["packageId"] = Guid.NewGuid().ToString("D"));

        Assert.Equal(PackageOpenError.WrongPassphraseOrDamaged, PackageFile.OpenResults(edited, Passphrase).Error);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-a-guid")]
    public void A_results_manifest_without_a_readable_assessment_package_id_is_not_a_package(string? value)
    {
        var assessment = Assessment();
        var file = SealOnLabPc(PackageFile.SealAssessment(assessment, Passphrase), Results(assessment));

        var edited = WithManifest(file, m =>
        {
            if (value is null) m.Remove("assessmentPackageId");
            else m["assessmentPackageId"] = value;
        });

        Assert.Equal(PackageOpenError.NotAPackage, PackageFile.OpenResults(edited, Passphrase).Error);
    }

    [Fact]
    public void One_changed_byte_of_the_payload_does_not_open()
    {
        var assessment = Assessment();
        var file = SealOnLabPc(PackageFile.SealAssessment(assessment, Passphrase), Results(assessment));
        var (manifest, payload) = Entries(file);
        payload[^1] ^= 0x01;

        Assert.Equal(PackageOpenError.WrongPassphraseOrDamaged, PackageFile.OpenResults(Zip(manifest, payload), Passphrase).Error);
    }

    [Fact]
    public void A_results_file_over_the_size_cap_is_refused_before_it_is_read()
    {
        Assert.Equal(PackageOpenError.TooLarge, PackageFile.OpenResults(new byte[PackageFile.MaxFileBytes + 1], Passphrase).Error);
    }
}
