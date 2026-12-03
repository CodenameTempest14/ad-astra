using System.Text.RegularExpressions;
using Xunit;

namespace AdAstra.UnitTests.Infrastructure;

/// <summary>
/// P04-05 data-access rule: every query goes through EF Core LINQ, which always sends values as parameters.
/// Raw SQL is allowed only for SQLite PRAGMAs (journal mode, foreign keys, integrity check), and never built
/// from strings at run time. This test reads the product source and fails on any other raw-SQL call.
/// Generated migrations are excluded: they are produced by `dotnet ef`, not written by hand.
/// </summary>
[Trait("Category", "Fast")]
public sealed partial class RawSqlConventionTests
{
    // The EF Core and ADO.NET entry points that take SQL text.
    [GeneratedRegex(@"\b(ExecuteSqlRaw|ExecuteSqlRawAsync|SqlQueryRaw|FromSqlRaw|ExecuteSqlInterpolated|FromSqlInterpolated|SqlQuery|CommandText\s*=)")]
    private static partial Regex RawSqlCall();

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "AdAstra.slnx"))) return dir.FullName;
        throw new InvalidOperationException("AdAstra.slnx not found above " + AppContext.BaseDirectory);
    }

    public static IEnumerable<string> ProductSourceLines()
    {
        var src = Path.Combine(RepoRoot(), "src");
        foreach (var file in Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(src, file).Replace('\\', '/');
            if (rel.Contains("/bin/") || rel.Contains("/obj/") || rel.Contains("/Migrations/")) continue;
            var n = 0;
            foreach (var line in File.ReadLines(file))
            {
                n++;
                if (RawSqlCall().IsMatch(line)) yield return $"{rel}:{n}: {line.Trim()}";
            }
        }
    }

    [Fact]
    public void Raw_sql_in_product_code_is_only_a_constant_PRAGMA()
    {
        var offenders = ProductSourceLines()
            .Where(l => !Regex.IsMatch(l, "\"PRAGMA [a-z_]+(=[A-Za-z0-9]+)?;?\""))
            .ToList();
        Assert.True(offenders.Count == 0, "Raw SQL outside a constant PRAGMA:\n" + string.Join("\n", offenders));
    }

    [Fact]
    public void The_scan_sees_the_known_PRAGMA_so_it_is_not_silently_empty()
        => Assert.Contains(ProductSourceLines(), l => l.Contains("PRAGMA journal_mode=WAL;"));
}
