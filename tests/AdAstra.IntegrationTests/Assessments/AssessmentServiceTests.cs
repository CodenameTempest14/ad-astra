using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Application.Execution;
using AdAstra.Domain;
using AdAstra.IntegrationTests.Academic;
using Microsoft.Data.Sqlite;
using Xunit;

namespace AdAstra.IntegrationTests.Assessments;

/// <summary>
/// P05-04, D-044: an assessment is a Draft that reads the live bank questions until it is published; publishing freezes a
/// copy of each question and its tests, and from then on the assessment never changes. The D-044 test is first: after
/// publish, the bank question is edited in every way a teacher can, and the assessment must still hold what it was
/// published with. Placeholder strings only.
/// </summary>
[Trait("Category", "Integration")]
public sealed class AssessmentServiceTests : IDisposable
{
    private const string HiddenInput = "HIDDEN-INPUT-5d1e";
    private const string HiddenExpected = "HIDDEN-EXPECTED-c04b";

    private readonly AcademicTestBed _bed = new();
    private readonly QuestionService _questions;
    private readonly TestCaseService _tests;
    private readonly AssessmentService _svc;

    public AssessmentServiceTests()
    {
        var guard = new Guard(_bed.Factory, _bed.Clock);
        _questions = new QuestionService(_bed.Factory, guard, _bed.Clock);
        _tests = new TestCaseService(_bed.Factory, guard, _bed.Clock);
        _svc = new AssessmentService(_bed.Factory, guard, _bed.Clock);
    }

    public void Dispose() => _bed.Dispose();

    // ---- helpers ---------------------------------------------------------------------------------------------

    private static QuestionInput Q(string title = "Sum", bool shared = false) =>
        new(title, "Add two numbers.", "# starter", "python", QuestionDifficulty.Easy, "loops", shared, ScoringMode.PartialCredit, "print(3)");

    private static AssessmentInput A(string title = "Quiz 1", int? max = 3, decimal penalty = 10m) =>
        new(title, "Answer every question.", AssessmentMode.Exam, max, penalty, FeedbackRelease.AfterClose);

    /// <summary>A question with one visible and one hidden test, marked ready directly (the real path is the reference-solution check, F-TCH-05, tested in ReferenceSolutionServiceTests).</summary>
    private async Task<long> ReadyQuestionAsync(Actor owner, string title = "Sum", bool shared = false)
    {
        var id = (await _questions.CreateAsync(owner, Q(title, shared))).Id!.Value;
        Assert.True((await _tests.AddAsync(owner, id, new("1 2", "3", false, ComparisonKind.IgnoreTrailingWhitespace, 0, 0, 1m))).Succeeded);
        Assert.True((await _tests.AddAsync(owner, id, new(HiddenInput, HiddenExpected, true, ComparisonKind.NumericTolerance, 0.001, 0.01, 2.5m))).Succeeded);
        MarkReady(id, true);
        return id;
    }

    private void MarkReady(long questionId, bool ready)
    {
        using var db = _bed.Factory.Create();
        db.Questions.Single(q => q.Id == questionId).IsReady = ready;
        db.SaveChanges();
    }

    private async Task<long> NewAssessmentAsync(Actor owner, string title = "Quiz 1")
    {
        var result = await _svc.CreateAsync(owner, A(title));
        Assert.True(result.Succeeded, string.Join("; ", result.Problems.Select(p => p.Message)));
        return result.Id!.Value;
    }

    private List<AssessmentTestCase> FrozenTests(long assessmentId)
    {
        using var db = _bed.Factory.Create();
        var rows = db.AssessmentQuestions.Where(a => a.AssessmentId == assessmentId).Select(a => a.Id).ToList();
        return db.AssessmentTestCases.Where(t => rows.Contains(t.AssessmentQuestionId)).OrderBy(t => t.AssessmentQuestionId).ThenBy(t => t.Position).ToList();
    }

    private List<AssessmentQuestion> Rows(long assessmentId)
    {
        using var db = _bed.Factory.Create();
        return db.AssessmentQuestions.Where(a => a.AssessmentId == assessmentId).OrderBy(a => a.Position).ToList();
    }

