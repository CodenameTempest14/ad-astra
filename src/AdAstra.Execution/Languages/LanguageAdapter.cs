using AdAstra.Application.Execution;

namespace AdAstra.Execution.Languages;

/// <summary>One program to start: full path plus an argument list (never a shell string).</summary>
public sealed record BuildStep(string FileName, IReadOnlyList<string> Arguments);

/// <summary>How to run one request in one language: the source file name, an optional build step, and the run step.</summary>
/// <param name="SourceFileName">Name of the file the source is written to inside the run folder.</param>
/// <param name="Compile">Null for a language that needs no build. A non-zero exit of this step is a student's CompileError.</param>
/// <param name="Run">Starts the student's program (for Python: the interpreter on the script).</param>
public sealed record LanguagePlan(string SourceFileName, BuildStep? Compile, BuildStep Run)
{
    /// <summary>Files of our own written next to the source before the build (name → text), e.g. <see cref="MinGwAbortHelper"/>.</summary>
    public IReadOnlyDictionary<string, string> ExtraFiles { get; init; } = new Dictionary<string, string>();

    /// <summary>Stands for the run folder inside a step's arguments; the executor puts in the folder's full, long-form
    /// path (no 8.3 short names) once the folder exists. C# needs it for <c>-pathmap</c>.</summary>
    public const string RunFolder = "{run-folder}";
}

/// <summary>
/// What differs between languages (P03-07..11): file name, compiler/interpreter arguments. Everything else (run folder,
/// limits, mapping to an outcome, cleanup) is shared in <see cref="LanguageExecutor"/>. An adapter only builds argument
/// lists; it never starts anything itself.
/// </summary>
public interface ILanguageAdapter
{
    /// <summary>Stable id matching <c>ToolchainStatus.Language</c>: "c", "cpp", "java", "python" or "csharp".</summary>
    string Language { get; }

    /// <param name="toolchainPath">Full path of the compiler or interpreter found by the toolchain service.</param>
    LanguagePlan CreatePlan(ExecutionRequest request, string toolchainPath);
}
