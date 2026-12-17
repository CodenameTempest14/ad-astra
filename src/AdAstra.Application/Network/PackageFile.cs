using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AdAstra.Application.Network;

/// <summary>Why a package file did not open. A wrong passphrase and an edited byte give the same answer on purpose.</summary>
public enum PackageOpenError
{
    /// <summary>Not a zip, or not the two entries and manifest an Ad Astra package has.</summary>
    NotAPackage,

    /// <summary>A package of a format version this app does not read.</summary>
    UnsupportedVersion,

    /// <summary>A real package, but of another kind (e.g. a results package where an assessment package was expected).</summary>
    WrongKind,

    /// <summary>The file is larger than any package this app writes.</summary>
    TooLarge,

    /// <summary>The passphrase is wrong, or a byte of the manifest or payload was changed. The two cannot be told apart.</summary>
    WrongPassphraseOrDamaged,
}

/// <summary>The outcome of opening a package: its contents, or why it did not open.</summary>
public sealed record PackageOpenResult<T>(T? Content, PackageOpenError? Error) where T : class
{
    public bool Opened => Error is null;

    internal static PackageOpenResult<T> Refused(PackageOpenError error) => new(null, error);
}

/// <summary>
/// The USB package file (F-PLT-03, D-050; P06-16, s113). A zip with exactly two entries:
/// <list type="bullet">
/// <item><c>manifest.json</c>, readable without the passphrase: format, version, kind, package id, the key derivation
/// (PBKDF2-SHA256, iteration count, 16-byte salt) and the cipher (AES-256-GCM, 12-byte nonce). Nothing of the exam.</item>
/// <item><c>payload.bin</c>: the 16-byte GCM tag, then the ciphertext of the contents as JSON.</item>
/// </list>
/// The EXACT manifest bytes are the associated data, so changing any byte of either entry (the kind, the package id, the
/// iteration count, a space) makes the package refuse to open. The key comes from the passphrase the teacher chooses
/// (Unicode NFC first, so the same word typed on another keyboard gives the same key) and is never stored anywhere.
/// <para>Opening checks the cheap things first (size, zip shape, manifest fields, iteration bounds) and derives the key
/// only for a file that could be a package, so a crafted iteration count cannot hang the lab PC. A wrong passphrase and a
/// damaged file give the same answer: AES-GCM cannot tell them apart, and saying which would not help anyone honest.</para>
/// <para>Honest limit (D-050): the secrecy is only as strong as the passphrase. The 600,000 iterations (OWASP's figure for
/// PBKDF2-HMAC-SHA256, as for passwords, D-037) slow guessing; they do not save a short or common word.</para>
/// </summary>
public static class PackageFile
{
    /// <summary>PBKDF2 iterations written into every package, and the lowest a package may name.</summary>
    public const int Iterations = 600_000;

    /// <summary>The highest iteration count a package may name; above it the file is refused before any key is derived.</summary>
    public const int MaxIterations = 10_000_000;

    /// <summary>The fewest characters a passphrase must have, leading and trailing spaces not counted.</summary>
    public const int MinPassphraseLength = 10;

    /// <summary>No package this app writes comes near this; a larger file is refused unread.</summary>
    public const int MaxFileBytes = 32 * 1024 * 1024;

    internal const string Format = "ad-astra-package";
    internal const int Version = 1;
    internal const string ManifestEntry = "manifest.json";
    internal const string PayloadEntry = "payload.bin";
    internal const string AssessmentKind = "assessment";
    private const string Kdf = "PBKDF2-SHA256";
    private const string Cipher = "AES-256-GCM";
    private const int SaltBytes = 16;
    private const int KeyBytes = 32;
    private const int NonceBytes = 12;
    private const int TagBytes = 16;
    private const int MaxManifestBytes = 4 * 1024;

    /// <summary>The HKDF label of the key that encrypts <c>payload.bin</c>.</summary>
    internal const string PayloadLabel = "ad-astra/package/v1/payload";

    internal const string ResultsKind = "results";

    /// <summary>The HKDF label of a results file's key, followed by a zero byte and the results id (P06-18, s115).</summary>
    internal const string ResultsLabel = "ad-astra/package/v1/results";

    /// <summary>True when the passphrase is long enough to seal with (<see cref="MinPassphraseLength"/>).</summary>
    public static bool PassphraseLongEnough(string? passphrase) => (passphrase?.Trim().Length ?? 0) >= MinPassphraseLength;

    /// <summary>Encrypts an assessment package. Every call makes a new salt and nonce.</summary>
    /// <exception cref="ArgumentException">The passphrase is shorter than <see cref="MinPassphraseLength"/>.</exception>
    public static byte[] SealAssessment(AssessmentPackage content, string passphrase)
    {
        ArgumentNullException.ThrowIfNull(content);
        return Seal(AssessmentKind, content.PackageId, JsonSerializer.SerializeToUtf8Bytes(content, JsonSerializerOptions.Web), passphrase);
    }