    private Assessment Row(long assessmentId)
    {
        using var db = _bed.Factory.Create();
        return db.Assessments.Single(a => a.Id == assessmentId);
    }

    private void Execute(string sql)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = _bed.DbFile, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    // ---- D-044: a published assessment never changes ---------------------------------------------------------

    [Fact]
    public async Task A_published_assessment_keeps_the_question_and_tests_it_was_published_with_whatever_the_bank_does_later()
    {
        var owner = _bed.Teacher();
        var question = await ReadyQuestionAsync(owner);
        var assessment = await NewAssessmentAsync(owner);
        Assert.True((await _svc.AddQuestionAsync(owner, assessment, question, 5m)).Succeeded);

        var published = await _svc.PublishAsync(owner, assessment);
        Assert.True(published.Succeeded, string.Join("; ", published.Problems.Select(p => p.Message)));
        var viewAtPublish = await _svc.GetAsync(owner, assessment);
        var testsAtPublish = FrozenTests(assessment).Select(t => (t.Position, t.Input, t.ExpectedOutput, t.IsHidden, t.ComparisonKind, t.AbsoluteTolerance, t.RelativeTolerance, t.Weight)).ToList();

        // The teacher now changes the bank question in every way the services allow.
        Assert.True((await _questions.UpdateAsync(owner, question, Q("Sum, rewritten") with { Statement = "New words.", StarterCode = "# new", Language = "java", ScoringMode = ScoringMode.AllOrNothing })).Succeeded);
        var bankTests = (await _tests.ListAsync(owner, question))!;
        Assert.True((await _tests.UpdateAsync(owner, bankTests[0].Id, new("9 9", "18", false, ComparisonKind.Exact, 0, 0, 7m))).Succeeded);
        Assert.True((await _tests.DeleteAsync(owner, bankTests[1].Id)).Succeeded);
        Assert.True((await _tests.AddAsync(owner, question, new("new", "new", true, ComparisonKind.Exact, 0, 0, 1m))).Succeeded);

        var viewAfter = await _svc.GetAsync(owner, assessment);
        Assert.NotNull(viewAfter);
        Assert.Equal(Json(viewAtPublish), Json(viewAfter));
        var row = Assert.Single(viewAfter.Questions);
        Assert.Equal("Sum", row.Title);
        Assert.Equal("python", row.Language);
        Assert.Equal(2, row.TestCount);
        Assert.True(row.IsFrozen);

        var frozen = Assert.Single(Rows(assessment));
        Assert.Equal(("Sum", "Add two numbers.", "# starter", "python", "PartialCredit"),
            (frozen.FrozenTitle, frozen.FrozenStatement, frozen.FrozenStarterCode, frozen.FrozenLanguage, frozen.FrozenScoringMode));
        Assert.Equal(testsAtPublish, FrozenTests(assessment).Select(t => (t.Position, t.Input, t.ExpectedOutput, t.IsHidden, t.ComparisonKind, t.AbsoluteTolerance, t.RelativeTolerance, t.Weight)).ToList());
    }

    /// <summary>A view compared by value, its question list included (records compare lists by reference).</summary>
    private static string Json(object? value) => System.Text.Json.JsonSerializer.Serialize(value);

    [Fact]
    public async Task Publishing_copies_every_field_of_the_question_and_of_each_test()
    {
        var owner = _bed.Teacher();
        var question = await ReadyQuestionAsync(owner);
        var assessment = await NewAssessmentAsync(owner);
        await _svc.AddQuestionAsync(owner, assessment, question, 5m);

        Assert.True((await _svc.PublishAsync(owner, assessment)).Succeeded);

        var a = Row(assessment);
        Assert.Equal(AssessmentStatus.Published, a.Status);
        Assert.Equal(AcademicTestBed.T0.UtcDateTime, a.PublishedUtc);
        var tests = FrozenTests(assessment);
        Assert.Equal(2, tests.Count);
        Assert.Equal((1, "1 2", "3", false, "IgnoreTrailingWhitespace", 0d, 0d, 1m),
            (tests[0].Position, tests[0].Input, tests[0].ExpectedOutput, tests[0].IsHidden, tests[0].ComparisonKind, tests[0].AbsoluteTolerance, tests[0].RelativeTolerance, tests[0].Weight));
        Assert.Equal((2, HiddenInput, HiddenExpected, true, "NumericTolerance", 0.001, 0.01, 2.5m),
            (tests[1].Position, tests[1].Input, tests[1].ExpectedOutput, tests[1].IsHidden, tests[1].ComparisonKind, tests[1].AbsoluteTolerance, tests[1].RelativeTolerance, tests[1].Weight));
    }

