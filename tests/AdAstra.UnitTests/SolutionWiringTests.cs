using Xunit;

namespace AdAstra.UnitTests;

/// <summary>Smoke tests for P02-01: the projects exist, reference each other and load. P04-05: the layer rules
/// (MASTER-PLAN §8): Domain is the inner layer and references nothing; Application references only Domain.</summary>
[Trait("Category", "Fast")]
public class SolutionWiringTests
{
    [Theory]
    [InlineData(typeof(AdAstra.Domain.AssemblyMarker), "AdAstra.Domain")]
    [InlineData(typeof(AdAstra.Application.AssemblyMarker), "AdAstra.Application")]
    [InlineData(typeof(AdAstra.Infrastructure.AssemblyMarker), "AdAstra.Infrastructure")]
    [InlineData(typeof(AdAstra.Execution.AssemblyMarker), "AdAstra.Execution")]
    [InlineData(typeof(AdAstra.UI.AssemblyMarker), "AdAstra.UI")]
    public void Each_project_assembly_loads_under_its_own_name(Type marker, string expectedName)
        => Assert.Equal(expectedName, marker.Assembly.GetName().Name);

    private static string[] AdAstraReferencesOf(Type marker) =>
        marker.Assembly.GetReferencedAssemblies().Select(a => a.Name!)
            .Where(n => n.StartsWith("AdAstra", StringComparison.Ordinal)).Order().ToArray();

    [Fact]
    public void Domain_layer_references_no_other_project_and_no_database_package()
    {
        Assert.Empty(AdAstraReferencesOf(typeof(AdAstra.Domain.AssemblyMarker)));
        Assert.DoesNotContain(typeof(AdAstra.Domain.AssemblyMarker).Assembly.GetReferencedAssemblies(),
            a => a.Name!.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal));
    }

    [Fact]
    public void Application_layer_references_only_the_domain_project()
        => Assert.Equal(["AdAstra.Domain"], AdAstraReferencesOf(typeof(AdAstra.Application.AssemblyMarker)));

    /// <summary>D-045: the host exposes Application services only; it never reaches the database code directly
    /// (Infrastructure is wired in by the desktop app's composition root).</summary>
    [Fact]
    public void Host_project_references_only_application_and_domain()
    {
        Assert.Equal("AdAstra.Host", typeof(AdAstra.Host.AssemblyMarker).Assembly.GetName().Name);
        Assert.Empty(AdAstraReferencesOf(typeof(AdAstra.Host.AssemblyMarker))
            .Except(["AdAstra.Application", "AdAstra.Domain"]));
    }
}
