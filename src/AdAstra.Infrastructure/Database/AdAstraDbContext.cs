using AdAstra.Application.Data;
using AdAstra.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace AdAstra.Infrastructure.Database;

/// <summary>
/// The one door to the SQLite database (D-027). Screens never run SQL themselves (MASTER-PLAN §7.2).
/// The entities live in AdAstra.Domain; their table mapping is here. Changes go through a migration (`dotnet ef migrations add`).
/// Services reach it only as <see cref="IAppDbContext"/>, one short-lived instance per operation from <see cref="AppDbContextFactory"/> (P04-05).
/// </summary>
public sealed class AdAstraDbContext(DbContextOptions<AdAstraDbContext> options) : DbContext(options), IAppDbContext
{
    public DbSet<SchemaInfo> SchemaInfo => Set<SchemaInfo>();
    public DbSet<AppEvent> AppEvents => Set<AppEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SchemaInfo>(e =>
        {
            e.ToTable("SchemaInfo");
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(100);
        });
        modelBuilder.Entity<AppEvent>(e =>
        {
            e.Property(x => x.Kind).HasMaxLength(50);
        });
    }

    /// <summary>
    /// Builds a context for a database file. Pooling is off so the file is released as soon as the context is disposed
    /// (backup and restore move the file, P04-06/07). Foreign keys are switched on for every connection: SQLite keeps
    /// them off unless each connection asks (https://www.sqlite.org/foreignkeys.html).
    /// </summary>
    public static AdAstraDbContext ForFile(string databaseFile) =>
        new(new DbContextOptionsBuilder<AdAstraDbContext>().UseSqlite(ConnectionString(databaseFile)).Options);

    /// <summary>The one connection string for the database file. The path is passed through the builder, never pasted into text.</summary>
    public static string ConnectionString(string databaseFile) => new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
    {
        DataSource = databaseFile,
        Pooling = false,
        ForeignKeys = true,
    }.ToString();
}

/// <summary>Lets `dotnet ef migrations add` create a context without starting the WPF app.</summary>
public sealed class DesignTimeFactory : IDesignTimeDbContextFactory<AdAstraDbContext>
{
    public AdAstraDbContext CreateDbContext(string[] args) =>
        AdAstraDbContext.ForFile(Path.Combine(Path.GetTempPath(), "adastra-design-time.db"));
}
