using AdAstra.Application.Data;
using AdAstra.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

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
    public DbSet<User> Users => Set<User>();
    public DbSet<UserRole> UserRoles => Set<UserRole>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    public DbSet<SystemSetting> SystemSettings => Set<SystemSetting>();

    /// <summary>
    /// SQLite keeps a DateTime as text without a zone, so EF reads it back as "Unspecified". Every time in this
    /// database is UTC (DATABASE.md §1), so it is marked UTC on the way out; a later ToUniversalTime() then can't
    /// shift it by the PC's offset. Storage is unchanged (same TEXT column), so this needs no migration.
    /// </summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<DateTime?>().HaveConversion<UtcDateTimeConverter>();
    }

    private sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
        toDb => toDb.Kind == DateTimeKind.Local ? toDb.ToUniversalTime() : toDb,
        fromDb => DateTime.SpecifyKind(fromDb, DateTimeKind.Utc));

    /// <summary>A CHECK constraint that allows exactly the names of an enum, so the database refuses any other word.</summary>
    private static string OneOf<TEnum>(string column) where TEnum : struct, Enum =>
        $"\"{column}\" IN ({string.Join(", ", Enum.GetNames<TEnum>().Select(n => $"'{n}'"))})";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // P04-01 accounts tables (DATABASE.md §2.1). Enums are stored as their names (readable rows, safe to reorder
        // in code) and fenced by CHECK constraints. Foreign keys never cascade: users are deactivated, not deleted.
        modelBuilder.Entity<User>(e =>
        {
            e.ToTable("Users", t => t.HasCheckConstraint("CK_Users_Status", OneOf<UserStatus>("Status")));
            e.Property(x => x.Username).HasMaxLength(100).UseCollation("NOCASE");   // NOCASE folds ASCII letters only
            e.HasIndex(x => x.Username).IsUnique();
            e.Property(x => x.DisplayName).HasMaxLength(200);
            e.Property(x => x.PasswordHash).HasMaxLength(256);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.ThemeId).HasMaxLength(50);
            e.HasMany(x => x.Roles).WithOne().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<UserRole>(e =>
        {
            e.ToTable("UserRoles", t => t.HasCheckConstraint("CK_UserRoles_Role", OneOf<Role>("Role")));
            e.HasKey(x => new { x.UserId, x.Role });
            e.Property(x => x.Role).HasConversion<string>().HasMaxLength(20);
        });
        modelBuilder.Entity<AuditEvent>(e =>
        {
            e.ToTable("AuditEvents", t => t.HasCheckConstraint("CK_AuditEvents_Outcome", OneOf<AuditOutcome>("Outcome")));
            e.Property(x => x.Action).HasMaxLength(50);
            e.Property(x => x.TargetType).HasMaxLength(50);
            e.Property(x => x.TargetId).HasMaxLength(100);
            e.Property(x => x.Outcome).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Details).HasMaxLength(500);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.ActorUserId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.OccurredUtc);   // the audit list is read newest first
        });
        modelBuilder.Entity<SystemSetting>(e =>
        {
            e.ToTable("SystemSettings");
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(100);
        });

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
