using Xunit;

namespace AdAstra.UnitTests;

/// <summary>Smoke tests for P02-01: the projects exist, reference each other and load.</summary>
[Trait("Category", "Fast")]
public class SolutionWiringTests
{
    [Theory]
    [InlineData(typeof(AdAstra.Application.AssemblyMarker), "AdAstra.Application")]
    [InlineData(typeof(AdAstra.Infrastructure.AssemblyMarker), "AdAstra.Infrastructure")]
    [InlineData(typeof(AdAstra.Execution.AssemblyMarker), "AdAstra.Execution")]
    [InlineData(typeof(AdAstra.UI.AssemblyMarker), "AdAstra.UI")]
    public void Each_project_assembly_loads_under_its_own_name(Type marker, string expectedName)
        => Assert.Equal(expectedName, marker.Assembly.GetName().Name);

    [Fact]
    public void Application_layer_references_no_other_project()
    {
        var refs = typeof(AdAstra.Application.AssemblyMarker).Assembly.GetReferencedAssemblies()
            .Select(a => a.Name)
            .Where(n => n!.StartsWith("AdAstra", StringComparison.Ordinal));
        Assert.Empty(refs);
    }
}
