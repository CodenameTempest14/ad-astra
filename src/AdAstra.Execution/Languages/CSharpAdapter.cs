using System.Collections.Concurrent;
using System.Text;
using AdAstra.Application.Execution;

namespace AdAstra.Execution.Languages;

/// <summary>
/// C# (P03-11): the SDK's own compiler, <c>dotnet csc.dll @csc.rsp</c> → <c>main.dll</c>, then <c>dotnet main.dll</c>. The
/// toolchain path is <c>dotnet.exe</c>; the compiler and reference assemblies are found next to it (<see cref="DotnetLayout"/>).
/// <para>Measured in s25, each choice fixes something seen:</para>
/// <list type="bullet">
/// <item><b>csc, not <c>dotnet build</c>:</b> a build (MSBuild + NuGet restore) took ~3.1 s per run in a fresh folder and,
/// without extra flags, handed the compile to a compiler server <i>outside</i> the Job Object (no cap, no timeout). csc on
/// the dotnet host took ~0.7 s, needs no network, writes nothing outside the run folder, and compiles under a 64 MB cap.
/// <c>-noconfig</c> keeps the SDK's default csc.rsp out (it must be on the command line, not in our response file).</item>
/// <item><b><c>-optimize-</c> with a portable pdb:</b> stack traces get line numbers, and only an unoptimised build gave
/// the <i>exact</i> line (optimised: line 3 for a crash on line 7, also with the JIT allowed to optimise). Cost: up to
/// ~2.5× in tight loops (0.45 s → 1.1 s). A reference solution runs through the same adapter, so limits stay comparable.</item>
/// <item><b><c>-pathmap:{run folder}=.</c>:</b> otherwise the trace carries the run folder's full path, with the Windows
/// user name. The executor fills in the folder (<see cref="LanguagePlan.RunFolder"/>), in long form.</item>
/// <item><b>Our helper file</b> (<see cref="HelperFileName"/>): piped output was not UTF-8 ("café" → "caf\uFFFD"), so a
/// module initializer sets the console to UTF-8 (no byte-order mark) before the student's code runs; it also sets the
/// invariant culture, so numbers print as "2.5" on every lab PC whatever its region. It carries the SDK's implicit usings
/// so a <c>dotnet new console</c> program compiles unchanged.</item>
/// <item>Crashes end fast as the student's runtime error, no Windows Error Reporting delay, folder deletable: unhandled
/// exception 0xE0434352 (~100 ms), out of memory under the cap (same code, "Out of memory."), stack overflow 0xC00000FD
/// (~260 ms), FailFast 0x80131623.</item>
/// </list>
/// </summary>
public sealed class CSharpAdapter(Func<string, DotnetLayout?>? findLayout = null) : ILanguageAdapter
{
    public const string HelperFileName = "AdAstraSetup.cs";
    private const string SourceFile = "Program.cs";

    private readonly Func<string, DotnetLayout?> _findLayout = findLayout ?? DotnetLayout.Find;
    private readonly ConcurrentDictionary<string, DotnetLayout?> _layouts = new(StringComparer.OrdinalIgnoreCase);

    public string Language => "csharp";

    public LanguagePlan CreatePlan(ExecutionRequest request, string toolchainPath)
    {
        var layout = _layouts.GetOrAdd(toolchainPath, _findLayout)
            ?? throw new InvalidOperationException(
                $"The .NET SDK at {Path.GetDirectoryName(toolchainPath)} has no usable C# compiler: Ad Astra needs sdk\\<version>\\Roslyn\\bincore\\csc.dll " +
                "and a reference pack (packs\\Microsoft.NETCore.App.Ref) with an installed runtime of the same version (shared\\Microsoft.NETCore.App).");

        return new(
            SourceFile,
            new BuildStep(toolchainPath, [layout.CscPath, "-noconfig", $"-pathmap:{LanguagePlan.RunFolder}=.", "@csc.rsp"]),
            new BuildStep(toolchainPath, ["main.dll"]))
        {
            ExtraFiles = new Dictionary<string, string>
            {
                ["csc.rsp"] = ResponseFile(layout),
                [HelperFileName] = Helper,
                ["main.runtimeconfig.json"] = "{\"runtimeOptions\":{\"tfm\":\"net" + layout.RuntimeMajor + ".0\",\"framework\":" +
                    "{\"name\":\"Microsoft.NETCore.App\",\"version\":\"" + layout.RuntimeMajor + ".0.0\"}}}",
            },
        };
    }

    private static string ResponseFile(DotnetLayout layout)
    {
        var rsp = new StringBuilder();
        foreach (var option in new[] { "-nologo", "-target:exe", "-out:main.dll", "-langversion:latest", "-optimize-", "-debug:portable", "-pdb:main.pdb", "-utf8output" })
            rsp.Append(option).Append('\n');
        foreach (var reference in layout.References)
            rsp.Append("-r:\"").Append(reference).Append("\"\n");
        rsp.Append(SourceFile).Append('\n').Append(HelperFileName).Append('\n');
        return rsp.ToString();
    }