    [Fact]
    public async Task A_draft_reads_the_live_bank_question_and_has_no_frozen_copy()
    {
        var owner = _bed.Teacher();
        var question = await ReadyQuestionAsync(owner);
        var assessment = await NewAssessmentAsync(owner);
        await _svc.AddQuestionAsync(owner, assessment, question, 5m);

        await _questions.UpdateAsync(owner, question, Q("Sum, renamed"));

        var row = Assert.Single((await _svc.GetAsync(owner, assessment))!.Questions);
        Assert.Equal("Sum, renamed", row.Title);
        Assert.False(row.IsFrozen);
        Assert.Null(Assert.Single(Rows(assessment)).FrozenTitle);
        Assert.Empty(FrozenTests(assessment));
    }

    [Fact]
    public async Task A_publish_that_fails_part_way_leaves_the_draft_exactly_as_it_was()
    {
        var owner = _bed.Teacher();
        var first = await ReadyQuestionAsync(owner, "First");
        var second = await ReadyQuestionAsync(owner, "Second");
        var assessment = await NewAssessmentAsync(owner);
        await _svc.AddQuestionAsync(owner, assessment, first, 1m);
        await _svc.AddQuestionAsync(owner, assessment, second, 1m);
        // The last test copied is the second question's hidden one: abort there, as a full disk or a crash would.
        Execute($"CREATE TRIGGER fail_freeze BEFORE INSERT ON AssessmentTestCases WHEN NEW.Position = 2 AND NEW.AssessmentQuestionId = (SELECT MAX(Id) FROM AssessmentQuestions) BEGIN SELECT RAISE(ABORT, 'planted failure'); END;");

        await Assert.ThrowsAnyAsync<Exception>(() => _svc.PublishAsync(owner, assessment));

        Execute("DROP TRIGGER fail_freeze");
        Assert.Equal(AssessmentStatus.Draft, Row(assessment).Status);
        Assert.Null(Row(assessment).PublishedUtc);
        Assert.All(Rows(assessment), r => Assert.Null(r.FrozenTitle));
        Assert.Empty(FrozenTests(assessment));
        Assert.Empty(_bed.Audits("AssessmentPublished"));
    }

    // ---- publish checks (acceptance 22: useful messages) ------------------------------------------------------

    [Fact]
    public async Task An_empty_draft_is_not_published_and_says_why()
    {
        var owner = _bed.Teacher();
        var assessment = await NewAssessmentAsync(owner);

        var result = await _svc.PublishAsync(owner, assessment);

        Assert.Equal(AssessmentError.Invalid, result.Error);
        var problem = Assert.Single(result.Problems);
        Assert.Equal(AssessmentField.Questions, problem.Field);
        Assert.Equal("Add at least one question before publishing.", problem.Message);
        Assert.Equal(AssessmentStatus.Draft, Row(assessment).Status);
    }

