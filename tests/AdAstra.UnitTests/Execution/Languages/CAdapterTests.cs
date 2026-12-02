using AdAstra.Application.Execution;
using AdAstra.Execution.Languages;
using Xunit;

namespace AdAstra.UnitTests.Execution.Languages;

/// <summary>What the C adapter asks the runner to start (P03-08). The real compiler is exercised in the integration tests.</summary>
public sealed class CAdapterTests
{
    private const string Gcc = @"C:\msys64\ucrt64\bin\gcc.exe";
    private static LanguagePlan Plan() => new CAdapter().CreatePlan(new ExecutionRequest("c", "int main(){}", "", ExecutionLimits.Default), Gcc);

    [Fact]
    [Trait("Category", "Fast")]
    public void The_language_id_is_the_one_the_toolchain_service_uses() => Assert.Equal("c", new CAdapter().Language);

    [Fact]
    [Trait("Category", "Fast")]
    public void The_build_step_compiles_main_c_into_main_exe_with_the_math_library()
    {
        var plan = Plan();

        Assert.Equal("main.c", plan.SourceFileName);
        Assert.NotNull(plan.Compile);
        Assert.Equal(Gcc, plan.Compile.FileName);
        Assert.Equal(["-std=c17", "-O1", "-o", "main.exe", "main.c", MinGwAbortHelper.FileName, "-lm"], plan.Compile.Arguments);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void The_build_includes_the_helper_that_stops_abort_from_calling_Windows_Error_Reporting()
        => Assert.Equal(MinGwAbortHelper.Source, Plan().ExtraFiles[MinGwAbortHelper.FileName]);

    [Fact]
    [Trait("Category", "Fast")]
    public void The_run_step_starts_the_built_program_from_the_run_folder_with_no_arguments()
    {
        var run = Plan().Run;

        Assert.Equal("main.exe", run.FileName);     // relative: the executor resolves it inside the run folder
        Assert.Empty(run.Arguments);
    }
}