    /// <summary>Opens an assessment package; never throws for a bad file or passphrase.</summary>
    public static PackageOpenResult<AssessmentPackage> OpenAssessment(byte[] file, string passphrase)
    {
        var result = OpenAssessment(file, passphrase, out var secret);
        secret?.Dispose();
        return result;
    }

    /// <summary>
    /// Opens an assessment package and hands back its <see cref="PackageSecret"/> as well (P06-17): the lab PC derives
    /// the keys of the student's offline work from it. <paramref name="secret"/> is null whenever the package did not
    /// open; the caller disposes it.
    /// </summary>
    public static PackageOpenResult<AssessmentPackage> OpenAssessment(byte[] file, string passphrase, out PackageSecret? secret)
    {
        secret = null;
        var (plain, header, master, error) = Open(AssessmentKind, file, passphrase);
        if (error is { } e) return PackageOpenResult<AssessmentPackage>.Refused(e);
        var keep = new PackageSecret(master!, header!.PackageId, header.Salt!, header.Iterations);
        try
        {
            var content = JsonSerializer.Deserialize<AssessmentPackage>(plain!, JsonSerializerOptions.Web);
            // The payload was encrypted by whoever knew the passphrase; its own id must still match the bound manifest.
            if (content is null || content.PackageId != header.PackageId || content.Questions is null)
                return PackageOpenResult<AssessmentPackage>.Refused(PackageOpenError.WrongPassphraseOrDamaged);
            (secret, keep) = (keep, null);
            return new PackageOpenResult<AssessmentPackage>(content, null);
        }
        catch (JsonException)
        {
            return PackageOpenResult<AssessmentPackage>.Refused(PackageOpenError.WrongPassphraseOrDamaged);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
            keep?.Dispose();
        }
    }