    [Fact]
    public async Task A_question_that_is_not_ready_or_has_no_tests_stops_the_publish_and_is_named()
    {
        var owner = _bed.Teacher();
        var ready = await ReadyQuestionAsync(owner, "Ready");
        var notReady = await ReadyQuestionAsync(owner, "Unchecked");
        MarkReady(notReady, false);
        var noTests = (await _questions.CreateAsync(owner, Q("Empty"))).Id!.Value;
        MarkReady(noTests, true);
        var assessment = await NewAssessmentAsync(owner);
        await _svc.AddQuestionAsync(owner, assessment, ready, 1m);
        await _svc.AddQuestionAsync(owner, assessment, notReady, 1m);
        await _svc.AddQuestionAsync(owner, assessment, noTests, 1m);

        var result = await _svc.PublishAsync(owner, assessment);

        Assert.Equal(AssessmentError.Invalid, result.Error);
        Assert.Equal(2, result.Problems.Count);
        Assert.Contains(result.Problems, p => p.QuestionId == notReady && p.Message == "\"Unchecked\" is not ready: run its reference solution against its tests first.");
        Assert.Contains(result.Problems, p => p.QuestionId == noTests && p.Message == "\"Empty\" has no test cases.");
        Assert.Equal(AssessmentStatus.Draft, Row(assessment).Status);
        Assert.Empty(FrozenTests(assessment));
    }

    // ---- after publish, nothing changes ----------------------------------------------------------------------

    [Fact]
    public async Task A_published_assessment_refuses_every_change_and_a_second_publish()
    {
        var owner = _bed.Teacher();
        var question = await ReadyQuestionAsync(owner);
        var other = await ReadyQuestionAsync(owner, "Other");
        var assessment = await NewAssessmentAsync(owner);
        var row = (await _svc.AddQuestionAsync(owner, assessment, question, 5m)).Id!.Value;
        Assert.True((await _svc.PublishAsync(owner, assessment)).Succeeded);
        var before = (await _svc.GetAsync(owner, assessment))!;

        Assert.Equal(AssessmentError.NotDraft, (await _svc.UpdateAsync(owner, assessment, A("Changed"))).Error);
        Assert.Equal(AssessmentError.NotDraft, (await _svc.AddQuestionAsync(owner, assessment, other, 1m)).Error);
        Assert.Equal(AssessmentError.NotDraft, (await _svc.SetPointsAsync(owner, row, 9m)).Error);
        Assert.Equal(AssessmentError.NotDraft, (await _svc.RemoveQuestionAsync(owner, row)).Error);
        Assert.Equal(AssessmentError.NotDraft, (await _svc.DeleteAsync(owner, assessment)).Error);
        Assert.Equal(AssessmentError.NotDraft, (await _svc.PublishAsync(owner, assessment)).Error);

        Assert.Equal(Json(before), Json(await _svc.GetAsync(owner, assessment)));
        Assert.Equal(2, FrozenTests(assessment).Count);   // a second publish did not copy again
        Assert.Single(_bed.Audits("AssessmentPublished"));
    }

    // ---- ownership -------------------------------------------------------------------------------------------

    [Fact]
    public async Task Another_teacher_cannot_see_or_change_an_assessment_and_gets_the_same_answer_as_for_a_missing_one()
    {
        var owner = _bed.Teacher();
        var stranger = _bed.Teacher();
        var question = await ReadyQuestionAsync(owner);
        var assessment = await NewAssessmentAsync(owner);
        var row = (await _svc.AddQuestionAsync(owner, assessment, question, 1m)).Id!.Value;
        var theirs = await ReadyQuestionAsync(stranger, "Theirs");

        Assert.Null(await _svc.GetAsync(stranger, assessment));
        Assert.Empty(await _svc.ListAsync(stranger));
        Assert.Equal(AssessmentError.NotFound, (await _svc.UpdateAsync(stranger, assessment, A("Hijack"))).Error);
        Assert.Equal(AssessmentError.NotFound, (await _svc.AddQuestionAsync(stranger, assessment, theirs, 1m)).Error);
        Assert.Equal(AssessmentError.NotFound, (await _svc.SetPointsAsync(stranger, row, 9m)).Error);
        Assert.Equal(AssessmentError.NotFound, (await _svc.RemoveQuestionAsync(stranger, row)).Error);
        Assert.Equal(AssessmentError.NotFound, (await _svc.DeleteAsync(stranger, assessment)).Error);
        Assert.Equal(AssessmentError.NotFound, (await _svc.PublishAsync(stranger, assessment)).Error);
        Assert.Equal(AssessmentError.NotFound, (await _svc.PublishAsync(owner, 999_999)).Error);

        Assert.Equal("Quiz 1", Row(assessment).Title);
        Assert.Equal(AssessmentStatus.Draft, Row(assessment).Status);
        Assert.Single(Rows(assessment));
    }

