using Xunit;

namespace AdAstra.IntegrationTests;

/// <summary>Placeholder so the project runs under `dotnet test`; real SQLite and process tests arrive with P02-05 and P02-06.</summary>
[Trait("Category", "Integration")]
public class SolutionWiringTests
{
    [Fact]
    public void Infrastructure_assembly_loads() => Assert.NotNull(typeof(AdAstra.Infrastructure.AssemblyMarker).Assembly);
}