    /// <summary>
    /// Encrypts a lab PC's results package (P06-18, s115) with the secret of the assessment package the exam came from.
    /// The manifest copies that package's salt and iteration count, so the teacher's PC opens it with the class passphrase
    /// alone (owner's answer (c), s114: no new secret to keep). The key is the package key expanded with
    /// <see cref="ResultsLabel"/> and the results id, so every results file has a key of its own. The AES-GCM tag is the
    /// signature: only someone who knows the passphrase can make a file that opens (D-050; honest limit: every student in
    /// the class knows it, so the teacher's review stays the control).
    /// </summary>
    /// <exception cref="ArgumentException">The results name another assessment package than the secret came from.</exception>
    public static byte[] SealResults(ResultsPackage content, PackageSecret secret)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(secret);
        if (content.AssessmentPackageId != secret.PackageId)
            throw new ArgumentException("The results belong to another assessment package than this secret.", nameof(content));
        return Seal(ResultsKind, content.ResultsId, content.AssessmentPackageId,
            JsonSerializer.SerializeToUtf8Bytes(content, JsonSerializerOptions.Web),
            secret.Master, secret.Salt, secret.Iterations, ResultsLabelOf(content.ResultsId));
    }

    /// <summary>Opens a results package with the class passphrase; never throws for a bad file or passphrase.</summary>
    public static PackageOpenResult<ResultsPackage> OpenResults(byte[] file, string passphrase)
    {
        var (plain, header, master, error) = Open(ResultsKind, file, passphrase);
        if (error is { } e) return PackageOpenResult<ResultsPackage>.Refused(e);
        try
        {
            var content = JsonSerializer.Deserialize<ResultsPackage>(plain!, JsonSerializerOptions.Web);
            // Second guard, as for the assessment package: the contents must name what the bound manifest names.
            if (content is null || content.ResultsId != header!.PackageId || content.AssessmentPackageId != header.AssessmentPackageId
                || content.Attempts is null)
                return PackageOpenResult<ResultsPackage>.Refused(PackageOpenError.WrongPassphraseOrDamaged);
            return new PackageOpenResult<ResultsPackage>(content, null);
        }
        catch (JsonException)
        {
            return PackageOpenResult<ResultsPackage>.Refused(PackageOpenError.WrongPassphraseOrDamaged);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
            CryptographicOperations.ZeroMemory(master);
        }
    }

    /// <summary>The HKDF label of one results file's key: <see cref="ResultsLabel"/>, a zero byte, the results id.</summary>
    private static string ResultsLabelOf(Guid resultsId) => ResultsLabel + "\0" + resultsId.ToString("D");

    private static string LabelOf(string kind, Guid packageId) => kind == AssessmentKind ? PayloadLabel : ResultsLabelOf(packageId);

    private static byte[] Seal(string kind, Guid packageId, byte[] plain, string passphrase)
    {
        if (!PassphraseLongEnough(passphrase))
            throw new ArgumentException($"The passphrase must have at least {MinPassphraseLength} characters.", nameof(passphrase));

        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var master = DeriveMaster(passphrase, salt, Iterations);
        try
        {
            return Seal(kind, packageId, null, plain, master, salt, Iterations, LabelOf(kind, packageId));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(master);
        }
    }

    private static byte[] Seal(string kind, Guid packageId, Guid? assessmentPackageId, byte[] plain, byte[] master, byte[] salt,
        int iterations, string label)
    {
        var nonce = RandomNumberGenerator.GetBytes(NonceBytes);
        var fields = new JsonObject
        {
            ["format"] = Format,
            ["version"] = Version,
            ["kind"] = kind,
            ["packageId"] = packageId.ToString("D"),
        };
        if (assessmentPackageId is { } from) fields["assessmentPackageId"] = from.ToString("D");
        fields["kdf"] = Kdf;
        fields["iterations"] = iterations;
        fields["salt"] = Convert.ToBase64String(salt);
        fields["cipher"] = Cipher;
        fields["nonce"] = Convert.ToBase64String(nonce);
        var manifest = Encoding.UTF8.GetBytes(fields.ToJsonString());

        var payload = new byte[TagBytes + plain.Length];
        var key = PackageSecret.Expand(master, label);
        try
        {
            using var aes = new AesGcm(key, TagBytes);
            aes.Encrypt(nonce, plain, payload.AsSpan(TagBytes), payload.AsSpan(0, TagBytes), manifest);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(plain);
        }

        using var file = new MemoryStream();
        using (var zip = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
        {
            Write(zip, ManifestEntry, manifest);
            Write(zip, PayloadEntry, payload);   // ciphertext does not compress
        }
        return file.ToArray();
    }

    private static void Write(ZipArchive zip, string name, byte[] bytes)
    {
        using var s = zip.CreateEntry(name, CompressionLevel.NoCompression).Open();
        s.Write(bytes);
    }

    private static (byte[]? Plain, Header? Header, byte[]? Master, PackageOpenError? Error) Open(string kind, byte[] file, string passphrase)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (file.Length > MaxFileBytes) return (null, null, null, PackageOpenError.TooLarge);

        byte[] manifest, payload;
        try
        {
            using var zip = new ZipArchive(new MemoryStream(file, writable: false), ZipArchiveMode.Read);
            if (zip.Entries.Count != 2) return (null, null, null, PackageOpenError.NotAPackage);
            var m = zip.GetEntry(ManifestEntry);
            var p = zip.GetEntry(PayloadEntry);
            if (m is null || p is null) return (null, null, null, PackageOpenError.NotAPackage);
            var manifestRead = ReadBounded(m, MaxManifestBytes);
            var payloadRead = ReadBounded(p, MaxFileBytes);
            if (manifestRead is null || payloadRead is null) return (null, null, null, PackageOpenError.NotAPackage);
            (manifest, payload) = (manifestRead, payloadRead);
        }
        catch (Exception e) when (e is InvalidDataException or IOException or NotSupportedException)
        {
            return (null, null, null, PackageOpenError.NotAPackage);
        }

        var header = ReadManifest(manifest);
        if (header.Error is { } refused) return (null, null, null, refused);
        if (header.Kind != kind) return (null, null, null, PackageOpenError.WrongKind);
        // A results package names the assessment package it answers (P06-18); without it, it is not one.
        if (kind == ResultsKind && header.AssessmentPackageId is null) return (null, null, null, PackageOpenError.NotAPackage);
        if (payload.Length < TagBytes) return (null, null, null, PackageOpenError.NotAPackage);

        var plain = new byte[payload.Length - TagBytes];
        var master = DeriveMaster(passphrase ?? "", header.Salt!, header.Iterations);
        var key = PackageSecret.Expand(master, LabelOf(kind, header.PackageId));
        try
        {
            using var aes = new AesGcm(key, TagBytes);
            aes.Decrypt(header.Nonce!, payload.AsSpan(TagBytes), payload.AsSpan(0, TagBytes), plain, manifest);
            return (plain, header, master, null);
        }
        catch (AuthenticationTagMismatchException)
        {
            CryptographicOperations.ZeroMemory(master);
            return (null, null, null, PackageOpenError.WrongPassphraseOrDamaged);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    /// <summary>Reads an entry, never more than <paramref name="max"/> bytes whatever the zip says; null when it is longer.</summary>
    private static byte[]? ReadBounded(ZipArchiveEntry entry, int max)
    {
        using var s = entry.Open();
        using var m = new MemoryStream();
        var buffer = new byte[81920];
        int n;
        while ((n = s.Read(buffer, 0, buffer.Length)) > 0)
        {
            if (m.Length + n > max) return null;
            m.Write(buffer, 0, n);
        }
        return m.ToArray();
    }

    private sealed record Header(string? Kind, Guid PackageId, Guid? AssessmentPackageId, int Iterations, byte[]? Salt, byte[]? Nonce,
        PackageOpenError? Error);

    private static Header ReadManifest(byte[] manifest)
    {
        static Header No(PackageOpenError e) => new(null, default, null, 0, null, null, e);
        try
        {
            using var doc = JsonDocument.Parse(manifest);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || Text(root, "format") != Format) return No(PackageOpenError.NotAPackage);
            if (!root.TryGetProperty("version", out var v) || v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out var version))
                return No(PackageOpenError.NotAPackage);
            if (version != Version) return No(PackageOpenError.UnsupportedVersion);
            if (Text(root, "kdf") != Kdf || Text(root, "cipher") != Cipher) return No(PackageOpenError.NotAPackage);
            if (!Guid.TryParseExact(Text(root, "packageId"), "D", out var packageId)) return No(PackageOpenError.NotAPackage);
            if (!root.TryGetProperty("iterations", out var i) || i.ValueKind != JsonValueKind.Number || !i.TryGetInt32(out var iterations)
                || iterations < Iterations || iterations > MaxIterations)
                return No(PackageOpenError.NotAPackage);
            var salt = Bytes(Text(root, "salt"));
            var nonce = Bytes(Text(root, "nonce"));
            if (salt?.Length != SaltBytes || nonce?.Length != NonceBytes) return No(PackageOpenError.NotAPackage);
            var kind = Text(root, "kind");
            if (string.IsNullOrEmpty(kind)) return No(PackageOpenError.NotAPackage);
            Guid? from = Guid.TryParseExact(Text(root, "assessmentPackageId"), "D", out var id) ? id : null;
            return new Header(kind, packageId, from, iterations, salt, nonce, null);
        }
        catch (JsonException)
        {
            return No(PackageOpenError.NotAPackage);
        }

        static string? Text(JsonElement root, string name) =>
            root.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;

        static byte[]? Bytes(string? base64)
        {
            if (base64 is null) return null;
            try { return Convert.FromBase64String(base64); }
            catch (FormatException) { return null; }
        }
    }

    private static byte[] DeriveMaster(string passphrase, byte[] salt, int iterations)
    {
        var bytes = Encoding.UTF8.GetBytes(passphrase.Normalize(NormalizationForm.FormC));
        try
        {
            return Rfc2898DeriveBytes.Pbkdf2(bytes, salt, iterations, HashAlgorithmName.SHA256, KeyBytes);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }
}