    [Fact]
    public async Task Only_your_own_bank_questions_go_into_an_assessment_a_shared_one_is_cloned_first()
    {
        var owner = _bed.Teacher();
        var colleague = _bed.Teacher();
        var shared = await ReadyQuestionAsync(colleague, "Shared one", shared: true);
        var assessment = await NewAssessmentAsync(owner);

        Assert.Equal(AssessmentError.NotFound, (await _svc.AddQuestionAsync(owner, assessment, shared, 1m)).Error);
        Assert.Equal(AssessmentError.NotFound, (await _svc.AddQuestionAsync(owner, assessment, 999_999, 1m)).Error);
        Assert.Empty(Rows(assessment));

        var clone = (await _questions.CloneAsync(owner, shared)).Id!.Value;
        Assert.True((await _svc.AddQuestionAsync(owner, assessment, clone, 1m)).Succeeded);
    }

    // ---- the draft: questions, points, validation ------------------------------------------------------------

    [Fact]
    public async Task Questions_are_added_in_order_points_are_set_and_a_removed_one_leaves_a_gap()
    {
        var owner = _bed.Teacher();
        var q1 = await ReadyQuestionAsync(owner, "One");
        var q2 = await ReadyQuestionAsync(owner, "Two");
        var q3 = await ReadyQuestionAsync(owner, "Three");
        var assessment = await NewAssessmentAsync(owner);
        var r1 = (await _svc.AddQuestionAsync(owner, assessment, q1, 2m)).Id!.Value;
        var r2 = (await _svc.AddQuestionAsync(owner, assessment, q2, 3m)).Id!.Value;

        Assert.Equal(AssessmentError.AlreadyAdded, (await _svc.AddQuestionAsync(owner, assessment, q1, 1m)).Error);
        Assert.True((await _svc.SetPointsAsync(owner, r2, 4.5m)).Succeeded);
        Assert.True((await _svc.RemoveQuestionAsync(owner, r1)).Succeeded);
        Assert.True((await _svc.AddQuestionAsync(owner, assessment, q3, 1m)).Succeeded);

        var view = (await _svc.GetAsync(owner, assessment))!;
        Assert.Equal(new[] { ("Two", 2, 4.5m), ("Three", 3, 1m) }, view.Questions.Select(q => (q.Title, q.Position, q.Points)).ToList());
        Assert.Equal(5.5m, view.TotalPoints);
        Assert.All(view.Questions, q => Assert.Equal(2, q.TestCount));
    }

    [Fact]
    public async Task Bad_points_are_refused_with_a_message_and_change_nothing()
    {
        var owner = _bed.Teacher();
        var question = await ReadyQuestionAsync(owner);
        var assessment = await NewAssessmentAsync(owner);

        foreach (var points in new[] { 0m, -1m, 1000.01m })
        {
            var result = await _svc.AddQuestionAsync(owner, assessment, question, points);
            Assert.Equal(AssessmentError.Invalid, result.Error);
            Assert.Equal(new AssessmentProblem(AssessmentField.Points, "Points must be above 0 and at most 1,000."), Assert.Single(result.Problems));
        }
        Assert.Empty(Rows(assessment));

        var row = (await _svc.AddQuestionAsync(owner, assessment, question, 1m)).Id!.Value;
        Assert.Equal(AssessmentError.Invalid, (await _svc.SetPointsAsync(owner, row, 0m)).Error);
        Assert.Equal(1m, Assert.Single(Rows(assessment)).Points);
    }

