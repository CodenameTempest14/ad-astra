using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace AdAstra.Infrastructure.Database;

/// <summary>
/// The one door to the SQLite database (D-027). Screens never run SQL themselves (MASTER-PLAN §7.2).
/// The schema is defined by the classes in Entities.cs; changes go through a migration (`dotnet ef migrations add`).
/// </summary>
public sealed class AdAstraDbContext(DbContextOptions<AdAstraDbContext> options) : DbContext(options)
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

    /// <summary>Builds a context for a database file. Pooling is off so the file is released as soon as the context is disposed.</summary>
    public static AdAstraDbContext ForFile(string databaseFile) =>
        new(new DbContextOptionsBuilder<AdAstraDbContext>().UseSqlite($"Data Source={databaseFile};Pooling=False").Options);
}

/// <summary>Lets `dotnet ef migrations add` create a context without starting the WPF app.</summary>
public sealed class DesignTimeFactory : IDesignTimeDbContextFactory<AdAstraDbContext>
{
    public AdAstraDbContext CreateDbContext(string[] args) =>
        AdAstraDbContext.ForFile(Path.Combine(Path.GetTempPath(), "adastra-design-time.db"));
}