/// <summary>
/// The key a package's passphrase gives (PBKDF2-SHA256 over the manifest's salt), kept only in memory (P06-17, s114). It
/// never encrypts anything itself: every key in use is derived from it with HKDF-SHA256 and a label of its own (RFC 5869,
/// expand step; the PBKDF2 output is already a uniform key, so the extract step adds nothing). One label gives the
/// payload key; the lab PC derives the keys of a student's offline work with others. Different labels give independent
/// keys, so no key is ever used for two jobs. Dispose clears it.
/// </summary>
public sealed class PackageSecret : IDisposable
{
    private readonly byte[] _master;
    private bool _disposed;

    internal PackageSecret(byte[] master, Guid packageId, byte[] salt, int iterations)
    {
        _master = master;
        PackageId = packageId;
        Salt = salt;
        Iterations = iterations;
    }

    /// <summary>The assessment package this secret opened (P06-18: its results name it).</summary>
    public Guid PackageId { get; }

    /// <summary>The package's salt and iteration count: public in its manifest, copied into its results packages' manifests.</summary>
    internal byte[] Salt { get; }

    internal int Iterations { get; }

    /// <summary>The PBKDF2 key itself, for sealing results inside this assembly; never handed out.</summary>
    internal byte[] Master
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _master;
        }
    }

    /// <summary>A 32-byte key for one use, named by <paramref name="label"/>. The caller clears it when done.</summary>
    public byte[] DeriveKey(string label)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrEmpty(label);
        if (label == PackageFile.PayloadLabel)
            throw new ArgumentException("The payload key is not handed out.", nameof(label));
        return Expand(_master, label);
    }

    internal static byte[] Expand(byte[] master, string label) =>
        HKDF.Expand(HashAlgorithmName.SHA256, master, 32, Encoding.UTF8.GetBytes(label));

    public void Dispose()
    {
        if (_disposed) return;
        CryptographicOperations.ZeroMemory(_master);
        _disposed = true;
    }
}