    [Fact]
    public async Task Bad_settings_give_one_message_per_field_and_save_nothing()
    {
        var owner = _bed.Teacher();

        var result = await _svc.CreateAsync(owner, new AssessmentInput("  ", new string('x', AssessmentRules.MaxInstructionsLength + 1), (AssessmentMode)42, 0, 100.5m, (FeedbackRelease)9));

        Assert.Equal(AssessmentError.Invalid, result.Error);
        Assert.Equal(
            new AssessmentProblem[]
            {
                new(AssessmentField.Title, "Give the assessment a title."),
                new(AssessmentField.Instructions, "The instructions can be at most 20,000 characters."),
                new(AssessmentField.Mode, "Choose practice, assignment or exam."),
                new(AssessmentField.MaxSubmissions, "Allow from 1 to 100 submissions, or leave it unlimited."),
                new(AssessmentField.Penalty, "The penalty must be from 0 to 100 percent."),
                new(AssessmentField.FeedbackRelease, "Choose when students see their feedback: immediately, after the assessment closes, or never."),
            },
            result.Problems);
        Assert.Equal(0, _bed.Count(db => db.Assessments));
        Assert.Empty(_bed.Audits("AssessmentCreated"));

        var tooLong = await _svc.CreateAsync(owner, A(new string('t', AssessmentRules.MaxTitleLength + 1)));
        Assert.Equal(new AssessmentProblem(AssessmentField.Title, "The title can be at most 200 characters."), Assert.Single(tooLong.Problems));
    }

    [Fact]
    public async Task A_penalty_with_only_one_submission_allowed_is_refused_because_it_could_never_apply()
    {
        var owner = _bed.Teacher();

        var result = await _svc.CreateAsync(owner, A(max: 1, penalty: 10m));

        Assert.Equal(new AssessmentProblem(AssessmentField.Penalty, "A penalty needs more than one submission allowed; set it to 0 or allow more submissions."), Assert.Single(result.Problems));
        Assert.True((await _svc.CreateAsync(owner, A(max: 1, penalty: 0m))).Succeeded);
        Assert.True((await _svc.CreateAsync(owner, A(max: null, penalty: 25m))).Succeeded);
    }

    [Fact]
    public async Task A_draft_is_saved_reopened_by_a_fresh_service_edited_and_listed()
    {
        var owner = _bed.Teacher();
        var id = await NewAssessmentAsync(owner, "  Midterm  ");
        _bed.Clock.Advance(TimeSpan.FromMinutes(5));
        var second = await NewAssessmentAsync(owner, "Quiz 2");

        var fresh = new AssessmentService(_bed.Factory, new Guard(_bed.Factory, _bed.Clock), _bed.Clock);
        var view = (await fresh.GetAsync(owner, id))!;
        Assert.Equal(("Midterm", "Answer every question.", AssessmentMode.Exam, AssessmentStatus.Draft, (int?)3, 10m, FeedbackRelease.AfterClose),
            (view.Title, view.Instructions, view.Mode, view.Status, view.MaxSubmissions, view.PenaltyPercent, view.FeedbackRelease));
        Assert.Null(view.PublishedUtc);

        _bed.Clock.Advance(TimeSpan.FromMinutes(5));
        Assert.True((await fresh.UpdateAsync(owner, id, new("Midterm exam", "", AssessmentMode.Practice, null, 0m, FeedbackRelease.Immediately))).Succeeded);
        var edited = (await _svc.GetAsync(owner, id))!;
        Assert.Equal(("Midterm exam", AssessmentMode.Practice, (int?)null, 0m, FeedbackRelease.Immediately), (edited.Title, edited.Mode, edited.MaxSubmissions, edited.PenaltyPercent, edited.FeedbackRelease));
        Assert.Equal(AcademicTestBed.T0.UtcDateTime.AddMinutes(10), edited.UpdatedUtc);

        var list = await _svc.ListAsync(owner);
        Assert.Equal(new[] { id, second }, list.Select(a => a.Id).ToList());   // most recently edited first
    }