    // Compiled into every C# program next to the student's file. The usings are the SDK's ImplicitUsings for a console app.
    private const string Helper = """
        // Added by Ad Astra to every C# program (P03-11).
        global using global::System;
        global using global::System.Collections.Generic;
        global using global::System.IO;
        global using global::System.Linq;
        global using global::System.Net.Http;
        global using global::System.Threading;
        global using global::System.Threading.Tasks;

        internal static class AdAstraProgramSetup
        {
            [global::System.Runtime.CompilerServices.ModuleInitializer]
            internal static void Init()
            {
                var utf8 = new System.Text.UTF8Encoding(false);
                global::System.Console.InputEncoding = utf8;
                global::System.Console.OutputEncoding = utf8;
                var invariant = global::System.Globalization.CultureInfo.InvariantCulture;
                global::System.Globalization.CultureInfo.DefaultThreadCurrentCulture = invariant;
                global::System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = invariant;
                global::System.Globalization.CultureInfo.CurrentCulture = invariant;
                global::System.Globalization.CultureInfo.CurrentUICulture = invariant;
                AdAstraStackOverflowGuard.Install();
            }
        }

        // A stack overflow ends the program at once: "Stack overflow." on stderr, exit code 0xC00000FD. Without this the
        // .NET runtime's own path ends in a fail-fast that can go through Windows Error Reporting, which runs outside the
        // run's Job Object (there is no sandbox: SECURITY.md), holds the program past its time limit and keeps main.dll locked (s25). The handler is a few bytes of
        // x64 machine code because the runtime refuses to run C# code inside its exception dispatch. Other exceptions
        // pass through untouched. Other processor types keep the runtime's behaviour.
        internal static class AdAstraStackOverflowGuard
        {
            [global::System.Runtime.InteropServices.DllImport("kernel32.dll")]
            private static extern nint AddVectoredExceptionHandler(uint first, nint handler);
            [global::System.Runtime.InteropServices.DllImport("kernel32.dll")]
            private static extern nint VirtualAlloc(nint address, nuint size, uint type, uint protect);
            [global::System.Runtime.InteropServices.DllImport("kernel32.dll")]
            private static extern bool VirtualProtect(nint address, nuint size, uint protect, out uint old);
            [global::System.Runtime.InteropServices.DllImport("kernel32.dll")]
            private static extern nint GetStdHandle(int which);
            [global::System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = global::System.Runtime.InteropServices.CharSet.Ansi)]
            private static extern nint GetProcAddress(nint module, string name);
            [global::System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = global::System.Runtime.InteropServices.CharSet.Unicode)]
            private static extern nint GetModuleHandleW(string name);

            internal static void Install()
            {
                if (global::System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture != global::System.Runtime.InteropServices.Architecture.X64) return;
                var kernel32 = GetModuleHandleW("kernel32.dll");
                var writeFile = GetProcAddress(kernel32, "WriteFile");
                var terminate = GetProcAddress(kernel32, "TerminateProcess");
                var page = VirtualAlloc(0, 4096, 0x3000, 0x04);                        // commit + reserve, read/write
                if (page == 0 || writeFile == 0 || terminate == 0) return;
                var message = global::System.Text.Encoding.ASCII.GetBytes("Stack overflow.\n");
                var text = page + 2048;
                global::System.Runtime.InteropServices.Marshal.Copy(message, 0, text, message.Length);

                var code = new global::System.Collections.Generic.List<byte>();
                void Bytes(params byte[] b) => code.AddRange(b);
                void Address(nint value) => code.AddRange(global::System.BitConverter.GetBytes((long)value));
                Bytes(0x48, 0x8B, 0x01);                                               // mov rax,[rcx]   the exception record
                Bytes(0x81, 0x38, 0xFD, 0x00, 0x00, 0xC0);                             // cmp dword [rax],0xC00000FD
                var jump = code.Count; Bytes(0x75, 0x00);                              // jne pass
                Bytes(0x48, 0x83, 0xEC, 0x38);                                         // sub rsp,0x38    shadow space + 5th argument
                Bytes(0x48, 0xB9); Address(GetStdHandle(-12));                         // mov rcx,stderr
                Bytes(0x48, 0xBA); Address(text);                                      // mov rdx,text
                Bytes(0x41, 0xB8); code.AddRange(global::System.BitConverter.GetBytes(message.Length)); // mov r8d,length
                Bytes(0x4C, 0x8D, 0x4C, 0x24, 0x30);                                   // lea r9,[rsp+0x30]  bytes written
                Bytes(0x48, 0xC7, 0x44, 0x24, 0x20, 0x00, 0x00, 0x00, 0x00);           // mov qword [rsp+0x20],0  no overlapped
                Bytes(0x48, 0xB8); Address(writeFile); Bytes(0xFF, 0xD0);              // call WriteFile
                Bytes(0x48, 0xC7, 0xC1, 0xFF, 0xFF, 0xFF, 0xFF);                       // mov rcx,-1      this process
                Bytes(0xBA, 0xFD, 0x00, 0x00, 0xC0);                                   // mov edx,0xC00000FD
                Bytes(0x48, 0xB8); Address(terminate); Bytes(0xFF, 0xD0);              // call TerminateProcess
                code[jump + 1] = (byte)(code.Count - (jump + 2));
                Bytes(0x31, 0xC0, 0xC3);                                               // pass: xor eax,eax; ret  (keep searching)

                global::System.Runtime.InteropServices.Marshal.Copy(code.ToArray(), 0, page, code.Count);
                if (!VirtualProtect(page, 4096, 0x20, out _)) return;                  // execute/read only
                AddVectoredExceptionHandler(1, page);
            }
        }

        """;
}
