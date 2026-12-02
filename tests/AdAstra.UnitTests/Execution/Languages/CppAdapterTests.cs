using AdAstra.Application.Execution;
using AdAstra.Execution.Languages;
using Xunit;

namespace AdAstra.UnitTests.Execution.Languages;

/// <summary>What the C++ adapter asks the runner to start (P03-09). The real compiler is exercised in the integration tests.</summary>
public sealed class CppAdapterTests
{
    private const string Gpp = @"C:\msys64\ucrt64\bin\g++.exe";
    private static LanguagePlan Plan() => new CppAdapter().CreatePlan(new ExecutionRequest("cpp", "int main(){}", "", ExecutionLimits.Default), Gpp);

    [Fact]
    [Trait("Category", "Fast")]
    public void The_language_id_is_the_one_the_toolchain_service_uses() => Assert.Equal("cpp", new CppAdapter().Language);

    [Fact]
    [Trait("Category", "Fast")]
    public void The_build_step_compiles_main_cpp_as_cpp17_into_a_static_main_exe()
    {
        var plan = Plan();

        Assert.Equal("main.cpp", plan.SourceFileName);
        Assert.NotNull(plan.Compile);
        Assert.Equal(Gpp, plan.Compile.FileName);
        Assert.Equal(["-std=c++17", "-O1", "-static", "-o", "main.exe", "main.cpp", MinGwAbortHelper.FileName], plan.Compile.Arguments);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void The_build_includes_the_helper_that_stops_abort_from_calling_Windows_Error_Reporting()
    {
        var plan = Plan();

        Assert.Equal(MinGwAbortHelper.Source, plan.ExtraFiles[MinGwAbortHelper.FileName]);
        Assert.Contains("_set_abort_behavior(0,", MinGwAbortHelper.Source);
        Assert.Contains("_CALL_REPORTFAULT", MinGwAbortHelper.Source);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void The_run_step_starts_the_built_program_from_the_run_folder_with_no_arguments()
    {
        var run = Plan().Run;

        Assert.Equal("main.exe", run.FileName);     // relative: the executor resolves it inside the run folder
        Assert.Empty(run.Arguments);
    }
}
