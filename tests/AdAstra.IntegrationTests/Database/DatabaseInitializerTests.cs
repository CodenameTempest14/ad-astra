using AdAstra.Domain;
using AdAstra.Infrastructure.Database;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AdAstra.IntegrationTests.Database;

/// <summary>Real SQLite files in a temp folder (P02-05). No mocks: the point is that SQLite itself accepts what we do.</summary>
[Trait("Category", "Integration")]
public sealed class DatabaseInitializerTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "adastra-it-" + Guid.NewGuid().ToString("N"));
    private string DbFile => Path.Combine(_folder, "adastra.db");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();            // release file locks so the folder can be deleted
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    /// <summary>How many migrations this build of the app carries (Initial, Accounts, …), read from the assembly, not hard-coded.</summary>
    private static readonly string ShippedMigrations = CountShippedMigrations();

    private static string CountShippedMigrations()
    {
        using var db = AdAstraDbContext.ForFile(Path.Combine(Path.GetTempPath(), "adastra-count-" + Guid.NewGuid().ToString("N") + ".db"));
        var count = db.Database.GetMigrations().Count();   // reads the compiled migrations; opens no file
        Assert.True(count >= 2, "Expected at least Initial and Accounts.");
        return count.ToString();
    }

    private DatabaseInitializer NewInitializer(string? file = null) => new(file ?? DbFile, NullLogger<DatabaseInitializer>.Instance);

    private static string Scalar(string file, string sql)
    {
        using var c = new SqliteConnection($"Data Source={file};Pooling=False");
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToString(cmd.ExecuteScalar())!;
    }

    [Fact]
    public void Initialising_a_missing_database_creates_the_file_with_every_migration()
    {
        var result = NewInitializer().Initialize();

        Assert.True(result.Success, result.Problem?.What);
        Assert.True(File.Exists(DbFile));
        Assert.Equal(ShippedMigrations, Scalar(DbFile, "SELECT COUNT(*) FROM __EFMigrationsHistory"));
        Assert.Equal("2", Scalar(DbFile, "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name IN ('SchemaInfo','AppEvents')"));
    }

    [Fact]
    public void Database_is_in_WAL_mode_and_enforces_foreign_keys()
    {
        NewInitializer().Initialize();

        Assert.Equal("wal", Scalar(DbFile, "PRAGMA journal_mode"));
        using var db = new AdAstraDbContext(new DbContextOptionsBuilder<AdAstraDbContext>().UseSqlite($"Data Source={DbFile};Pooling=False").Options);
        db.Database.OpenConnection();
        Assert.Equal(1, db.Database.SqlQueryRaw<int>("PRAGMA foreign_keys").AsEnumerable().Single());
    }

    [Fact]
    public void Initialising_twice_is_harmless_and_keeps_existing_data()
    {
        NewInitializer().Initialize();
        using (var db = new AdAstraDbContext(new DbContextOptionsBuilder<AdAstraDbContext>().UseSqlite($"Data Source={DbFile};Pooling=False").Options))
        {
            db.AppEvents.Add(new AppEvent { OccurredUtc = new DateTime(2026, 3, 2, 9, 0, 0, DateTimeKind.Utc), Kind = "test", Message = "kept" });
            db.SaveChanges();
        }

        var second = NewInitializer().Initialize();

        Assert.True(second.Success);
        Assert.Equal("1", Scalar(DbFile, "SELECT COUNT(*) FROM AppEvents WHERE Message = 'kept'"));
        Assert.Equal(ShippedMigrations, Scalar(DbFile, "SELECT COUNT(*) FROM __EFMigrationsHistory"));
    }

    [Fact]
    public void A_file_that_is_not_a_database_gives_a_plain_problem_and_is_left_untouched()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(DbFile, "this is not a sqlite database, just text that is long enough to look like a file");
        var before = File.ReadAllText(DbFile);

        var result = NewInitializer().Initialize();

        Assert.False(result.Success);
        Assert.NotNull(result.Problem);
        Assert.Contains("adastra.db", result.Problem.What);          // names the file
        Assert.Contains("not a valid", result.Problem.Why, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("backup", result.Problem.Fix, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(before, File.ReadAllText(DbFile));              // we never "repair" by deleting
    }

    [Fact]
    public void A_folder_that_cannot_be_created_gives_a_plain_problem()
    {
        Directory.CreateDirectory(_folder);
        var blocker = Path.Combine(_folder, "blocker");
        File.WriteAllText(blocker, "a file where a folder is needed");

        var result = NewInitializer(Path.Combine(blocker, "adastra.db")).Initialize();

        Assert.False(result.Success);
        Assert.NotNull(result.Problem);
        Assert.Contains("folder", result.Problem.Why, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("blocker", result.Problem.What);
        Assert.False(string.IsNullOrWhiteSpace(result.Problem.Fix));
    }
}
