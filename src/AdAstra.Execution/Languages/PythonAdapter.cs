using AdAstra.Application.Execution;

namespace AdAstra.Execution.Languages;

/// <summary>
/// Python (P03-07). Python has no build step, but a syntax error would otherwise surface as a runtime error with exit
/// code 1, so a first step only parses the file with <c>compile()</c> (it does not run it): a failure there is a CompileError.
/// Flags: <c>-X utf8</c> makes input/output UTF-8 whatever the Windows code page (an env var could not be set, the runner
/// takes none); <c>-I</c> isolated mode ignores PYTHON* environment variables and user site-packages; <c>-B</c> writes no .pyc files
/// into the run folder.
/// </summary>
public sealed class PythonAdapter : ILanguageAdapter
{
    private const string SourceFile = "main.py";
    private static readonly string[] Common = ["-X", "utf8", "-I", "-B"];

    // Reads the file as UTF-8 and parses it; prints the usual SyntaxError report to stderr and exits 1 when it does not parse.
    private const string SyntaxCheck =
        "import sys\n" +
        "name = sys.argv[1]\n" +
        "source = open(name, encoding='utf-8').read()\n" +
        "compile(source, name, 'exec')\n";

    public string Language => "python";

    public LanguagePlan CreatePlan(ExecutionRequest request, string toolchainPath) => new(
        SourceFile,
        new BuildStep(toolchainPath, [.. Common, "-c", SyntaxCheck, SourceFile]),
        new BuildStep(toolchainPath, [.. Common, SourceFile]));
}
