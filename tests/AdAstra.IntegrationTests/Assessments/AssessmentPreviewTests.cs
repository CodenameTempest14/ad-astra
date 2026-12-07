using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Application.Execution;
using AdAstra.Domain;
using AdAstra.IntegrationTests.Academic;
using Xunit;

namespace AdAstra.IntegrationTests.Assessments;

/// <summary>
/// P05-05 / F-TCH-14: "preview as student". The teacher sees exactly what a student would: statement as safe HTML, starter
/// code, visible tests in full, hidden tests as a count only. The tests are read through the same filter the student path
/// uses (<see cref="TestCaseVisibility.ForStudent(IEnumerable{TestCase})"/>); a draft reads the live bank, a published
/// assessment its frozen copy (D-044). The first test is the acceptance test: hidden content appears nowhere in the preview.
/// </summary>
[Trait("Category", "Integration")]
public sealed class AssessmentPreviewTests : IDisposable
{
    private const string HiddenInput = "HIDDEN-INPUT-77aa";
    private const string HiddenExpected = "HIDDEN-EXPECTED-91cc";

    private readonly AcademicTestBed _bed = new();
    private readonly QuestionService _questions;
    private readonly TestCaseService _tests;
    private readonly AssessmentService _svc;

    public AssessmentPreviewTests()
    {
        var guard = new Guard(_bed.Factory, _bed.Clock);
        _questions = new QuestionService(_bed.Factory, guard, _bed.Clock);
        _tests = new TestCaseService(_bed.Factory, guard, _bed.Clock);
        _svc = new AssessmentService(_bed.Factory, guard, _bed.Clock);
    }

    public void Dispose() => _bed.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<long> ReadyQuestionAsync(Actor owner, string statement = "Add **two** numbers.")
    {
        var id = (await _questions.CreateAsync(owner, new("Sum", statement, "# starter", "python", QuestionDifficulty.Easy, "", false, ScoringMode.PartialCredit, "print(3)"))).Id!.Value;
        Assert.True((await _tests.AddAsync(owner, id, new("1 2", "3", false, ComparisonKind.IgnoreTrailingWhitespace, 0, 0, 1m))).Succeeded);
        Assert.True((await _tests.AddAsync(owner, id, new(HiddenInput, HiddenExpected, true, ComparisonKind.Exact, 0, 0, 2m))).Succeeded);
        using var db = _bed.Factory.Create();
        db.Questions.Single(q => q.Id == id).IsReady = true;
        db.SaveChanges();
        return id;
    }

    private async Task<long> AssessmentWithAsync(Actor owner, long question)
    {
        var id = (await _svc.CreateAsync(owner, new("Quiz", "Answer all.", AssessmentMode.Exam, 3, 10m, FeedbackRelease.AfterClose))).Id!.Value;
        Assert.True((await _svc.AddQuestionAsync(owner, id, question, 5m)).Succeeded);
        return id;
    }

    private static string Json(object? value) => System.Text.Json.JsonSerializer.Serialize(value);

    [Fact]
    public async Task The_preview_shows_a_student_everything_visible_and_no_hidden_test_content_anywhere()
    {
        var owner = _bed.Teacher();
        var assessment = await AssessmentWithAsync(owner, await ReadyQuestionAsync(owner));

        var preview = await _svc.PreviewAsync(owner, assessment);

        Assert.NotNull(preview);
        Assert.Equal("Quiz", preview.Title);
        Assert.Equal("Answer all.", preview.Instructions);
        var q = Assert.Single(preview.Questions);
        Assert.Equal(("Sum", "python", "# starter", 5m), (q.Title, q.Language, q.StarterCode, q.Points));
        Assert.Contains("<strong>two</strong>", q.StatementHtml);
        var shown = Assert.Single(q.Tests.Visible);
        Assert.Equal(("1 2", "3"), (shown.Input, shown.ExpectedOutput));
        Assert.Equal(1, q.Tests.HiddenCount);
        var all = Json(preview);
        Assert.DoesNotContain(HiddenInput, all);
        Assert.DoesNotContain(HiddenExpected, all);
        Assert.DoesNotContain("print(3)", all);   // the reference solution is the teacher's alone
    }

    [Fact]
    public async Task The_preview_is_exactly_the_student_filter_applied_to_the_same_tests()
    {
        var owner = _bed.Teacher();
        var question = await ReadyQuestionAsync(owner);
        var assessment = await AssessmentWithAsync(owner, question);

        var preview = await _svc.PreviewAsync(owner, assessment);

        using var db = _bed.Factory.Create();
        var expected = TestCaseVisibility.ForStudent(db.TestCases.Where(t => t.QuestionId == question).ToList());
        Assert.Equal(Json(expected), Json(preview!.Questions[0].Tests));
    }

