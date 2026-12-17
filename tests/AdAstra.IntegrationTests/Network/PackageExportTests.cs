using System.Text;
using System.Text.Json;
using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Application.Execution;
using AdAstra.Application.Network;
using AdAstra.Domain;
using AdAstra.IntegrationTests.Academic;
using Xunit;

namespace AdAstra.IntegrationTests.Network;

/// <summary>
/// P06-16 (s113, F-PLT-03, D-050): the teacher exports one published assessment for one class as an encrypted package
/// with no hidden tests. The rules: <see cref="Permission.ManageAssessments"/>; the owner's own assessment only (another
/// teacher's, a missing one, a missing class or a class it is not given to all answer NotFound, so ids do not leak);
/// published only (a draft has no frozen copy, a closed exam is over); a passphrase of at least ten characters; one
/// <c>PackageExported</c> audit row that names the assessment, the class and the package, never the passphrase.
/// </summary>
[Trait("Category", "Integration")]
public sealed class PackageExportTests : IDisposable
{
    private const string Passphrase = "room-3-friday-quiz";
    private const string HiddenInput = "SENTINEL-HIDDEN-INPUT-91aa";
    private const string HiddenExpected = "SENTINEL-HIDDEN-EXPECTED-2e4f";
    private const string SolutionMark = "SENTINEL-SOLUTION-77c1";

    private readonly AcademicTestBed _bed = new();
    private readonly QuestionService _questions;
    private readonly TestCaseService _tests;
    private readonly AssessmentService _assessments;
    private readonly PackageExportService _export;
    private readonly Actor _owner;

    public PackageExportTests()
    {
        var guard = new Guard(_bed.Factory, _bed.Clock);
        _questions = new QuestionService(_bed.Factory, guard, _bed.Clock);
        _tests = new TestCaseService(_bed.Factory, guard, _bed.Clock);
        _assessments = new AssessmentService(_bed.Factory, guard, _bed.Clock);
        _export = new PackageExportService(_bed.Factory, guard, _bed.Clock);
        _owner = _bed.Teacher();
    }

    public void Dispose() => _bed.Dispose();

