namespace AdAstra.Execution.Languages;

/// <summary>
/// Where the C# compiler and the reference assemblies are inside a .NET install (P03-11). The layout has been the same
/// since .NET Core 3: <c>sdk\&lt;version&gt;\Roslyn\bincore\csc.dll</c>, <c>packs\Microsoft.NETCore.App.Ref\&lt;version&gt;\ref\net&lt;major&gt;.0\*.dll</c>
/// and the runtimes in <c>shared\Microsoft.NETCore.App\&lt;version&gt;</c>.
/// </summary>
/// <param name="CscPath">The SDK's C# compiler (run on the dotnet host).</param>
/// <param name="References">Every reference assembly of the chosen pack, sorted.</param>
/// <param name="RuntimeMajor">Major version of the pack; a runtime of this major version is installed.</param>
public sealed record DotnetLayout(string CscPath, IReadOnlyList<string> References, int RuntimeMajor)
{
    private const string RefPacks = @"packs\Microsoft.NETCore.App.Ref";
    private const string Runtimes = @"shared\Microsoft.NETCore.App";

    /// <summary>
    /// The newest SDK's compiler and the newest reference pack whose major version also has an installed runtime (a program
    /// built against a version that is not installed could not start). Null when either is missing; never throws.
    /// </summary>
    public static DotnetLayout? Find(string dotnetExe)
    {
        try
        {
            var root = Path.GetDirectoryName(dotnetExe);
            if (root is null || !Directory.Exists(root)) return null;

            var csc = NewestFirst(Path.Combine(root, "sdk"))
                .Select(sdk => Path.Combine(sdk.Folder, "Roslyn", "bincore", "csc.dll"))
                .FirstOrDefault(File.Exists);
            if (csc is null) return null;

            var runtimeMajors = NewestFirst(Path.Combine(root, Runtimes)).Select(r => r.Version.Major).ToHashSet();
            foreach (var pack in NewestFirst(Path.Combine(root, RefPacks)))
            {
                var major = pack.Version.Major;
                var refFolder = Path.Combine(pack.Folder, "ref", $"net{major}.0");
                if (!runtimeMajors.Contains(major) || !Directory.Exists(refFolder)) continue;

                var references = Directory.GetFiles(refFolder, "*.dll").Order(StringComparer.Ordinal).ToArray();
                if (references.Length > 0) return new DotnetLayout(csc, references, major);
            }
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // Folder names are versions, some with a pre-release tail ("11.0.100-preview.1"): newest first, a release before a
    // pre-release of the same number. Folders that are not versions are ignored.
    private static IEnumerable<(string Folder, Version Version)> NewestFirst(string parent)
    {
        if (!Directory.Exists(parent)) return [];
        return Directory.GetDirectories(parent)
            .Select(folder =>
            {
                var name = Path.GetFileName(folder);
                var dash = name.IndexOf('-', StringComparison.Ordinal);
                return (Folder: folder, Release: dash < 0, Parsed: Version.TryParse(dash < 0 ? name : name[..dash], out var v) ? v : null);
            })
            .Where(x => x.Parsed is not null)
            .OrderByDescending(x => x.Parsed).ThenByDescending(x => x.Release)
            .Select(x => (x.Folder, x.Parsed!))
            .ToList();
    }
}