    [Fact]
    public async Task A_draft_preview_follows_the_live_bank_and_a_published_one_stays_with_what_was_published()
    {
        var owner = _bed.Teacher();
        var question = await ReadyQuestionAsync(owner);
        var assessment = await AssessmentWithAsync(owner, question);

        // Draft: a bank edit shows at once.
        Assert.True((await _questions.UpdateAsync(owner, question, new("Sum v2", "Second words.", "# v2", "python", QuestionDifficulty.Easy, "", false, ScoringMode.PartialCredit, "print(3)"))).Succeeded);
        Assert.Equal("Sum v2", (await _svc.PreviewAsync(owner, assessment))!.Questions[0].Title);

        // The edit cleared "ready"; mark it again and publish.
        using (var db = _bed.Factory.Create()) { db.Questions.Single(q => q.Id == question).IsReady = true; db.SaveChanges(); }
        Assert.True((await _svc.PublishAsync(owner, assessment)).Succeeded);
        var atPublish = Json(await _svc.PreviewAsync(owner, assessment));

        // Published: later bank edits, including making a hidden test visible, never reach the preview.
        Assert.True((await _questions.UpdateAsync(owner, question, new("Sum v3", "Third.", "# v3", "java", QuestionDifficulty.Easy, "", false, ScoringMode.PartialCredit, "x"))).Succeeded);
        var bankTests = (await _tests.ListAsync(owner, question))!;
        Assert.True((await _tests.UpdateAsync(owner, bankTests[1].Id, new(HiddenInput, HiddenExpected, false, ComparisonKind.Exact, 0, 0, 2m))).Succeeded);

        var after = await _svc.PreviewAsync(owner, assessment);
        Assert.Equal(atPublish, Json(after));
        Assert.Contains("Second words.", after!.Questions[0].StatementHtml);
        Assert.Equal(("Sum v2", "python", "# v2"), (after.Questions[0].Title, after.Questions[0].Language, after.Questions[0].StarterCode));
        Assert.Equal(1, after.Questions[0].Tests.HiddenCount);
        Assert.DoesNotContain(HiddenInput, Json(after));
    }

    [Fact]
    public async Task A_statement_with_raw_html_is_shown_as_text_in_the_preview()
    {
        var owner = _bed.Teacher();
        var assessment = await AssessmentWithAsync(owner, await ReadyQuestionAsync(owner, "<script>alert(1)</script> hi"));

        var html = (await _svc.PreviewAsync(owner, assessment))!.Questions[0].StatementHtml;

        Assert.DoesNotContain("<script>", html);
    }

    [Fact]
    public async Task A_published_statement_with_raw_html_is_shown_as_text_too()
    {
        var owner = _bed.Teacher();
        var assessment = await AssessmentWithAsync(owner, await ReadyQuestionAsync(owner, "<script>alert(1)</script> hi"));
        Assert.True((await _svc.PublishAsync(owner, assessment)).Succeeded);

        var html = (await _svc.PreviewAsync(owner, assessment))!.Questions[0].StatementHtml;

        Assert.DoesNotContain("<script>", html);
        Assert.Contains("hi", html);
    }

    [Fact]
    public async Task Another_teachers_or_a_missing_assessment_has_no_preview()
    {
        var owner = _bed.Teacher();
        var assessment = await AssessmentWithAsync(owner, await ReadyQuestionAsync(owner));

        Assert.Null(await _svc.PreviewAsync(_bed.Teacher(), assessment));
        Assert.Null(await _svc.PreviewAsync(owner, assessment + 999));
    }

    [Fact]
    public async Task Questions_come_in_position_order_and_an_empty_assessment_previews_empty()
    {
        var owner = _bed.Teacher();
        var empty = (await _svc.CreateAsync(owner, new("Empty", "", AssessmentMode.Practice, null, 0m, FeedbackRelease.Immediately))).Id!.Value;
        Assert.Empty((await _svc.PreviewAsync(owner, empty))!.Questions);

        var a = await ReadyQuestionAsync(owner);
        var b = await ReadyQuestionAsync(owner);
        var id = (await _svc.CreateAsync(owner, new("Two", "", AssessmentMode.Practice, null, 0m, FeedbackRelease.Immediately))).Id!.Value;
        await _svc.AddQuestionAsync(owner, id, b, 1m);
        await _svc.AddQuestionAsync(owner, id, a, 1m);
        var positions = (await _svc.PreviewAsync(owner, id))!.Questions.Select(q => q.Position).ToList();
        Assert.Equal(positions.Order().ToList(), positions);
        Assert.Equal(2, positions.Count);
    }
}