    /// <summary>P05-UI-03: the list's Languages column. A draft follows the bank (here a question changes language after the
    /// publish), a published assessment keeps what it was published with; each language once, in the fixed toolchain order
    /// (csharp is last there but would sort before java alphabetically), and an empty draft has none.</summary>
    [Fact]
    public async Task The_list_names_the_languages_of_a_draft_from_the_live_bank_and_of_a_published_assessment_from_its_frozen_copy()
    {
        var owner = _bed.Teacher();
        var sum = await ReadyQuestionAsync(owner, "Sum");
        var product = await ReadyQuestionAsync(owner, "Product");
        var loops = (await _questions.CreateAsync(owner, Q("Loops") with { Language = "java" })).Id!.Value;

        var draft = await NewAssessmentAsync(owner, "Draft");
        foreach (var q in new[] { sum, loops, product })
            Assert.True((await _svc.AddQuestionAsync(owner, draft, q, 1m)).Succeeded);
        var published = await NewAssessmentAsync(owner, "Published");
        Assert.True((await _svc.AddQuestionAsync(owner, published, sum, 1m)).Succeeded);
        Assert.True((await _svc.PublishAsync(owner, published)).Succeeded);
        var empty = await NewAssessmentAsync(owner, "Empty");

        Assert.True((await _questions.UpdateAsync(owner, sum, Q("Sum") with { Language = "csharp" })).Succeeded);

        var list = (await _svc.ListAsync(owner)).ToDictionary(a => a.Id, a => a.Languages);
        Assert.Equal(["java", "python", "csharp"], list[draft]);
        Assert.Equal(["python"], list[published]);
        Assert.Empty(list[empty]);
    }

    [Fact]
    public async Task Deleting_a_draft_takes_its_question_rows_and_frees_the_bank_question()
    {
        var owner = _bed.Teacher();
        var question = await ReadyQuestionAsync(owner);
        var assessment = await NewAssessmentAsync(owner);
        await _svc.AddQuestionAsync(owner, assessment, question, 1m);
        Assert.Equal(QuestionError.InUse, (await _questions.DeleteAsync(owner, question)).Error);

        Assert.True((await _svc.DeleteAsync(owner, assessment)).Succeeded);

        Assert.Null(await _svc.GetAsync(owner, assessment));
        Assert.Equal(0, _bed.Count(db => db.AssessmentQuestions));
        Assert.True((await _questions.DeleteAsync(owner, question)).Succeeded);
    }

    // ---- audit and the student filter for frozen rows --------------------------------------------------------

    [Fact]
    public async Task Audit_rows_name_the_assessment_but_never_a_test()
    {
        var owner = _bed.Teacher();
        var question = await ReadyQuestionAsync(owner);
        var assessment = await NewAssessmentAsync(owner);
        await _svc.AddQuestionAsync(owner, assessment, question, 1m);
        await _svc.PublishAsync(owner, assessment);

        var published = Assert.Single(_bed.Audits("AssessmentPublished"));
        Assert.Equal("Quiz 1 (1 question, 2 tests)", published.Details);
        Assert.Equal(owner.UserId, published.ActorUserId);
        using var db = _bed.Factory.Create();
        Assert.DoesNotContain(db.AuditEvents.ToList(), a => (a.Details ?? "").Contains(HiddenInput) || (a.Details ?? "").Contains(HiddenExpected));
        Assert.Single(_bed.Audits("AssessmentCreated"));
        Assert.Single(_bed.Audits("AssessmentQuestionAdded"));
    }

    [Fact]
    public async Task The_student_filter_hides_frozen_hidden_tests_the_same_way_as_bank_ones()
    {
        var owner = _bed.Teacher();
        var question = await ReadyQuestionAsync(owner);
        var assessment = await NewAssessmentAsync(owner);
        await _svc.AddQuestionAsync(owner, assessment, question, 1m);
        await _svc.PublishAsync(owner, assessment);

        var view = TestCaseVisibility.ForStudent(FrozenTests(assessment));

        Assert.Equal(1, view.HiddenCount);
        var visible = Assert.Single(view.Visible);
        Assert.Equal((1, "1 2", "3"), (visible.Position, visible.Input, visible.ExpectedOutput));
        var everything = System.Text.Json.JsonSerializer.Serialize(view);
        Assert.DoesNotContain(HiddenInput, everything);
        Assert.DoesNotContain(HiddenExpected, everything);

        using var db = _bed.Factory.Create();
        var bank = TestCaseVisibility.ForStudent(db.TestCases.Where(t => t.QuestionId == question).ToList());
        Assert.Equal(bank.HiddenCount, view.HiddenCount);
        Assert.Equal(bank.Visible, view.Visible);   // the same filter, the same answer
    }
}
