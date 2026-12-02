using AdAstra.Application.Execution;

namespace AdAstra.Execution.Languages;

/// <summary>
/// Java (P03-10): <c>javac Main.java</c>, then <c>java -cp . Main</c> with the runtime from the same folder as javac (the
/// toolchain service checks that it is there and answers). The student's class must be <c>public class Main</c>: another
/// public class name is javac's own compile error, which names the class.
/// <para>Measured in s24, each flag fixes something seen:</para>
/// <list type="bullet">
/// <item><c>-Xms/-Xmx</c> (and <c>-J-</c> for javac's JVM): without them the JVM commits 1/64 of the PC's RAM at start and sizes
/// its heap from RAM, not from the Job Object cap. Under a 128 MB cap java failed before main ran (shown as the student's
/// error). The heap is 3/4 of the cap; the rest is for metaspace, compiled code and stacks, so a program that fills its
/// heap gets Java's own OutOfMemoryError.</item>
/// <item><c>-Dstdout.encoding/-Dstderr.encoding=UTF-8</c>: piped output used Cp1252 and "café" arrived broken.
/// <c>-Dfile.encoding=UTF-8</c> covers stdin (Scanner) and stdout on JDKs before 19. javac reads the file as UTF-8.</item>
/// <item><c>-XX:+UseSerialGC</c>: one GC thread and the smallest footprint; student programs are single-threaded and short.</item>
/// <item><c>-XX:-UsePerfData</c>: no hsperfdata folder in %TEMP% (outside the run folder). <c>-XX:-CreateCoredumpOnCrash</c>:
/// no minidump on a JVM fatal error (its hs_err log goes to the run folder and is deleted with it).</item>
/// <item><c>-J-XX:TieredStopAtLevel=1</c> for javac only: compiles ~100 ms faster (~480 vs ~580 ms). Not for the program,
/// whose long loops need the optimising compiler.</item>
/// </list>
/// </summary>
public sealed class JavaAdapter : ILanguageAdapter
{
    private const string SourceFile = "Main.java";
    private const long Mb = 1024 * 1024;

    public string Language => "java";

    public LanguagePlan CreatePlan(ExecutionRequest request, string toolchainPath)
    {
        var heapMb = Math.Max(8, request.Limits.MaxMemoryBytes / Mb * 3 / 4);
        var startMb = Math.Min(16, heapMb);
        var java = Path.Combine(Path.GetDirectoryName(toolchainPath) ?? "", "java.exe");

        return new(
            SourceFile,
            new BuildStep(toolchainPath,
            [
                $"-J-Xms{startMb}m", $"-J-Xmx{heapMb}m", "-J-XX:+UseSerialGC", "-J-XX:TieredStopAtLevel=1", "-J-XX:-UsePerfData",
                "-encoding", "UTF-8", SourceFile,
            ]),
            new BuildStep(java,
            [
                $"-Xms{startMb}m", $"-Xmx{heapMb}m", "-XX:+UseSerialGC", "-XX:-UsePerfData", "-XX:-CreateCoredumpOnCrash",
                "-Dfile.encoding=UTF-8", "-Dstdout.encoding=UTF-8", "-Dstderr.encoding=UTF-8",
                "-cp", ".", "Main",
            ]));
    }
}
