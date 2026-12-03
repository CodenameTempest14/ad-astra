using AdAstra.Application.Settings;
using AdAstra.Application.Toolchains;
using AdAstra.Execution.Toolchains;
using Xunit;

namespace AdAstra.UnitTests.Execution;

/// <summary>Detection logic against a pretend PC (P02-06): which programs exist and what they print for --version.</summary>
[Trait("Category", "Fast")]
public class ToolchainServiceTests
{
    /// <summary>A fake PC: name -> full path for the locator, and "path args" -> output for the runner.</summary>
    private sealed class FakePc : IExecutableLocator, IProcessRunner
    {
        public Dictionary<string, string> OnPath { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, ProcessResult> Outputs { get; } = new(StringComparer.OrdinalIgnoreCase);
        public List<string> Calls { get; } = [];

        public string? Find(string name) => OnPath.GetValueOrDefault(name);

        public Task<ProcessResult> RunAsync(string file, IReadOnlyList<string> args, TimeSpan timeout, CancellationToken ct = default)
        {
            var key = $"{file} {string.Join(' ', args)}";
            Calls.Add(key);
            return Task.FromResult(Outputs.GetValueOrDefault(key) ?? ProcessResult.CouldNotStart);
        }

        public FakePc Has(string name, string path, string args, string stdout = "", string stderr = "", int exit = 0)
        {
            OnPath[name] = path;
            Outputs[$"{path} {args}"] = new ProcessResult(exit, stdout, stderr, TimedOut: false, Started: true);
            return this;
        }
    }

    private static async Task<ToolchainStatus> DetectAsync(FakePc pc, string language, AppSettings? settings = null)
    {
        var all = await new ToolchainService(pc, pc, settings ?? new AppSettings()).DetectAllAsync(TestContext.Current.CancellationToken);
        return Assert.Single(all, s => s.Language == language);
    }

    [Fact]
    public async Task Reports_all_five_languages_even_when_nothing_is_installed()
    {
        var all = await new ToolchainService(new FakePc(), new FakePc(), new AppSettings()).DetectAllAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["c", "cpp", "java", "python", "csharp"], all.Select(s => s.Language));
        Assert.All(all, s => Assert.False(s.Found));
    }

    [Fact]
    public async Task Finds_gcc_with_its_version_and_path()
    {
        var pc = new FakePc().Has("gcc", @"C:\msys64\ucrt64\bin\gcc.exe", "--version", stdout: "gcc.exe (Rev3, Built by MSYS2 project) 13.2.0\nCopyright (C) 2023");

        var c = await DetectAsync(pc, "c");

        Assert.True(c.Found);
        Assert.Equal("13.2.0", c.Version);
        Assert.Equal(@"C:\msys64\ucrt64\bin\gcc.exe", c.Path);
        Assert.Null(c.Problem);
    }

    [Fact]
    public async Task Falls_back_to_clang_when_gcc_is_missing()
    {
        var pc = new FakePc().Has("clang", @"C:\LLVM\bin\clang.exe", "--version", stdout: "clang version 18.1.8\nTarget: x86_64-pc-windows-msvc");

        var c = await DetectAsync(pc, "c");

        Assert.True(c.Found);
        Assert.Equal("18.1.8", c.Version);
    }

    [Fact]
    public async Task A_missing_compiler_gets_an_actionable_message()
    {
        var cpp = await DetectAsync(new FakePc(), "cpp");

        Assert.False(cpp.Found);
        Assert.NotNull(cpp.Problem);
        Assert.Contains("C++", cpp.Problem.What);
        Assert.Contains("PATH", cpp.Problem.Fix);                 // says how to fix it
        Assert.Contains("g++", cpp.Problem.Fix + cpp.Problem.Why); // names what to install
    }

    [Fact]
    public async Task Java_needs_both_the_compiler_and_the_runtime()
    {
        var onlyJavac = new FakePc().Has("javac", @"C:\jdk\bin\javac.exe", "-version", stderr: "javac 21.0.2");

        var java = await DetectAsync(onlyJavac, "java");

        Assert.False(java.Found);
        Assert.Contains("java", java.Problem!.Why, StringComparison.OrdinalIgnoreCase);

        var both = new FakePc()
            .Has("javac", @"C:\jdk\bin\javac.exe", "-version", stderr: "javac 21.0.2")
            .Has("java", @"C:\jdk\bin\java.exe", "-version", stderr: "openjdk version \"21.0.2\" 2024-01-16");
        var ok = await DetectAsync(both, "java");

        Assert.True(ok.Found);
        Assert.Equal("21.0.2", ok.Version);                        // the compiler's version; javac prints to stderr
        Assert.Equal(@"C:\jdk\bin\javac.exe", ok.Path);
    }

