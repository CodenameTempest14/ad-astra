using AdAstra.Application.Execution;
using Xunit;

namespace AdAstra.UnitTests.Execution;

/// <summary>P03-01 / P03-14: the shape of the adapter contract, and the split between student errors and application errors.</summary>
public class ExecutionContractTests
{
    [Theory]
    [Trait("Category", "Fast")]
    [InlineData(ExecutionOutcome.Success, false)]
    [InlineData(ExecutionOutcome.CompileError, false)]
    [InlineData(ExecutionOutcome.RuntimeError, false)]
    [InlineData(ExecutionOutcome.TimedOut, false)]
    [InlineData(ExecutionOutcome.OutputLimitExceeded, false)]
    [InlineData(ExecutionOutcome.Cancelled, false)]
    [InlineData(ExecutionOutcome.InternalError, true)]
    public void Only_InternalError_is_an_application_error(ExecutionOutcome outcome, bool expected)
        => Assert.Equal(expected, outcome.IsApplicationError());

    [Fact]
    [Trait("Category", "Fast")]
    public void Default_limits_are_finite_and_positive()
    {
        var l = ExecutionLimits.Default;
        Assert.True(l.CompileTimeout > TimeSpan.Zero);
        Assert.True(l.RunTimeout > TimeSpan.Zero);
        Assert.True(l.MaxOutputBytes > 0);
        Assert.True(l.MaxMemoryBytes > 0);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void InternalError_result_keeps_its_message_out_of_the_student_fields()
    {
        var r = ExecutionResult.Internal("compiler crashed: C:\\secret\\path");
        Assert.Equal(ExecutionOutcome.InternalError, r.Outcome);
        Assert.Equal("", r.StdOut);
        Assert.Equal("", r.StdErr);
        Assert.Equal("", r.CompileOutput);
        Assert.Contains("compiler crashed", r.InternalMessage);
    }
}
