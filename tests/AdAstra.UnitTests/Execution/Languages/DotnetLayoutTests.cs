using AdAstra.Execution.Languages;
using Xunit;

namespace AdAstra.UnitTests.Execution.Languages;

/// <summary>Finding the C# compiler and the reference assemblies inside a .NET install (P03-11), on a fake folder tree.</summary>
[Trait("Category", "Fast")]
public sealed class DotnetLayoutTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "adastra-tests-dotnet-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); }

    private string Dotnet => Path.Combine(_root, "dotnet.exe");

    private void Touch(string relative)
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "");
    }

    private void Sdk(string version) => Touch($@"sdk\{version}\Roslyn\bincore\csc.dll");
    private void RefPack(string version, int major, params string[] dlls) { foreach (var d in dlls) Touch($@"packs\Microsoft.NETCore.App.Ref\{version}\ref\net{major}.0\{d}"); }
    private void Runtime(string version) => Directory.CreateDirectory(Path.Combine(_root, $@"shared\Microsoft.NETCore.App\{version}"));

    [Fact]
    public void Picks_the_newest_SDKs_compiler_and_the_newest_reference_pack_with_an_installed_runtime()
    {
        Sdk("8.0.100"); Sdk("10.0.403"); Sdk("9.0.300");
        RefPack("8.0.11", 8, "System.Runtime.dll");
        RefPack("10.0.14", 10, "System.Runtime.dll", "System.Console.dll", "readme.txt");
        Runtime("8.0.11"); Runtime("10.0.14");

        var layout = DotnetLayout.Find(Dotnet);

        Assert.NotNull(layout);
        Assert.Equal(Path.Combine(_root, @"sdk\10.0.403\Roslyn\bincore\csc.dll"), layout.CscPath);
        Assert.Equal(10, layout.RuntimeMajor);
        Assert.Equal(
            [Path.Combine(_root, @"packs\Microsoft.NETCore.App.Ref\10.0.14\ref\net10.0\System.Console.dll"),
             Path.Combine(_root, @"packs\Microsoft.NETCore.App.Ref\10.0.14\ref\net10.0\System.Runtime.dll")],
            layout.References);
    }

    /// <summary>A program built against reference assemblies of a .NET version that is not installed could not start.</summary>
    [Fact]
    public void A_reference_pack_without_a_runtime_of_the_same_major_version_is_skipped()
    {
        Sdk("11.0.100-preview.1");
        RefPack("11.0.0-preview.1", 11, "System.Runtime.dll");
        RefPack("10.0.14", 10, "System.Runtime.dll");
        Runtime("10.0.14");

        var layout = DotnetLayout.Find(Dotnet);

        Assert.NotNull(layout);
        Assert.Equal(10, layout.RuntimeMajor);
        Assert.Equal(Path.Combine(_root, @"sdk\11.0.100-preview.1\Roslyn\bincore\csc.dll"), layout.CscPath);
    }

    [Fact]
    public void No_compiler_or_no_usable_reference_pack_gives_no_layout()
    {
        RefPack("10.0.14", 10, "System.Runtime.dll");
        Runtime("10.0.14");
        Assert.Null(DotnetLayout.Find(Dotnet));                     // runtime and pack but no SDK compiler

        Sdk("10.0.403");
        Directory.Delete(Path.Combine(_root, @"shared"), recursive: true);
        Assert.Null(DotnetLayout.Find(Dotnet));                     // compiler but no runtime
    }

    [Fact]
    public void A_missing_dotnet_folder_gives_no_layout_and_does_not_throw()
        => Assert.Null(DotnetLayout.Find(Path.Combine(_root, "nowhere", "dotnet.exe")));
}
