using AdAstra.Application.Execution;

namespace AdAstra.Execution.Languages;

/// <summary>
/// C (P03-08): <c>gcc -std=c17 -O1 -o main.exe main.c -lm</c>, then run <c>main.exe</c> from the run folder. The toolchain
/// service may also have found clang; these flags are common to both. <c>-lm</c> because students use math.h. Compiler
/// messages (errors and warnings) come back as the build output.
/// </summary>
public sealed class CAdapter : ILanguageAdapter
{
    public string Language => "c";

    public LanguagePlan CreatePlan(ExecutionRequest request, string toolchainPath) => new(
        "main.c",
        new BuildStep(toolchainPath, ["-std=c17", "-O1", "-o", "main.exe", "main.c", MinGwAbortHelper.FileName, "-lm"]),
        new BuildStep("main.exe", []))       // relative: LanguageExecutor resolves it inside the run folder
    {
        ExtraFiles = MinGwAbortHelper.AsExtraFiles,   // failed assert -> abort ends at once (exit 3), not via WER
    };
}
