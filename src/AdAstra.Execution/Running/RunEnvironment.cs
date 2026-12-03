using System.Text;

namespace AdAstra.Execution.Running;

/// <summary>
/// The environment every untrusted program gets (s30, D-034; closes SECURITY.md G1). Built from scratch, never copied from
/// Ad Astra: a lab PC with <c>JAVA_TOOL_OPTIONS</c>, <c>DOTNET_*</c>, <c>CPATH</c> or a secret in its environment must
/// give the same result as any other PC, and the program must not read Ad Astra's variables.
/// <list type="bullet">
/// <item>Windows basics some runtimes read: <c>SystemRoot</c>, <c>windir</c>, <c>SystemDrive</c>,
/// <c>NUMBER_OF_PROCESSORS</c>, <c>PROCESSOR_ARCHITECTURE</c> (values copied from Ad Astra when it has them).</item>
/// <item><c>TEMP</c> and <c>TMP</c> = the run folder, so temporary files (gcc's, the JVM's) are deleted with it.</item>
/// <item><c>PATH</c> = the program's own folder, then System32 and Windows. gcc finds its helpers (cc1, as, ld) and
/// their DLLs in its own bin folder; nothing else is searched.</item>
/// </list>
/// Adding a variable is a decision: <c>Enforced_the_program_gets_exactly_the_minimal_environment</c> lists them.
/// </summary>
internal static class RunEnvironment
{
    private static readonly string[] CopiedFromWindows = ["SystemRoot", "windir", "SystemDrive", "NUMBER_OF_PROCESSORS", "PROCESSOR_ARCHITECTURE"];

    /// <summary>The variables for a program at <paramref name="fileName"/> running in <paramref name="runFolder"/>.</summary>
    public static SortedDictionary<string, string> For(string fileName, string runFolder)
    {
        var vars = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in CopiedFromWindows)
        {
            if (Environment.GetEnvironmentVariable(name) is { Length: > 0 } value) vars[name] = value;
        }

        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        vars["PATH"] = string.Join(';', Path.GetDirectoryName(fileName)!, Path.Combine(windows, "System32"), windows);
        vars["TEMP"] = runFolder;
        vars["TMP"] = runFolder;
        return vars;
    }

    /// <summary>
    /// The block CreateProcessW takes with CREATE_UNICODE_ENVIRONMENT: "name=value\0" for each variable, sorted by name
    /// without regard to case (Microsoft Learn, CreateProcessW / "Changing Environment Variables"), then one more "\0".
    /// The caller adds that last terminator (Marshal.StringToHGlobalUni ends the string with one).
    /// </summary>
    public static string Block(SortedDictionary<string, string> vars)
    {
        var block = new StringBuilder();
        foreach (var (name, value) in vars) block.Append(name).Append('=').Append(value).Append('\0');
        return block.ToString();
    }
}
