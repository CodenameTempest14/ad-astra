using AdAstra.Application.Academic;
using AdAstra.Application.Accounts;
using AdAstra.Application.Data;
using AdAstra.Domain;
using AdAstra.Infrastructure.Database;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace AdAstra.IntegrationTests.Academic;

/// <summary>
/// A real SQLite database made by the normal start-up path, with the academic service and helpers to add accounts
/// directly. Each test class makes its own (a new folder each time). Placeholder names only: no real student data.
/// </summary>
public sealed class AcademicTestBed : IDisposable
{
    public static readonly DateTimeOffset T0 = new(2026, 12, 4, 8, 0, 0, TimeSpan.Zero);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "adastra-it-" + Guid.NewGuid().ToString("N"));
    public string DbFile => Path.Combine(_folder, "adastra.db");
    public IAppDbContextFactory Factory { get; }
    public FakeTimeProvider Clock { get; } = new(T0);
    public AcademicStructureService Service { get; }
    public MyClassesService MyClasses { get; }

    public AcademicTestBed()
    {
        var init = new DatabaseInitializer(DbFile, NullLogger<DatabaseInitializer>.Instance).Initialize();
        Assert.True(init.Success, init.Problem?.What);
        Factory = new AppDbContextFactory(DbFile);
        Service = new AcademicStructureService(Factory, new Guard(Factory, Clock), Clock);
        MyClasses = new MyClassesService(Factory, new Guard(Factory, Clock), Clock);
    }

    /// <summary>A second service on the same file, as after an app restart (nothing kept in memory).</summary>
    public AcademicStructureService FreshService()
    {
        var factory = new AppDbContextFactory(DbFile);
        return new AcademicStructureService(factory, new Guard(factory, Clock), Clock);
    }

    /// <summary>A second my-classes service on the same file, as after an app restart.</summary>
    public MyClassesService FreshMyClasses()
    {
        var factory = new AppDbContextFactory(DbFile);
        return new MyClassesService(factory, new Guard(factory, Clock), Clock);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    public long AddUser(string username, UserStatus status, params Role[] roles)
    {
        using var db = Factory.Create();
        var user = new User { Username = username, DisplayName = "Sample " + username, PasswordHash = "PBKDF2-SHA256$1$AAAA$AAAA", Status = status, CreatedUtc = T0.UtcDateTime };
        foreach (var role in roles) user.Roles.Add(new UserRole { Role = role });
        db.Users.Add(user);
        db.SaveChanges();
        return user.Id;
    }

    public Actor Admin() => new(AddUser("admin" + Guid.NewGuid().ToString("N")[..6], UserStatus.Active, Role.Teacher, Role.Administrator), new HashSet<Role> { Role.Teacher, Role.Administrator });
    public Actor Teacher() => new(AddUser("teacher" + Guid.NewGuid().ToString("N")[..6], UserStatus.Active, Role.Teacher), new HashSet<Role> { Role.Teacher });
    public Actor Student() => new(AddUser("student" + Guid.NewGuid().ToString("N")[..6], UserStatus.Active, Role.Student), new HashSet<Role> { Role.Student });

    public int Count<T>(Func<IAppDbContext, IQueryable<T>> set)
    {
        using var db = Factory.Create();
        return set(db).Count();
    }

    public List<AuditEvent> Audits(string action)
    {
        using var db = Factory.Create();
        return db.AuditEvents.Where(a => a.Action == action).ToList();
    }

    public static DateOnly D(int year, int month, int day) => new(year, month, day);

    /// <summary>School year 2026-2027, 1st Semester, subject CS101, section BSCS 1-A. Returns the ids.</summary>
    public async Task<(long Year, long Term, long Subject, long Section)> BuildBasicAsync(Actor admin)
    {
        var year = await Service.CreateSchoolYearAsync(admin, "2026-2027", D(2026, 8, 1), D(2027, 5, 31));
        var term = await Service.CreateTermAsync(admin, year.Id!.Value, "1st Semester", D(2026, 8, 1), D(2026, 12, 20));
        var subject = await Service.CreateSubjectAsync(admin, "CS101", "Introduction to Programming");
        var section = await Service.CreateSectionAsync(admin, term.Id!.Value, subject.Id!.Value, "BSCS 1-A");
        Assert.True(section.Succeeded, section.Error?.ToString());
        return (year.Id!.Value, term.Id!.Value, subject.Id!.Value, section.Id!.Value);
    }
}
