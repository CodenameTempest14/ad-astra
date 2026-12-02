namespace AdAstra.Execution.Languages;

/// <summary>
/// A small C file compiled into every C and C++ program (s23). By default the Windows C runtime's <c>abort()</c>
/// (called by a failed <c>assert</c> and by an uncaught C++ exception) "fast-fails" into Windows Error Reporting with
/// 0xC0000409. That skips the Job Object's DIE_ON_UNHANDLED_EXCEPTION, can take seconds under load (so a crash turned
/// into a TimedOut), and WerFault.exe, which runs outside our job, keeps main.exe locked so the run folder cannot be
/// deleted. This helper runs before <c>main</c> and switches the report off, so abort ends the program at once with its
/// own exit code 3. It does not change what the student's code can do. The function is static, so it cannot clash with a
/// name in the student's code.
/// </summary>
public static class MinGwAbortHelper
{
    public const string FileName = "adastra_abort.c";

    public const string Source =
        "/* Added by Ad Astra: abort() ends the program at once instead of calling Windows Error Reporting. */\n" +
        "#include <stdlib.h>\n" +
        "__attribute__((constructor)) static void adastra_quiet_abort(void) { _set_abort_behavior(0, _WRITE_ABORT_MSG | _CALL_REPORTFAULT); }\n";

    public static IReadOnlyDictionary<string, string> AsExtraFiles { get; } = new Dictionary<string, string> { [FileName] = Source };
}
