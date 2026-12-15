using AdAstra.Application.Data;
using AdAstra.Application.Execution;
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
    public DbSet<SchoolYear> SchoolYears => Set<SchoolYear>();
    public DbSet<Term> Terms => Set<Term>();
    public DbSet<Subject> Subjects => Set<Subject>();
    public DbSet<Section> Sections => Set<Section>();
    public DbSet<SectionTeacher> SectionTeachers => Set<SectionTeacher>();
    public DbSet<Enrolment> Enrolments => Set<Enrolment>();
    public DbSet<Question> Questions => Set<Question>();
    public DbSet<TestCase> TestCases => Set<TestCase>();
    public DbSet<Assessment> Assessments => Set<Assessment>();
    public DbSet<AssessmentQuestion> AssessmentQuestions => Set<AssessmentQuestion>();
    public DbSet<AssessmentTestCase> AssessmentTestCases => Set<AssessmentTestCase>();
    public DbSet<AssessmentSection> AssessmentSections => Set<AssessmentSection>();
    public DbSet<Accommodation> Accommodations => Set<Accommodation>();
    public DbSet<LabPc> LabPcs => Set<LabPc>();
    public DbSet<ClientSession> ClientSessions => Set<ClientSession>();
    public DbSet<Attempt> Attempts => Set<Attempt>();
    public DbSet<Draft> Drafts => Set<Draft>();
    public DbSet<Submission> Submissions => Set<Submission>();
    public DbSet<SubmissionResult> SubmissionResults => Set<SubmissionResult>();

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

        // F-ADM-04 academic structure (DATABASE.md §2.1, "keys and delete rules", s52). Dates are DateOnly, stored as
        // ISO yyyy-MM-dd text, so the CHECK "StartsOn" < "EndsOn" compares them in date order. Every parent→child key
        // is RESTRICT (a used year, term or subject can't be deleted) except Sections → SectionTeachers/Enrolments,
        // which CASCADE: those rows only say who is in the class. Keys to Users are RESTRICT, like every other table.
        const string datesInOrder = "\"StartsOn\" < \"EndsOn\"";
        modelBuilder.Entity<SchoolYear>(e =>
        {
            e.ToTable("SchoolYears", t => t.HasCheckConstraint("CK_SchoolYears_Dates", datesInOrder));
            e.Property(x => x.Name).HasMaxLength(50).UseCollation("NOCASE");
            e.HasIndex(x => x.Name).IsUnique();
        });
        modelBuilder.Entity<Term>(e =>
        {
            e.ToTable("Terms", t =>
            {
                t.HasCheckConstraint("CK_Terms_Dates", datesInOrder);
                t.HasCheckConstraint("CK_Terms_Status", OneOf<TermStatus>("Status"));
            });
            e.Property(x => x.Name).HasMaxLength(50).UseCollation("NOCASE");
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => new { x.SchoolYearId, x.Name }).IsUnique();
            e.HasOne<SchoolYear>().WithMany().HasForeignKey(x => x.SchoolYearId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<Subject>(e =>
        {
            e.ToTable("Subjects");
            e.Property(x => x.Code).HasMaxLength(20).UseCollation("NOCASE");
            e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.Name).HasMaxLength(200);
        });
        modelBuilder.Entity<Section>(e =>
        {
            e.ToTable("Sections");
            e.Property(x => x.Name).HasMaxLength(100).UseCollation("NOCASE");
            e.HasIndex(x => new { x.TermId, x.SubjectId, x.Name }).IsUnique();
            e.HasOne<Term>().WithMany().HasForeignKey(x => x.TermId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Subject>().WithMany().HasForeignKey(x => x.SubjectId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<SectionTeacher>(e =>
        {
            e.ToTable("SectionTeachers");
            e.HasKey(x => new { x.SectionId, x.TeacherUserId });
            e.HasOne<Section>().WithMany().HasForeignKey(x => x.SectionId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.TeacherUserId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<Enrolment>(e =>
        {
            e.ToTable("Enrolments");
            e.HasKey(x => new { x.SectionId, x.StudentUserId });
            e.HasOne<Section>().WithMany().HasForeignKey(x => x.SectionId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.StudentUserId).OnDelete(DeleteBehavior.Restrict);
        });

        // P05-01 assessment builder (DATABASE.md §2.2, D-012, D-044). Words owned by the execution engine are text
        // columns fenced by CHECKs built from its enums. A bank question used by an assessment cannot be deleted
        // (RESTRICT); things that only exist inside their parent go with it (CASCADE): a question's tests, an
        // assessment's items, frozen tests, class windows and accommodations. Keys to Users and Sections are RESTRICT.
        // EF Core stores a decimal as TEXT ("25.0"): a CHECK must CAST it, or SQLite compares text with text (s68 finding:
        // "5.0" <= 100 was false and "0.0" > 0 was true). Corrected inside the unreleased Assessments migration.
        const string weightPositive = "CAST(\"Weight\" AS REAL) > 0";
        modelBuilder.Entity<Question>(e =>
        {
            e.ToTable("Questions", t =>
            {
                t.HasCheckConstraint("CK_Questions_Difficulty", OneOf<QuestionDifficulty>("Difficulty"));
                t.HasCheckConstraint("CK_Questions_ScoringMode", OneOf<ScoringMode>("ScoringMode"));
            });
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.Language).HasMaxLength(20);
            e.Property(x => x.Difficulty).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Tags).HasMaxLength(500);
            e.Property(x => x.ScoringMode).HasMaxLength(20);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.OwnerUserId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.OwnerUserId, x.Title });
        });
        modelBuilder.Entity<TestCase>(e =>
        {
            e.ToTable("TestCases", t =>
            {
                t.HasCheckConstraint("CK_TestCases_Weight", weightPositive);
                t.HasCheckConstraint("CK_TestCases_ComparisonKind", OneOf<ComparisonKind>("ComparisonKind"));
            });
            e.Property(x => x.ComparisonKind).HasMaxLength(30);
            e.HasIndex(x => new { x.QuestionId, x.Position }).IsUnique();
            e.HasOne<Question>().WithMany().HasForeignKey(x => x.QuestionId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<Assessment>(e =>
        {
            e.ToTable("Assessments", t =>
            {
                t.HasCheckConstraint("CK_Assessments_Mode", OneOf<AssessmentMode>("Mode"));
                t.HasCheckConstraint("CK_Assessments_Status", OneOf<AssessmentStatus>("Status"));
                t.HasCheckConstraint("CK_Assessments_FeedbackRelease", OneOf<FeedbackRelease>("FeedbackRelease"));
                t.HasCheckConstraint("CK_Assessments_Penalty", "CAST(\"PenaltyPercent\" AS REAL) >= 0 AND CAST(\"PenaltyPercent\" AS REAL) <= 100");
                t.HasCheckConstraint("CK_Assessments_MaxSubmissions", "\"MaxSubmissions\" IS NULL OR \"MaxSubmissions\" >= 1");
            });
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.Mode).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.FeedbackRelease).HasConversion<string>().HasMaxLength(20);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.OwnerUserId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.OwnerUserId, x.Status });
        });
        modelBuilder.Entity<AssessmentQuestion>(e =>
        {
            e.ToTable("AssessmentQuestions", t => t.HasCheckConstraint("CK_AssessmentQuestions_Points", "CAST(\"Points\" AS REAL) > 0"));
            e.Property(x => x.FrozenTitle).HasMaxLength(200);
            e.Property(x => x.FrozenLanguage).HasMaxLength(20);
            e.Property(x => x.FrozenScoringMode).HasMaxLength(20);
            e.HasIndex(x => new { x.AssessmentId, x.Position }).IsUnique();
            e.HasIndex(x => new { x.AssessmentId, x.QuestionId }).IsUnique();
            e.HasOne<Assessment>().WithMany().HasForeignKey(x => x.AssessmentId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Question>().WithMany().HasForeignKey(x => x.QuestionId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<AssessmentTestCase>(e =>
        {
            e.ToTable("AssessmentTestCases", t =>
            {
                t.HasCheckConstraint("CK_AssessmentTestCases_Weight", weightPositive);
                t.HasCheckConstraint("CK_AssessmentTestCases_ComparisonKind", OneOf<ComparisonKind>("ComparisonKind"));
            });
            e.Property(x => x.ComparisonKind).HasMaxLength(30);
            e.HasIndex(x => new { x.AssessmentQuestionId, x.Position }).IsUnique();
            e.HasOne<AssessmentQuestion>().WithMany().HasForeignKey(x => x.AssessmentQuestionId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<AssessmentSection>(e =>
        {
            e.ToTable("AssessmentSections", t =>
            {
                t.HasCheckConstraint("CK_AssessmentSections_Window", "\"OpensUtc\" IS NULL OR \"ClosesUtc\" IS NULL OR \"OpensUtc\" < \"ClosesUtc\"");
                t.HasCheckConstraint("CK_AssessmentSections_TimeLimit", "\"TimeLimitMinutes\" IS NULL OR \"TimeLimitMinutes\" >= 1");
            });
            e.HasKey(x => new { x.AssessmentId, x.SectionId });
            e.HasOne<Assessment>().WithMany().HasForeignKey(x => x.AssessmentId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Section>().WithMany().HasForeignKey(x => x.SectionId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<Accommodation>(e =>
        {
            e.ToTable("Accommodations", t =>
            {
                t.HasCheckConstraint("CK_Accommodations_ExtraMinutes", "\"ExtraMinutes\" >= 0");
                t.HasCheckConstraint("CK_Accommodations_Window", "\"OpensUtc\" IS NULL OR \"ClosesUtc\" IS NULL OR \"OpensUtc\" < \"ClosesUtc\"");
            });
            e.HasIndex(x => new { x.AssessmentId, x.StudentUserId }).IsUnique();
            e.HasOne<Assessment>().WithMany().HasForeignKey(x => x.AssessmentId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.StudentUserId).OnDelete(DeleteBehavior.Restrict);
        });

        // P6 plan step 3, classroom network (DATABASE.md §2.3, D-047, D-048; s91). The rules a race between two requests
        // could break are the DATABASE's job, not only the service's: one attempt per student and assessment (two
        // starts make one row), a submission key unique inside its attempt (a re-sent submission finds the first;
        // scoped so another student's key neither collides nor leaks), numbered submissions, one result per frozen
        // test, one draft per question, unique token hashes. Status words are fenced by CHECKs and each state's time
        // column must agree with it. An attempt's drafts, submissions and results go with it (CASCADE: only a
        // deliberate term delete, D-016, removes attempts); everything they point at is RESTRICT, so student work blocks
        // the delete of its assessment, frozen question, frozen test, student or lab PC.
        modelBuilder.Entity<LabPc>(e =>
        {
            e.ToTable("LabPcs");
            e.Property(x => x.Name).HasMaxLength(64).UseCollation("NOCASE");
            e.HasIndex(x => x.Name).IsUnique();
        });
        modelBuilder.Entity<ClientSession>(e =>
        {
            e.ToTable("ClientSessions", t =>
            {
                t.HasCheckConstraint("CK_ClientSessions_TokenHash", "length(\"TokenHash\") = 64");
                t.HasCheckConstraint("CK_ClientSessions_Expiry", "\"ExpiresUtc\" > \"CreatedUtc\"");
            });
            e.Property(x => x.TokenHash).HasMaxLength(64);
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<LabPc>().WithMany().HasForeignKey(x => x.LabPcId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<Attempt>(e =>
        {
            e.ToTable("Attempts", t =>
            {
                t.HasCheckConstraint("CK_Attempts_Status", OneOf<AttemptStatus>("Status"));
                t.HasCheckConstraint("CK_Attempts_Deadline", "\"DeadlineUtc\" IS NULL OR \"DeadlineUtc\" > \"StartedUtc\"");
                t.HasCheckConstraint("CK_Attempts_Finished",
                    "(\"Status\" = 'InProgress') = (\"FinishedUtc\" IS NULL) AND (\"FinishedUtc\" IS NULL OR \"FinishedUtc\" >= \"StartedUtc\")");
            });
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => new { x.AssessmentId, x.StudentUserId }).IsUnique();
            e.HasIndex(x => x.StudentUserId);
            e.HasOne<Assessment>().WithMany().HasForeignKey(x => x.AssessmentId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.StudentUserId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<Draft>(e =>
        {
            e.ToTable("Drafts");
            e.HasKey(x => new { x.AttemptId, x.AssessmentQuestionId });
            e.HasOne<Attempt>().WithMany().HasForeignKey(x => x.AttemptId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<AssessmentQuestion>().WithMany().HasForeignKey(x => x.AssessmentQuestionId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<Submission>(e =>
        {
            e.ToTable("Submissions", t =>
            {
                t.HasCheckConstraint("CK_Submissions_Status", OneOf<SubmissionStatus>("Status"));
                t.HasCheckConstraint("CK_Submissions_Number", "\"Number\" >= 1");
                t.HasCheckConstraint("CK_Submissions_Graded",
                    "(\"Status\" = 'Graded') = (\"GradedUtc\" IS NOT NULL) AND (\"Status\" = 'Graded') = (\"Score\" IS NOT NULL)");
                t.HasCheckConstraint("CK_Submissions_Score", "\"Score\" IS NULL OR CAST(\"Score\" AS REAL) >= 0");
            });
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => new { x.AttemptId, x.IdempotencyKey }).IsUnique();
            e.HasIndex(x => new { x.AttemptId, x.AssessmentQuestionId, x.Number }).IsUnique();
            e.HasIndex(x => x.Status);   // the grading worker reads the Queued rows
            e.HasOne<Attempt>().WithMany().HasForeignKey(x => x.AttemptId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<AssessmentQuestion>().WithMany().HasForeignKey(x => x.AssessmentQuestionId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<SubmissionResult>(e =>
        {
            e.ToTable("SubmissionResults", t =>
            {
                t.HasCheckConstraint("CK_SubmissionResults_Outcome", OneOf<ExecutionOutcome>("Outcome"));
                t.HasCheckConstraint("CK_SubmissionResults_Verdict", OneOf<TestVerdict>("Verdict"));
            });
            e.Property(x => x.Outcome).HasMaxLength(30);
            e.Property(x => x.Verdict).HasMaxLength(20);
            e.HasIndex(x => new { x.SubmissionId, x.AssessmentTestCaseId }).IsUnique();
            e.HasOne<Submission>().WithMany().HasForeignKey(x => x.SubmissionId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<AssessmentTestCase>().WithMany().HasForeignKey(x => x.AssessmentTestCaseId).OnDelete(DeleteBehavior.Restrict);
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
