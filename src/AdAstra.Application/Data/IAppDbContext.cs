using AdAstra.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace AdAstra.Application.Data;

/// <summary>
/// What an application service may do with the database (P04-05, PHASE_PLAN.md point 2). The real context lives in
/// Infrastructure; services see only this. The rules of the pattern:
/// <list type="bullet">
/// <item>One short-lived context per service operation: <c>using var db = factory.Create();</c>. Never kept in a field,
/// never shared between operations or threads.</item>
/// <item>Queries are LINQ, so EF Core always sends values as parameters. No SQL text is built from input
/// (RawSqlConventionTests allows raw SQL only for constant PRAGMAs).</item>
/// <item>A change of several rows is saved with ONE <see cref="SaveChanges"/> call, which SQLite runs as one
/// transaction (all or nothing). When an operation must save in steps, it wraps them in
/// <c>db.Database.BeginTransaction()</c> and commits at the end.</item>
/// <item>No generic repository on top: the DbSets already are one, and a second layer would hide the queries.</item>
/// </list>
/// </summary>
public interface IAppDbContext : IDisposable
{
    DbSet<SchemaInfo> SchemaInfo { get; }
    DbSet<AppEvent> AppEvents { get; }
    DbSet<User> Users { get; }
    DbSet<UserRole> UserRoles { get; }
    DbSet<AuditEvent> AuditEvents { get; }
    DbSet<SystemSetting> SystemSettings { get; }
    DbSet<SchoolYear> SchoolYears { get; }
    DbSet<Term> Terms { get; }
    DbSet<Subject> Subjects { get; }
    DbSet<Section> Sections { get; }
    DbSet<SectionTeacher> SectionTeachers { get; }
    DbSet<Enrolment> Enrolments { get; }
    DbSet<Question> Questions { get; }
    DbSet<TestCase> TestCases { get; }
    DbSet<Assessment> Assessments { get; }
    DbSet<AssessmentQuestion> AssessmentQuestions { get; }
    DbSet<AssessmentTestCase> AssessmentTestCases { get; }
    DbSet<AssessmentSection> AssessmentSections { get; }
    DbSet<Accommodation> Accommodations { get; }
    DbSet<LabPc> LabPcs { get; }
    DbSet<ClientSession> ClientSessions { get; }
    DbSet<Attempt> Attempts { get; }
    DbSet<Draft> Drafts { get; }
    DbSet<Submission> Submissions { get; }
    DbSet<SubmissionResult> SubmissionResults { get; }

    /// <summary>Saves every pending change in one transaction.</summary>
    int SaveChanges();

    /// <inheritdoc cref="SaveChanges"/>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>For explicit transactions (<c>BeginTransaction</c>) only.</summary>
    DatabaseFacade Database { get; }
}

/// <summary>Creates a new <see cref="IAppDbContext"/> for one operation. Registered once (singleton); the contexts it makes are not.</summary>
public interface IAppDbContextFactory
{
    IAppDbContext Create();
}
