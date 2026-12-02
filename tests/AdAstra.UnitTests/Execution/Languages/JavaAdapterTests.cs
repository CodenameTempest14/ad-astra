using AdAstra.Application.Execution;
using AdAstra.Execution.Languages;
using Xunit;

namespace AdAstra.UnitTests.Execution.Languages;

/// <summary>What the Java adapter asks the runner to start (P03-10). The real JDK is exercised in the integration tests.</summary>
public sealed class JavaAdapterTests
{
    private const string Javac = @"C:\Program Files\Java\jdk-24\bin\javac.exe";
    private const long Mb = 1024 * 1024;

    private static LanguagePlan Plan(long capBytes = 512 * Mb)
        => new JavaAdapter().CreatePlan(new ExecutionRequest("java", "class Main{}", "", ExecutionLimits.Default with { MaxMemoryBytes = capBytes }), Javac);

    [Fact]
    [Trait("Category", "Fast")]
    public void The_language_id_is_the_one_the_toolchain_service_uses() => Assert.Equal("java", new JavaAdapter().Language);

    [Fact]
    [Trait("Category", "Fast")]
    public void The_source_is_Main_java_compiled_as_UTF8()
    {
        var plan = Plan();

        Assert.Equal("Main.java", plan.SourceFileName);
        Assert.NotNull(plan.Compile);
        Assert.Equal(Javac, plan.Compile.FileName);
        Assert.Equal("Main.java", plan.Compile.Arguments[^1]);
        Assert.Contains("-encoding UTF-8", string.Join(' ', plan.Compile.Arguments));
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void The_run_step_starts_the_java_runtime_next_to_javac_on_class_Main_in_the_run_folder()
    {
        var run = Plan().Run;

        Assert.Equal(@"C:\Program Files\Java\jdk-24\bin\java.exe", run.FileName);
        Assert.Equal(["-cp", ".", "Main"], run.Arguments.TakeLast(3));
    }

    /// <summary>
    /// s24: without -Xms/-Xmx the JVM commits 1/64 of the PC's RAM at start (244 MB here) and sizes its heap from RAM, not
    /// from the Job Object cap: under a 128 MB cap java failed before main ran, which would be shown as the student's error.
    /// Both the compiler's JVM and the program's JVM get a heap of 3/4 of the cap, leaving room for metaspace, code and stacks.
    /// </summary>
    [Theory]
    [Trait("Category", "Fast")]
    [InlineData(512, 384)]
    [InlineData(128, 96)]
    [InlineData(64, 48)]
    public void Both_JVMs_get_a_heap_of_three_quarters_of_the_memory_cap(long capMb, long heapMb)
    {
        var plan = Plan(capMb * Mb);

        Assert.Contains($"-J-Xmx{heapMb}m", plan.Compile!.Arguments);
        Assert.Contains(plan.Compile.Arguments, a => a.StartsWith("-J-Xms", StringComparison.Ordinal));
        Assert.Contains($"-Xmx{heapMb}m", plan.Run.Arguments);
        Assert.Contains(plan.Run.Arguments, a => a.StartsWith("-Xms", StringComparison.Ordinal));
    }

    /// <summary>s24: java writes stdout/stderr in the Windows code page (Cp1252) when they are pipes; "café" arrived broken.</summary>
    [Fact]
    [Trait("Category", "Fast")]
    public void The_program_reads_and_writes_UTF8()
    {
        var args = Plan().Run.Arguments;

        Assert.Contains("-Dfile.encoding=UTF-8", args);      // stdin (Scanner) and the default charset; also stdout on JDK 17
        Assert.Contains("-Dstdout.encoding=UTF-8", args);
        Assert.Contains("-Dstderr.encoding=UTF-8", args);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void The_JVMs_write_no_files_outside_the_run_folder()
    {
        var plan = Plan();

        Assert.Contains("-XX:-UsePerfData", plan.Run.Arguments);              // no hsperfdata folder in %TEMP%
        Assert.Contains("-XX:-CreateCoredumpOnCrash", plan.Run.Arguments);    // no minidump on a JVM crash
        Assert.Contains("-J-XX:-UsePerfData", plan.Compile!.Arguments);
    }
}