    private static readonly DateTime Opens = new(2026, 12, 18, 1, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Closes = new(2026, 12, 18, 3, 0, 0, DateTimeKind.Utc);

    /// <summary>A published two-question exam (one visible and two hidden tests each) given to one class; returns (assessment, class).</summary>
    private async Task<(long Assessment, long Section)> PublishedAndGivenAsync(AssessmentStatus status = AssessmentStatus.Published, bool publish = true)
    {
        var assessment = (await _assessments.CreateAsync(_owner, new("Loops quiz", "Answer both.", AssessmentMode.Exam, 3, 0m, FeedbackRelease.AfterClose))).Id!.Value;
        for (var n = 1; n <= 2; n++)
        {
            var q = (await _questions.CreateAsync(_owner, new($"Q{n}", "Add two numbers.", "# starter", "python", QuestionDifficulty.Easy, "", false, ScoringMode.PartialCredit, $"print('{SolutionMark}')"))).Id!.Value;
            Assert.True((await _tests.AddAsync(_owner, q, new("1 2", "3", false, ComparisonKind.IgnoreTrailingWhitespace, 0, 0, 1m))).Succeeded);
            Assert.True((await _tests.AddAsync(_owner, q, new(HiddenInput, HiddenExpected, true, ComparisonKind.Exact, 0, 0, 2m))).Succeeded);
            Assert.True((await _tests.AddAsync(_owner, q, new(HiddenInput + "-b", HiddenExpected + "-b", true, ComparisonKind.Exact, 0, 0, 1m))).Succeeded);
            using (var db = _bed.Factory.Create()) { db.Questions.Single(x => x.Id == q).IsReady = true; db.SaveChanges(); }
            Assert.True((await _assessments.AddQuestionAsync(_owner, assessment, q, 5m)).Succeeded);
        }
        if (publish) Assert.True((await _assessments.PublishAsync(_owner, assessment)).Succeeded);

        var ids = await _bed.BuildBasicAsync(_bed.Admin());
        using (var db = _bed.Factory.Create())
        {
            db.AssessmentSections.Add(new AssessmentSection { AssessmentId = assessment, SectionId = ids.Section, OpensUtc = Opens, ClosesUtc = Closes, TimeLimitMinutes = 60 });
            var a = db.Assessments.Single(x => x.Id == assessment);
            a.MaxRunsPerQuestion = 10;
            if (publish && status != AssessmentStatus.Published) a.Status = status;
            db.SaveChanges();
        }
        return (assessment, ids.Section);
    }

    [Fact]
    public async Task The_owner_exports_a_published_exam_for_a_class_and_the_package_opens_with_the_passphrase()
    {
        var (assessment, section) = await PublishedAndGivenAsync();

        var result = await _export.ExportAssessmentAsync(_owner, assessment, section, Passphrase);

        Assert.True(result.Succeeded, result.Error?.ToString());
        var opened = PackageFile.OpenAssessment(result.File!, Passphrase);
        Assert.True(opened.Opened, opened.Error?.ToString());
        var p = opened.Content!;
        Assert.Equal(result.PackageId, p.PackageId);
        Assert.Equal(_bed.Clock.GetUtcNow().UtcDateTime, p.ExportedUtc);
        Assert.Equal((assessment, section, "CS101 BSCS 1-A"), (p.AssessmentId, p.SectionId, p.ClassName));
        Assert.Equal(("Loops quiz", "Answer both.", AssessmentMode.Exam), (p.Title, p.Instructions, p.Mode));
        Assert.Equal((Opens, Closes, 60), (p.OpensUtc, p.ClosesUtc, p.TimeLimitMinutes));
        Assert.Equal(DateTimeKind.Utc, p.OpensUtc!.Value.Kind);
        Assert.Equal((3, 10), (p.MaxSubmissions, p.MaxRunsPerQuestion));
        Assert.Equal([1, 2], p.Questions.Select(q => q.Position));
        foreach (var q in p.Questions)
        {
            Assert.Equal(("python", "# starter", 5m), (q.Language, q.StarterCode, q.Points));
            var visible = Assert.Single(q.Tests.Visible);
            Assert.Equal(("1 2", "3"), (visible.Input, visible.ExpectedOutput));
            Assert.Equal(2, q.Tests.HiddenCount);
        }
    }

    [Fact]
    public async Task The_file_name_names_the_exam_and_the_class_and_is_safe_on_windows()
    {
        var (assessment, section) = await PublishedAndGivenAsync();

        var result = await _export.ExportAssessmentAsync(_owner, assessment, section, Passphrase);

        Assert.Equal("Loops quiz - CS101 BSCS 1-A.adastra-exam", result.FileName);
        Assert.True(result.FileName!.IndexOfAny(Path.GetInvalidFileNameChars()) < 0);
    }

    [Fact]
    public async Task No_hidden_test_and_no_reference_solution_is_in_the_package_opened_or_not()
    {
        var (assessment, section) = await PublishedAndGivenAsync();

        var result = await _export.ExportAssessmentAsync(_owner, assessment, section, Passphrase);

        var opened = JsonSerializer.Serialize(PackageFile.OpenAssessment(result.File!, Passphrase).Content, JsonSerializerOptions.Web);
        var raw = Encoding.Latin1.GetString(result.File!);
        foreach (var s in new[] { HiddenInput, HiddenExpected, SolutionMark })
        {
            Assert.DoesNotContain(s, opened);
            Assert.DoesNotContain(s, raw);
        }
    }

    [Fact]
    public async Task Each_export_is_a_new_package()
    {
        var (assessment, section) = await PublishedAndGivenAsync();

        var a = await _export.ExportAssessmentAsync(_owner, assessment, section, Passphrase);
        var b = await _export.ExportAssessmentAsync(_owner, assessment, section, Passphrase);

        Assert.NotEqual(a.PackageId, b.PackageId);
    }

    [Fact]
    public async Task One_audit_row_names_the_exam_the_class_and_the_package_but_never_the_passphrase()
    {
        var (assessment, section) = await PublishedAndGivenAsync();

        var result = await _export.ExportAssessmentAsync(_owner, assessment, section, Passphrase);

        var row = Assert.Single(_bed.Audits("PackageExported"));
        Assert.Equal((_owner.UserId, "Assessment", assessment.ToString(), AuditOutcome.Succeeded), (row.ActorUserId, row.TargetType, row.TargetId, row.Outcome));
        Assert.Equal($"Loops quiz for CS101 BSCS 1-A (package {result.PackageId})", row.Details);
        Assert.DoesNotContain(Passphrase, row.Details);
    }

    [Fact]
    public async Task A_closed_assessment_is_refused()
    {
        var (assessment, section) = await PublishedAndGivenAsync(AssessmentStatus.Closed);

        Assert.Equal(PackageExportError.NotPublished, (await _export.ExportAssessmentAsync(_owner, assessment, section, Passphrase)).Error);
        Assert.Empty(_bed.Audits("PackageExported"));
    }

    [Fact]
    public async Task A_draft_is_refused()
    {
        var (assessment, section) = await PublishedAndGivenAsync(publish: false);

        Assert.Equal(PackageExportError.NotPublished, (await _export.ExportAssessmentAsync(_owner, assessment, section, Passphrase)).Error);
    }

    [Fact]
    public async Task Another_teachers_assessment_answers_not_found()
    {
        var (assessment, section) = await PublishedAndGivenAsync();

        var result = await _export.ExportAssessmentAsync(_bed.Teacher(), assessment, section, Passphrase);

        Assert.Equal(PackageExportError.NotFound, result.Error);
        Assert.Null(result.File);
        Assert.Empty(_bed.Audits("PackageExported"));
    }

    [Fact]
    public async Task A_missing_assessment_or_class_answers_not_found()
    {
        var (assessment, section) = await PublishedAndGivenAsync();

        Assert.Equal(PackageExportError.NotFound, (await _export.ExportAssessmentAsync(_owner, assessment + 999, section, Passphrase)).Error);
        Assert.Equal(PackageExportError.NotFound, (await _export.ExportAssessmentAsync(_owner, assessment, section + 999, Passphrase)).Error);
    }

    [Fact]
    public async Task A_class_the_assessment_is_not_given_to_answers_not_found()
    {
        var (assessment, _) = await PublishedAndGivenAsync();
        var admin = _bed.Admin();
        var other = await _bed.Service.CreateSectionAsync(admin, FirstTerm(), FirstSubject(), "BSCS 1-B");
        Assert.True(other.Succeeded, other.Error?.ToString());

        Assert.Equal(PackageExportError.NotFound, (await _export.ExportAssessmentAsync(_owner, assessment, other.Id!.Value, Passphrase)).Error);
    }

    private long FirstTerm() { using var db = _bed.Factory.Create(); return db.Terms.Select(t => t.Id).First(); }

    private long FirstSubject() { using var db = _bed.Factory.Create(); return db.Subjects.Select(s => s.Id).First(); }

    [Theory]
    [InlineData("short-pw1")]
    [InlineData("   nine-ch   ")]
    [InlineData("")]
    public async Task A_passphrase_under_ten_characters_is_refused_and_nothing_is_audited(string passphrase)
    {
        var (assessment, section) = await PublishedAndGivenAsync();

        var result = await _export.ExportAssessmentAsync(_owner, assessment, section, passphrase);

        Assert.Equal(PackageExportError.PassphraseTooShort, result.Error);
        Assert.Null(result.File);
        Assert.Empty(_bed.Audits("PackageExported"));
    }

    [Fact]
    public async Task Only_someone_who_manages_assessments_may_export()
    {
        var (assessment, section) = await PublishedAndGivenAsync();

        await Assert.ThrowsAsync<NotAuthorizedException>(() => _export.ExportAssessmentAsync(_bed.Student(), assessment, section, Passphrase));
        await Assert.ThrowsAsync<NotAuthorizedException>(() => _export.ExportAssessmentAsync(null, assessment, section, Passphrase));
    }
}
