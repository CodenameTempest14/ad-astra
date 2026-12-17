using System.Text;
using AdAstra.Application.Academic;
using AdAstra.Application.Accounts;
using AdAstra.Application.Data;
using AdAstra.Application.Import;
using AdAstra.Application.SystemSettings;
using AdAstra.Domain;
using AdAstra.Infrastructure.Database;
using AdAstra.Infrastructure.Security;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace AdAstra.IntegrationTests.Acceptance;

/// <summary>
/// Every Phase 4 service built on ONE real SQLite file made by the normal start-up path (<see cref="DatabaseInitializer"/>),
/// the way <c>App.xaml.cs</c> wires them. <see cref="Restart"/> drops every connection and builds all of them again on the
/// same file, as a closed and re-opened app would: nothing survives in memory. Placeholder names only.
/// </summary>
public sealed class PhaseFourBed : IDisposable
{
    public static readonly DateTimeOffset T0 = new(2026, 12, 7, 8, 0, 0, TimeSpan.Zero);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "adastra-it-" + Guid.NewGuid().ToString("N"));
    public string DbFile => Path.Combine(_folder, "adastra.db");
    public string BackupFolder => Path.Combine(_folder, "backups");

    public FakeTimeProvider Clock { get; } = new(T0);
    public Pbkdf2PasswordHasher Hasher { get; } = new(iterations: 1000);   // the real algorithm, fewer rounds for speed
    public CurrentSession Session { get; private set; } = new();

    public IAppDbContextFactory Factory { get; private set; } = null!;
    public DatabaseInitializer Initializer { get; private set; } = null!;
    public Guard Guard { get; private set; } = null!;
    public AuthenticationService Auth { get; private set; } = null!;
    public AccountAdministrationService Accounts { get; private set; } = null!;
    public AcademicStructureService Academic { get; private set; } = null!;
    public MyClassesService MyClasses { get; private set; } = null!;
    public AdAstra.Application.Assessments.QuestionService Questions { get; private set; } = null!;
    public AdAstra.Application.Assessments.TestCaseService TestCases { get; private set; } = null!;
    public AdAstra.Application.Assessments.AssessmentService Assessments { get; private set; } = null!;
    public AdAstra.Application.Assessments.ReferenceSolutionService ReferenceSolutions { get; private set; } = null!;
    public AdAstra.Application.Dashboard.TeacherDashboardService Dashboard { get; private set; } = null!;
    public ClassListImportService Import { get; private set; } = null!;
    public SystemSettingsService Settings { get; private set; } = null!;
    public SqliteBackupService Backup { get; private set; } = null!;
    public AdAstra.Application.Network.LabPcService LabPcs { get; private set; } = null!;
    public AdAstra.Application.Network.PackageExportService Packages { get; private set; } = null!;
    public AdAstra.Application.Network.MyAssessmentsService MyAssessments { get; private set; } = null!;
    public AdAstra.Application.Network.AttemptService Attempts { get; private set; } = null!;

    public PhaseFourBed() => Open();

    /// <summary>As if the app were closed and started again: every pooled connection closed, every service new.</summary>
    public void Restart()
    {
        SqliteConnection.ClearAllPools();
        Session = new CurrentSession();
        Open();
    }

    private void Open()
    {
        Initializer = new DatabaseInitializer(DbFile, NullLogger<DatabaseInitializer>.Instance);
        var init = Initializer.Initialize();
        Assert.True(init.Success, init.Problem?.What);
        Factory = new AppDbContextFactory(DbFile);
        Guard = new Guard(Factory, Clock);
        Auth = new AuthenticationService(Factory, Hasher, Clock, Guard);
        Accounts = new AccountAdministrationService(Factory, Guard, Hasher, Clock);
        Academic = new AcademicStructureService(Factory, Guard, Clock);
        MyClasses = new MyClassesService(Factory, Guard, Clock);
        Questions = new AdAstra.Application.Assessments.QuestionService(Factory, Guard, Clock);
        TestCases = new AdAstra.Application.Assessments.TestCaseService(Factory, Guard, Clock);
        Assessments = new AdAstra.Application.Assessments.AssessmentService(Factory, Guard, Clock);
        ReferenceSolutions = new AdAstra.Application.Assessments.ReferenceSolutionService(Factory, Guard, new AdAstra.IntegrationTests.Assessments.ScriptedExecutor(), Clock,
            NullLogger<AdAstra.Application.Assessments.ReferenceSolutionService>.Instance);   // scripted engine: no toolchain needed here
        Dashboard = new AdAstra.Application.Dashboard.TeacherDashboardService(Factory, Guard, MyClasses, Clock);
        Import = new ClassListImportService(Factory, Guard, Hasher, Clock);
        Settings = new SystemSettingsService(Factory, Guard, Clock);
        Backup = new SqliteBackupService(DbFile, BackupFolder, Guard, Factory, Session, Initializer, Clock, NullLogger<SqliteBackupService>.Instance);
        LabPcs = new AdAstra.Application.Network.LabPcService(Factory, Guard, Clock);   // P6 (s92), F-ADM-15
        Packages = new AdAstra.Application.Network.PackageExportService(Factory, Guard, Clock);   // P06-16 (s113), F-PLT-03
        MyAssessments = new AdAstra.Application.Network.MyAssessmentsService(Factory, Guard, Clock);   // P6 (s94)
        Attempts = new AdAstra.Application.Network.AttemptService(Factory, Guard, Clock);              // P6 (s95)
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    /// <summary>An account written straight to the database with a real hash of <paramref name="password"/>.</summary>
    public Actor AddUser(string username, string password, UserStatus status, params Role[] roles)
    {
        using var db = Factory.Create();
        var user = new User { Username = username, DisplayName = "Sample " + username, PasswordHash = Hasher.Hash(password), Status = status, CreatedUtc = T0.UtcDateTime };
        foreach (var role in roles) user.Roles.Add(new UserRole { Role = role });
        db.Users.Add(user);
        db.SaveChanges();
        return new Actor(user.Id, roles.ToHashSet());
    }

    public List<AuditEvent> Audit()
    {
        using var db = Factory.Create();
        return db.AuditEvents.OrderBy(a => a.Id).ToList();
    }

    /// <summary>
    /// Every row of every table except the audit log, as text, read with plain SQL (not through EF), plus the names of
    /// the files in the backup folder. Two equal snapshots = nothing was changed.
    /// </summary>
    public string Snapshot()
    {
        var text = new StringBuilder();
        using (var connection = new SqliteConnection($"Data Source={DbFile};Pooling=False"))
        {
            connection.Open();
            var tables = new List<string>();
            using (var list = connection.CreateCommand())
            {
                list.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' AND name <> 'AuditEvents' ORDER BY name";
                using var reader = list.ExecuteReader();
                while (reader.Read()) tables.Add(reader.GetString(0));
            }
            foreach (var table in tables)
            {
                text.Append('[').Append(table).AppendLine("]");
                using var select = connection.CreateCommand();
                select.CommandText = $"SELECT * FROM \"{table}\" ORDER BY rowid";   // names come from sqlite_master, not from input
                using var reader = select.ExecuteReader();
                while (reader.Read())
                {
                    for (var i = 0; i < reader.FieldCount; i++) text.Append(reader.IsDBNull(i) ? "<null>" : Convert.ToString(reader.GetValue(i), System.Globalization.CultureInfo.InvariantCulture)).Append('|');
                    text.AppendLine();
                }
            }
        }
        text.AppendLine("[backups]");
        if (Directory.Exists(BackupFolder))
            foreach (var file in Directory.GetFiles(BackupFolder).Order(StringComparer.Ordinal)) text.AppendLine(Path.GetFileName(file));
        return text.ToString();
    }
}
