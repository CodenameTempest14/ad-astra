using AdAstra.Application.Execution;
using AdAstra.Application.Settings;
using AdAstra.Execution.Languages;
using AdAstra.Execution.Running;
using AdAstra.Execution.Toolchains;
using Xunit;

namespace AdAstra.IntegrationTests.Execution;

/// <summary>
/// P03-F01, acceptance for F-PLT-01 "Five languages via adapters; per-language limits" (FEATURES.md), at engine level: one
/// engine holding all five adapters (as the app will register it), the real toolchains on this PC. The per-language matrices
/// (CMatrixTests … CSharpMatrixTests) cover each language in depth; this test checks the feature as a whole. The teacher
/// screen that sets limits per language is P05.
/// </summary>
[Trait("Category", "Integration")]
public sealed class FivePlatformAcceptanceTests : IDisposable
{
    private readonly string _runsRoot = Path.Combine(Path.GetTempPath(), "adastra-it-f01-" + Guid.NewGuid().ToString("N"));
    private readonly ICodeExecutor _engine;

    public FivePlatformAcceptanceTests()
        => _engine = new LanguageExecutor(new ToolchainService(new PathExecutableLocator(), new SystemProcessRunner(), new AppSettings()),
            new UntrustedProcessRunner(), [new CAdapter(), new CppAdapter(), new JavaAdapter(), new PythonAdapter(), new CSharpAdapter()], _runsRoot);

    public void Dispose() { if (Directory.Exists(_runsRoot)) Directory.Delete(_runsRoot, recursive: true); }

    private static readonly ExecutionLimits Base = new(TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(10), 64 * 1024, 512L * 1024 * 1024);

    // Reads one line from standard input and prints "hello <line>".
    private static readonly Dictionary<string, string> Echo = new()
    {
        ["c"] = "#include <stdio.h>\nint main(void){char s[64];scanf(\"%63s\",s);printf(\"hello %s\\n\",s);return 0;}\n",
        ["cpp"] = "#include <iostream>\n#include <string>\nint main(){std::string s;std::cin>>s;std::cout<<\"hello \"<<s<<\"\\n\";}\n",
        ["java"] = "public class Main{public static void main(String[] a){var s=new java.util.Scanner(System.in).next();System.out.println(\"hello \"+s);}}\n",
        ["python"] = "print('hello ' + input())\n",
        ["csharp"] = "Console.WriteLine(\"hello \" + Console.ReadLine());\n",
    };

    // Prints lines of 48 'x' forever.
    private static readonly Dictionary<string, string> Flood = new()
    {
        ["c"] = "#include <stdio.h>\nint main(void){for(;;)puts(\"xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx\");}\n",
        ["cpp"] = "#include <iostream>\nint main(){for(;;)std::cout<<\"xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx\\n\";}\n",
        ["java"] = "public class Main{public static void main(String[] a){for(;;)System.out.println(\"xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx\");}}\n",
        ["python"] = "while True: print('xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx')\n",
        ["csharp"] = "while (true) Console.WriteLine(\"xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx\");\n",
    };

    private static string Why(ExecutionResult r) => $"{r.Outcome}: {r.InternalMessage} | {r.CompileOutput} | {r.StdErr}";

    [Fact]
    public async Task One_engine_runs_all_five_languages_through_their_adapters()
    {
        var ct = TestContext.Current.CancellationToken;
        var results = await Task.WhenAll(Echo.Select(async kv =>
            (Lang: kv.Key, R: await _engine.ExecuteAsync(new ExecutionRequest(kv.Key, kv.Value, kv.Key + "\n", Base), ct))));

        Assert.Equal(5, results.Length);
        foreach (var (lang, r) in results)
        {
            Assert.True(r.Outcome == ExecutionOutcome.Success, $"{lang}: {Why(r)}");
            Assert.Equal($"hello {lang}\n", r.StdOut);   // LF for every language (s26/s27)
        }
        Assert.Empty(Directory.Exists(_runsRoot) ? Directory.EnumerateDirectories(_runsRoot) : []);
    }

    [Fact]
    public async Task Each_language_runs_under_the_limits_given_for_it()
    {
        // Different output caps per language, all in one engine at the same time: each run must stop at its own cap, not
        // at another language's or the default. (Output is the limit that can be checked to the byte; the timeout and memory
        // limits travel the same way, from ExecutionRequest.Limits to ProcessSpec: LanguageExecutorTests.)
        var caps = new Dictionary<string, int> { ["c"] = 1000, ["cpp"] = 2000, ["java"] = 3000, ["python"] = 4000, ["csharp"] = 5000 };
        var ct = TestContext.Current.CancellationToken;

        var results = await Task.WhenAll(caps.Select(async kv =>
            (Lang: kv.Key, Cap: kv.Value, R: await _engine.ExecuteAsync(
                new ExecutionRequest(kv.Key, Flood[kv.Key], "", Base with { MaxOutputBytes = kv.Value }), ct))));

        foreach (var (lang, cap, r) in results)
        {
            Assert.True(r.Outcome == ExecutionOutcome.OutputLimitExceeded, $"{lang}: {Why(r)}");
            // The first `cap` bytes are kept; CRLF → LF can only make the text shorter (by at most 1 byte per 49).
            Assert.InRange(r.StdOut.Length, cap - cap / 49 - 1, cap);
        }
    }
}
