using AdAstra.Application.Execution;

namespace AdAstra.Execution.Languages;

/// <summary>
/// C++ (P03-09): <c>g++ -std=c++17 -O1 -static -o main.exe main.cpp</c>, then run <c>main.exe</c> from the run folder.
/// <c>-static</c> because a MinGW g++ program otherwise needs libstdc++-6.dll from the compiler's folder at run time, and
/// a lab PC whose compiler is set in the settings (not on PATH) would fail to start every program (s23: +~120 ms compile,
/// 3 MB exe). The toolchain service may also have found clang++; these flags are common to both.
/// </summary>
public sealed class CppAdapter : ILanguageAdapter
{
    public string Language => "cpp";

    public LanguagePlan CreatePlan(ExecutionRequest request, string toolchainPath) => new(
        "main.cpp",
        new BuildStep(toolchainPath, ["-std=c++17", "-O1", "-static", "-o", "main.exe", "main.cpp", MinGwAbortHelper.FileName]),
        new BuildStep("main.exe", []))       // relative: LanguageExecutor resolves it inside the run folder
    {
        ExtraFiles = MinGwAbortHelper.AsExtraFiles,   // uncaught exception -> abort ends at once (exit 3), not via WER
    };
}
