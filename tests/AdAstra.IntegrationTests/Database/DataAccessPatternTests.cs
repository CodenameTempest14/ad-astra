using AdAstra.Application.Data;
using AdAstra.Domain;
using AdAstra.Infrastructure.Database;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AdAstra.IntegrationTests.Database;

/// <summary>
/// P04-05 data-access pattern (PHASE_PLAN.md point 2), on real SQLite files:
/// one short-lived context per operation from <see cref="IAppDbContextFactory"/>; foreign keys and WAL on;
/// values always sent as parameters; a change of several rows is all-or-nothing.
/// </summary>
[Trait("Category", "Integration")]
public sealed class DataAccessPatternTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "adastra-it-" + Guid.NewGuid().ToString("N"));
    private string DbFile => Path.Combine(_folder, "adastra.db");
    private readonly IAppDbContextFactory _factory;

    public DataAccessPatternTests()
    {
        var init = new DatabaseInitializer(DbFile, NullLogger<DatabaseInitializer>.Instance).Initialize();
        Assert.True(init.Success, init.Problem?.What);
        _factory = new AppDbContextFactory(DbFile);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private static AppEvent Event(string message) =>
        new() { OccurredUtc = new DateTime(2026, 12, 3, 8, 0, 0, DateTimeKind.Utc), Kind = "Test", Message = message };

    [Fact]
    public void Every_context_from_the_factory_enforces_foreign_keys_and_uses_WAL()
    {
        using var db = _factory.Create();
        db.Database.OpenConnection();
        Assert.Equal(1, db.Database.SqlQueryRaw<int>("PRAGMA foreign_keys").AsEnumerable().Single());
        Assert.Equal("wal", db.Database.SqlQueryRaw<string>("PRAGMA journal_mode").AsEnumerable().Single());
    }

    [Fact]
    public void Each_create_gives_a_new_context_and_disposing_it_releases_the_file()
    {
        var first = _factory.Create();
        var second = _factory.Create();
        Assert.NotSame(first, second);
        first.Dispose();
        second.Dispose();

        // Pooling is off: with every context disposed, nothing holds the file open, so it can be moved
        // (the restore in P04-07 depends on this).
        File.Move(DbFile, DbFile + ".moved");
        File.Move(DbFile + ".moved", DbFile);
    }

    [Fact]
    public void A_value_that_looks_like_SQL_is_stored_and_found_as_plain_text()
    {
        const string hostile = "x'); DROP TABLE AppEvents; --";
        using (var db = _factory.Create())
        {
            db.AppEvents.Add(Event(hostile));
            db.SaveChanges();
        }

        using (var db = _factory.Create())
        {
            Assert.Equal(hostile, db.AppEvents.Single(e => e.Message == hostile).Message);
            Assert.Equal(1, db.AppEvents.Count());   // the table is still there
        }
    }

    [Fact]
    public void One_SaveChanges_is_all_or_nothing()
    {
        using (var db = _factory.Create())
        {
            db.SchemaInfo.Add(new SchemaInfo { Key = "Taken", Value = "1" });
            db.SaveChanges();
        }

        using (var db = _factory.Create())
        {
            db.AppEvents.Add(Event("must not survive"));
            db.SchemaInfo.Add(new SchemaInfo { Key = "Taken", Value = "2" });   // duplicate primary key
            Assert.Throws<DbUpdateException>(() => db.SaveChanges());
        }

        using (var db = _factory.Create())
        {
            Assert.Empty(db.AppEvents);
            Assert.Equal("1", db.SchemaInfo.Single(s => s.Key == "Taken").Value);
        }
    }

    [Fact]
    public void An_explicit_transaction_that_is_not_committed_leaves_nothing_behind()
    {
        using (var db = _factory.Create())
        using (db.Database.BeginTransaction())
        {
            db.AppEvents.Add(Event("step 1"));
            db.SaveChanges();
            db.AppEvents.Add(Event("step 2"));
            db.SaveChanges();
            // no Commit(): disposing the transaction rolls both steps back
        }

        using var check = _factory.Create();
        Assert.Empty(check.AppEvents);
    }
}