    /// <summary>Carry-over #7 (P02 review): the runtime must come from the same JDK as the compiler. A different
    /// <c>java</c> earlier on the PATH (another version, or a JRE) must not make a broken JDK look complete.</summary>
    [Fact]
    public async Task Java_uses_the_runtime_next_to_the_compiler_never_another_java_on_the_PATH()
    {
        var pc = new FakePc()
            .Has("javac", @"C:\jdk21\bin\javac.exe", "-version", stderr: "javac 21.0.2")
            .Has("java", @"C:\other\bin\java.exe", "-version", stderr: "java version \"24.0.2\"");   // answers, but is not the JDK's
        // C:\jdk21\bin\java.exe is missing (does not answer).

        var java = await DetectAsync(pc, "java");

        Assert.False(java.Found);
        Assert.DoesNotContain(pc.Calls, c => c.StartsWith(@"C:\other\bin\java.exe", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Oracle installs one launcher stub as javapath\javac.exe and java.exe; each start through it costs ~50 ms
    /// (s24). javac reports its own JDK folder (java.home); the real bin folder is used when both programs answer there.</summary>
    [Fact]
    public async Task Java_behind_the_Oracle_launcher_stub_is_resolved_to_the_real_JDK_folder()
    {
        const string stub = @"C:\Program Files\Common Files\Oracle\Java\javapath\javac.exe";
        const string jdkBin = @"C:\Program Files\Java\jdk-24\bin";
        var pc = new FakePc()
            .Has("javac", stub, "-version", stderr: "javac 24.0.2")
            .Has("javac-home", stub, "-J-XshowSettings:properties -version",
                stderr: "Property settings:\n    file.encoding = UTF-8\n    java.home = C:\\Program Files\\Java\\jdk-24\n    java.version = 24.0.2\njavac 24.0.2")
            .Has("javac-real", jdkBin + @"\javac.exe", "-version", stderr: "javac 24.0.2")
            .Has("java-real", jdkBin + @"\java.exe", "-version", stderr: "java version \"24.0.2\" 2025-07-15");

        var java = await DetectAsync(pc, "java");

        Assert.True(java.Found);
        Assert.Equal(jdkBin + @"\javac.exe", java.Path);
        Assert.Equal("24.0.2", java.Version);
    }

    [Fact]
    public async Task Python_skips_the_Windows_Store_stub_and_python_2_and_takes_the_first_real_python_3()
    {
        var pc = new FakePc()
            .Has("python", @"C:\Users\x\AppData\Local\Microsoft\WindowsApps\python.exe", "--version", exit: 9009)   // Store stub
            .Has("python3", @"C:\old\python3.exe", "--version", stdout: "Python 2.7.18")
            .Has("py", @"C:\Windows\py.exe", "--version", stdout: "Python 3.12.1");

        var python = await DetectAsync(pc, "python");

        Assert.True(python.Found);
        Assert.Equal("3.12.1", python.Version);
        Assert.Equal(@"C:\Windows\py.exe", python.Path);
    }

    [Fact]
    public async Task CSharp_means_the_dotnet_SDK_not_just_the_runtime()
    {
        var noSdk = new FakePc().Has("dotnet", @"C:\dotnet\dotnet.exe", "--version", stderr: "No .NET SDKs were found.", exit: 145);

        var csharp = await DetectAsync(noSdk, "csharp");

        Assert.False(csharp.Found);
        Assert.Contains("SDK", csharp.Problem!.Fix);

        var ok = await DetectAsync(new FakePc().Has("dotnet", @"C:\dotnet\dotnet.exe", "--version", stdout: "10.0.403"), "csharp");
        Assert.True(ok.Found);
        Assert.Equal("10.0.403", ok.Version);
    }

    [Fact]
    public async Task A_settings_override_replaces_detection_and_a_wrong_override_is_named_in_the_message()
    {
        var pc = new FakePc().Has("python", @"C:\PATH\python.exe", "--version", stdout: "Python 3.9.0");
        pc.Outputs[@"D:\Tools\python.exe --version"] = new ProcessResult(0, "Python 3.13.0", "", false, true);
        var withOverride = new AppSettings { ToolchainOverrides = new Dictionary<string, string> { ["python"] = @"D:\Tools\python.exe" } };

        var used = await DetectAsync(pc, "python", withOverride);
        Assert.Equal("3.13.0", used.Version);
        Assert.Equal(@"D:\Tools\python.exe", used.Path);

        var broken = new AppSettings { ToolchainOverrides = new Dictionary<string, string> { ["python"] = @"D:\Missing\python.exe" } };
        var failed = await DetectAsync(pc, "python", broken);
        Assert.False(failed.Found);                                // does NOT silently fall back to PATH: the override is a deliberate choice
        Assert.Contains(@"D:\Missing\python.exe", failed.Problem!.Why);
        Assert.Contains("settings.json", failed.Problem.Fix);
    }

    [Fact]
    public async Task A_program_that_hangs_is_reported_not_waited_for_forever()
    {
        var pc = new FakePc();
        pc.OnPath["gcc"] = @"C:\bad\gcc.exe";
        pc.Outputs[@"C:\bad\gcc.exe --version"] = new ProcessResult(-1, "", "", TimedOut: true, Started: true);

        var c = await DetectAsync(pc, "c");

        Assert.False(c.Found);
        Assert.Contains("did not answer", c.Problem!.Why, StringComparison.OrdinalIgnoreCase);
    }
}
