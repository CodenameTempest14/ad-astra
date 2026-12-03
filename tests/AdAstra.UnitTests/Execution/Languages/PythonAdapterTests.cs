using AdAstra.Application.Execution;
using AdAstra.Execution.Languages;
using Xunit;

namespace AdAstra.UnitTests.Execution.Languages;

/// <summary>What the Python adapter asks the runner to start (P03-07). The real interpreter is exercised in the integration tests.</summary>
public sealed class PythonAdapterTests
{
    private const string Python = @"C:\Python313\python.exe";
    private static LanguagePlan Plan() => new PythonAdapter().CreatePlan(new ExecutionRequest("python", "print(1)", "", ExecutionLimits.Default), Python);

    [Fact]
    [Trait("Category", "Fast")]
    public void The_language_id_is_the_one_the_toolchain_service_uses() => Assert.Equal("python", new PythonAdapter().Language);

    [Fact]
    [Trait("Category", "Fast")]
    public void The_program_runs_by_full_path_in_utf8_isolated_mode_without_writing_bytecode()
    {
        var run = Plan().Run;

        Assert.Equal(Python, run.FileName);
        Assert.Equal(["-X", "utf8", "-I", "-B", "main.py"], run.Arguments);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void A_syntax_check_runs_first_so_a_syntax_error_is_a_compile_error()
    {
        var plan = Plan();

        Assert.NotNull(plan.Compile);
        Assert.Equal(Python, plan.Compile.FileName);
        Assert.Equal("main.py", plan.SourceFileName);
        Assert.Contains("main.py", plan.Compile.Arguments);
        Assert.Contains("-c", plan.Compile.Arguments);
    }
}
