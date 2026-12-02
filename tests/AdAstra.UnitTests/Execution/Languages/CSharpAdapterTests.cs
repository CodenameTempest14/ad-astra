using AdAstra.Application.Execution;
using AdAstra.Execution.Languages;
using Xunit;

namespace AdAstra.UnitTests.Execution.Languages;

/// <summary>What the C# adapter asks the runner to start (P03-11). The real SDK is exercised in the integration tests.</summary>
public sealed class CSharpAdapterTests
{
    private const string Dotnet = @"C:\Program Files\dotnet\dotnet.exe";
    private const string Csc = @"C:\Program Files\dotnet\sdk\10.0.403\Roslyn\bincore\csc.dll";

    private static readonly DotnetLayout Layout = new(Csc,
        [@"C:\Program Files\dotnet\packs\Microsoft.NETCore.App.Ref\10.0.14\ref\net10.0\System.Runtime.dll",
         @"C:\Program Files\dotnet\packs\Microsoft.NETCore.App.Ref\10.0.14\ref\net10.0\System.Console.dll"],
        RuntimeMajor: 10);

    private static LanguagePlan Plan(DotnetLayout? layout = null)
        => new CSharpAdapter(_ => layout ?? Layout).CreatePlan(new ExecutionRequest("csharp", "Console.WriteLine(1);", "", ExecutionLimits.Default), Dotnet);

    private static string Rsp(LanguagePlan plan) => plan.ExtraFiles["csc.rsp"];

    [Fact]
    [Trait("Category", "Fast")]
    public void The_language_id_is_the_one_the_toolchain_service_uses() => Assert.Equal("csharp", new CSharpAdapter().Language);

    /// <summary>s25: <c>dotnet build</c> took ~3.1 s per run (MSBuild + restore) and reached a compiler server outside the
    /// Job Object; the compiler itself on the dotnet host took ~0.7 s, offline, inside the job.</summary>
    [Fact]
    [Trait("Category", "Fast")]
    public void The_build_runs_the_SDKs_own_csc_on_the_dotnet_host_with_our_response_file_only()
    {
        var compile = Plan().Compile;

        Assert.NotNull(compile);
        Assert.Equal(Dotnet, compile.FileName);
        Assert.Equal(Csc, compile.Arguments[0]);
        Assert.Contains("-noconfig", compile.Arguments);             // no csc.rsp from the SDK folder
        Assert.Equal("@csc.rsp", compile.Arguments[^1]);
    }

    /// <summary>s25: without -pathmap the stack trace carried the run folder's full path (with the Windows user name).</summary>
    [Fact]
    [Trait("Category", "Fast")]
    public void Source_paths_in_stack_traces_are_mapped_from_the_run_folder_to_dot()
        => Assert.Contains($"-pathmap:{LanguagePlan.RunFolder}=.", Plan().Compile!.Arguments);

    [Fact]
    [Trait("Category", "Fast")]
    public void The_response_file_references_every_assembly_of_the_reference_pack_quoted()
    {
        var rsp = Rsp(Plan());

        foreach (var reference in Layout.References)
            Assert.Contains($"-r:\"{reference}\"", rsp);
    }

    /// <summary>s25: an optimised build named line 3 for a crash on line 7 (also with the JIT allowed to optimise);
    /// only an unoptimised build gave the exact line. Cost: up to ~2.5x in tight loops (decision for the owner).</summary>
    [Fact]
    [Trait("Category", "Fast")]
    public void The_build_is_unoptimised_with_a_portable_pdb_so_stack_traces_have_exact_lines()
    {
        var lines = Rsp(Plan()).Split('\n', StringSplitOptions.TrimEntries);

        Assert.Contains("-optimize-", lines);
        Assert.Contains("-debug:portable", lines);
        Assert.DoesNotContain("-optimize+", lines);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void The_build_makes_main_dll_from_Program_cs_and_our_helper_with_UTF8_messages()
    {
        var plan = Plan();
        var lines = Rsp(plan).Split('\n', StringSplitOptions.TrimEntries);

        Assert.Equal("Program.cs", plan.SourceFileName);
        Assert.Contains("-target:exe", lines);
        Assert.Contains("-out:main.dll", lines);
        Assert.Contains("-utf8output", lines);
        Assert.Contains("Program.cs", lines);
        Assert.Contains(CSharpAdapter.HelperFileName, lines);
        Assert.True(plan.ExtraFiles.ContainsKey(CSharpAdapter.HelperFileName));
    }

    /// <summary>s25: piped output was not UTF-8; and numbers must print the same on every lab PC. The SDK's implicit
    /// usings let a <c>dotnet new console</c> program compile unchanged.</summary>
    [Fact]
    [Trait("Category", "Fast")]
    public void The_helper_sets_UTF8_console_and_invariant_culture_and_the_SDKs_implicit_usings()
    {
        var helper = Plan().ExtraFiles[CSharpAdapter.HelperFileName];

        Assert.Contains("ModuleInitializer", helper);
        Assert.Contains("Console.OutputEncoding", helper);
        Assert.Contains("Console.InputEncoding", helper);
        Assert.Contains("new System.Text.UTF8Encoding(false)", helper);
        Assert.Contains("CultureInfo.InvariantCulture", helper);
        foreach (var ns in new[] { "System", "System.Collections.Generic", "System.IO", "System.Linq", "System.Net.Http", "System.Threading", "System.Threading.Tasks" })
            Assert.Contains($"global using global::{ns};", helper);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void The_run_step_starts_main_dll_on_the_dotnet_host_with_a_runtimeconfig_for_the_reference_packs_major()
    {
        var plan = Plan();

        Assert.Equal(Dotnet, plan.Run.FileName);
        Assert.Equal(["main.dll"], plan.Run.Arguments);
        var config = plan.ExtraFiles["main.runtimeconfig.json"];
        Assert.Contains("\"Microsoft.NETCore.App\"", config);
        Assert.Contains("\"10.0.0\"", config);
        Assert.Contains("\"net10.0\"", config);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void An_SDK_without_a_usable_compiler_layout_is_Ad_Astras_problem_with_a_clear_message()
    {
        var adapter = new CSharpAdapter(_ => null);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            adapter.CreatePlan(new ExecutionRequest("csharp", "", "", ExecutionLimits.Default), Dotnet));
        Assert.Contains("csc.dll", ex.Message);
        Assert.Contains(@"C:\Program Files\dotnet", ex.Message);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void The_layout_is_looked_up_once_per_dotnet_path()
    {
        var lookups = 0;
        var adapter = new CSharpAdapter(_ => { lookups++; return Layout; });
        var request = new ExecutionRequest("csharp", "", "", ExecutionLimits.Default);

        adapter.CreatePlan(request, Dotnet);
        adapter.CreatePlan(request, Dotnet);

        Assert.Equal(1, lookups);
    }
}
