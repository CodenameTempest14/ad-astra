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

    /// <summary>
    /// Every assembly <paramref name="marker"/>'s assembly needs, directly or through others (the .NET runtime's own
    /// <c>System.*</c> assemblies are named but not walked). Names only, so a missing file still counts as a reference.
    /// </summary>
    private static SortedSet<string> ReferenceClosureOf(Type marker)
    {
        var seen = new SortedSet<string>(StringComparer.Ordinal);
        var queue = new Queue<System.Reflection.Assembly>([marker.Assembly]);
        while (queue.Count > 0)
        {
            foreach (var name in queue.Dequeue().GetReferencedAssemblies())
            {
                if (!seen.Add(name.Name!) || name.Name!.StartsWith("System.", StringComparison.Ordinal) || name.Name is "System" or "netstandard" or "mscorlib")
                    continue;
                try { queue.Enqueue(System.Reflection.Assembly.Load(name)); }
                catch (FileNotFoundException) { }   // named is enough: the name is already in the set
            }
        }
        return seen;
    }

    private static bool IsDatabaseCode(string assembly) =>
        assembly.Contains("Sqlite", StringComparison.OrdinalIgnoreCase) || assembly.Contains("SQLitePCL", StringComparison.OrdinalIgnoreCase)
        || assembly == "AdAstra.Infrastructure";

    /// <summary>
    /// P06-13 / P06-11 (s102): the lab PC's client code (D-048) cannot open the database, because nothing it is built from
    /// knows SQLite: not itself, not Application, not anything those need. Only the desktop app's composition root adds
    /// Infrastructure, and in the Student role it registers no database (app-smoke checks the running process).
    /// </summary>
    [Fact]
    public void Lab_client_references_only_application_and_domain_and_nothing_that_knows_sqlite()
    {
        Assert.Equal("AdAstra.LabClient", typeof(AdAstra.LabClient.AssemblyMarker).Assembly.GetName().Name);
        Assert.Empty(AdAstraReferencesOf(typeof(AdAstra.LabClient.AssemblyMarker)).Except(["AdAstra.Application", "AdAstra.Domain"]));
        Assert.DoesNotContain(ReferenceClosureOf(typeof(AdAstra.LabClient.AssemblyMarker)), IsDatabaseCode);
    }

    /// <summary>The walk above must be able to see SQLite at all, or the lab client's empty answer proves nothing.</summary>
    [Fact]
    public void The_closure_walk_finds_sqlite_behind_infrastructure()
        => Assert.Contains(ReferenceClosureOf(typeof(AdAstra.Infrastructure.AssemblyMarker)), n => n.Contains("Sqlite", StringComparison.Ordinal));

    /// <summary>The pin (D-046) belongs to the lab client, not to the database layer it must never need.</summary>
    [Fact]
    public void The_pinned_handler_lives_in_the_lab_client()
        => Assert.Equal("AdAstra.LabClient", typeof(AdAstra.LabClient.PinnedHostHandler).Assembly.GetName().Name);
}
