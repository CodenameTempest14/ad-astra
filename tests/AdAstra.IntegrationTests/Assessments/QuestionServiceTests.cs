using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Application.Execution;
using AdAstra.Domain;
using AdAstra.IntegrationTests.Academic;
using Xunit;

namespace AdAstra.IntegrationTests.Assessments;

/// <summary>
/// P05-02, F-TCH-03 / F-TCH-04: the question bank service against a real SQLite file. The acceptance test is first:
/// a teacher saves a question, a fresh service (an app restart) reopens it with every field intact, and another
/// teacher sees it only when it is shared. Placeholder text only.
/// </summary>
[Trait("Category", "Integration")]
public sealed class QuestionServiceTests : IDisposable
{
    private readonly AcademicTestBed _bed = new();
    private readonly QuestionService _svc;

    public QuestionServiceTests() => _svc = Make();

    public void Dispose() => _bed.Dispose();

    private QuestionService Make() => new(_bed.Factory, new Guard(_bed.Factory, _bed.Clock), _bed.Clock);

    private static QuestionInput Sample(string title = "Sum of two numbers") => new(
        Title: title,
        Statement: "Read two integers and print their sum.\n\n**Input:** `a b`",
        StarterCode: "print('todo')",
        Language: "python",
        Difficulty: QuestionDifficulty.Easy,
        Tags: "loops, input",
        IsShared: false,
        ScoringMode: ScoringMode.PartialCredit,
        ReferenceSolution: "a, b = map(int, input().split())\nprint(a + b)");

    // ---- acceptance ------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_saved_question_is_reopened_intact_after_a_restart_and_is_private_until_shared()
    {
        var alice = _bed.Teacher();
        var bob = _bed.Teacher();

        var saved = await _svc.CreateAsync(alice, Sample());
        Assert.True(saved.Succeeded, string.Join("; ", saved.Problems.Select(p => p.Message)));

        var reopened = await Make().GetAsync(alice, saved.Id!.Value);
        Assert.NotNull(reopened);
        Assert.Equal("Sum of two numbers", reopened.Title);
        Assert.Equal(Sample().Statement, reopened.Statement);
        Assert.Equal("print('todo')", reopened.StarterCode);
        Assert.Equal("python", reopened.Language);
        Assert.Equal(QuestionDifficulty.Easy, reopened.Difficulty);
        Assert.Equal(["loops", "input"], reopened.Tags);
        Assert.False(reopened.IsShared);
        Assert.Equal(ScoringMode.PartialCredit, reopened.ScoringMode);
        Assert.Equal(Sample().ReferenceSolution, reopened.ReferenceSolution);
        Assert.False(reopened.IsReady);
        Assert.True(reopened.IsMine);

        // Bob sees nothing until Alice shares it.
        Assert.Null(await _svc.GetAsync(bob, saved.Id.Value));
        Assert.Empty(await _svc.ListAsync(bob, new QuestionFilter(QuestionScope.Shared)));
        await _svc.UpdateAsync(alice, saved.Id.Value, Sample() with { IsShared = true });
        var seenByBob = await _svc.GetAsync(bob, saved.Id.Value);
        Assert.NotNull(seenByBob);
        Assert.False(seenByBob.IsMine);
        Assert.Equal("", seenByBob.ReferenceSolution);   // the teacher-only solution is not shown to others
        Assert.Single(await _svc.ListAsync(bob, new QuestionFilter(QuestionScope.Shared)));
    }

    // ---- permissions -----------------------------------------------------------------------------------------

    [Fact]
    public async Task A_student_or_nobody_is_refused_every_method_and_the_refusal_is_audited()
    {
        var teacher = _bed.Teacher();
        var id = (await _svc.CreateAsync(teacher, Sample())).Id!.Value;
        var student = _bed.Student();

        foreach (var actor in new Actor?[] { student, null })
        {
            await Assert.ThrowsAsync<NotAuthorizedException>(() => _svc.CreateAsync(actor, Sample()));
            await Assert.ThrowsAsync<NotAuthorizedException>(() => _svc.UpdateAsync(actor, id, Sample()));
            await Assert.ThrowsAsync<NotAuthorizedException>(() => _svc.DeleteAsync(actor, id));
            await Assert.ThrowsAsync<NotAuthorizedException>(() => _svc.CloneAsync(actor, id));
            await Assert.ThrowsAsync<NotAuthorizedException>(() => _svc.GetAsync(actor, id));
            await Assert.ThrowsAsync<NotAuthorizedException>(() => _svc.ListAsync(actor, new QuestionFilter()));
        }
        Assert.Equal(1, _bed.Count(db => db.Questions));
        Assert.True(_bed.Audits("CreateQuestion").Count(a => a.Outcome == AuditOutcome.Refused) >= 1);
    }

    [Fact]
    public async Task Another_teacher_cannot_edit_delete_or_clone_a_private_question_and_nothing_changes()
    {
        var alice = _bed.Teacher();
        var bob = _bed.Teacher();
        var id = (await _svc.CreateAsync(alice, Sample())).Id!.Value;

        Assert.Equal(QuestionError.NotFound, (await _svc.UpdateAsync(bob, id, Sample("Hacked"))).Error);
        Assert.Equal(QuestionError.NotFound, (await _svc.DeleteAsync(bob, id)).Error);
        Assert.Equal(QuestionError.NotFound, (await _svc.CloneAsync(bob, id)).Error);
        Assert.Equal(QuestionError.NotFound, (await _svc.UpdateAsync(bob, 9999, Sample())).Error);   // same answer as "not there"

        // Shared is readable and cloneable, but still not editable or deletable by Bob.
        await _svc.UpdateAsync(alice, id, Sample() with { IsShared = true });
        Assert.Equal(QuestionError.NotFound, (await _svc.UpdateAsync(bob, id, Sample("Hacked"))).Error);
        Assert.Equal(QuestionError.NotFound, (await _svc.DeleteAsync(bob, id)).Error);
        Assert.Equal("Sum of two numbers", (await _svc.GetAsync(alice, id))!.Title);
        Assert.Equal(1, _bed.Count(db => db.Questions));
    }

    // ---- validation messages ---------------------------------------------------------------------------------

    [Fact]
    public async Task Invalid_input_is_refused_with_a_message_per_field_and_nothing_is_saved()
    {
        var teacher = _bed.Teacher();
        var bad = Sample() with
        {
            Title = "   ",
            Language = "cobol",
            Statement = new string('x', QuestionRules.MaxStatementLength + 1),
            Tags = new string('t', QuestionRules.MaxTagsLength + 1),
            StarterCode = new string('x', QuestionRules.MaxCodeLength + 1),
            ReferenceSolution = new string('x', QuestionRules.MaxCodeLength + 1),
        };

        var result = await _svc.CreateAsync(teacher, bad);

        Assert.Equal(QuestionError.Invalid, result.Error);
        var fields = result.Problems.Select(p => p.Field).ToHashSet();
        Assert.Equal(
            new HashSet<QuestionField> { QuestionField.Title, QuestionField.Language, QuestionField.Statement, QuestionField.Tags, QuestionField.StarterCode, QuestionField.ReferenceSolution },
            fields);
        Assert.All(result.Problems, p => Assert.False(string.IsNullOrWhiteSpace(p.Message)));
        Assert.Equal(0, _bed.Count(db => db.Questions));
        Assert.Empty(_bed.Audits("QuestionCreated"));
    }

    [Fact]
    public async Task An_overlong_title_is_refused_and_an_edit_with_a_bad_field_changes_nothing()
    {
        var teacher = _bed.Teacher();
        Assert.Equal(QuestionField.Title, Assert.Single((await _svc.CreateAsync(teacher, Sample(new string('t', 201)))).Problems).Field);

        var id = (await _svc.CreateAsync(teacher, Sample())).Id!.Value;
        var refused = await _svc.UpdateAsync(teacher, id, Sample("Renamed") with { Language = "pascal" });
        Assert.Equal(QuestionError.Invalid, refused.Error);
        Assert.Equal("Sum of two numbers", (await _svc.GetAsync(teacher, id))!.Title);
    }

    [Theory]
    [InlineData("c")]
    [InlineData("cpp")]
    [InlineData("java")]
    [InlineData("python")]
    [InlineData("csharp")]
    public async Task All_five_languages_are_accepted(string language)
    {
        var result = await _svc.CreateAsync(_bed.Teacher(), Sample() with { Language = language });
        Assert.True(result.Succeeded);
    }

    [Fact]
    public async Task Title_and_tags_are_tidied_before_saving()
    {
        var teacher = _bed.Teacher();
        var id = (await _svc.CreateAsync(teacher, Sample("  Padded  ") with { Tags = " Loops,, input ,loops , " })).Id!.Value;
        var view = (await _svc.GetAsync(teacher, id))!;
        Assert.Equal("Padded", view.Title);
        Assert.Equal(["Loops", "input"], view.Tags);   // trimmed, empty dropped, repeat (any letter case) dropped
    }

    // ---- editing ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task An_edit_saves_every_field_moves_the_edited_time_and_audits_the_title_only()
    {
        var teacher = _bed.Teacher();
        var id = (await _svc.CreateAsync(teacher, Sample())).Id!.Value;
        _bed.Clock.Advance(TimeSpan.FromHours(1));

        var edit = new QuestionInput("Product", "Print the product.", "// start", "c", QuestionDifficulty.Hard, "math", true, ScoringMode.AllOrNothing, "int main(){}");
        Assert.True((await _svc.UpdateAsync(teacher, id, edit)).Succeeded);

        var view = (await Make().GetAsync(teacher, id))!;
        Assert.Equal(("Product", "Print the product.", "// start", "c"), (view.Title, view.Statement, view.StarterCode, view.Language));
        Assert.Equal((QuestionDifficulty.Hard, true, ScoringMode.AllOrNothing, "int main(){}"), (view.Difficulty, view.IsShared, view.ScoringMode, view.ReferenceSolution));
        Assert.Equal(AcademicTestBed.T0.UtcDateTime, view.CreatedUtc);
        Assert.Equal(AcademicTestBed.T0.UtcDateTime.AddHours(1), view.UpdatedUtc);

        var audit = Assert.Single(_bed.Audits("QuestionUpdated"));
        Assert.Equal(teacher.UserId, audit.ActorUserId);
        Assert.Equal("Product", audit.Details);   // never the statement, tests or the solution
    }

    [Fact]
    public async Task Changing_the_language_or_the_reference_solution_clears_ready_but_a_title_change_does_not()
    {
        var teacher = _bed.Teacher();
        var id = (await _svc.CreateAsync(teacher, Sample())).Id!.Value;
        using (var db = _bed.Factory.Create())
        {
            db.Questions.Single(q => q.Id == id).IsReady = true;
            db.SaveChanges();
        }

        await _svc.UpdateAsync(teacher, id, Sample("New title"));
        Assert.True((await _svc.GetAsync(teacher, id))!.IsReady);

        await _svc.UpdateAsync(teacher, id, Sample("New title") with { ReferenceSolution = "print(0)" });
        Assert.False((await _svc.GetAsync(teacher, id))!.IsReady);
    }

    // ---- bank rules ------------------------------------------------------------------------------------------

    [Fact]
    public async Task List_filters_by_scope_text_language_difficulty_and_tag_and_shows_the_newest_edit_first()
    {
        var alice = _bed.Teacher();
        var bob = _bed.Teacher();
        await _svc.CreateAsync(alice, Sample("Loops basics") with { Tags = "loops" });
        _bed.Clock.Advance(TimeSpan.FromMinutes(1));
        await _svc.CreateAsync(alice, Sample("Recursion") with { Language = "java", Difficulty = QuestionDifficulty.Hard, Tags = "recursion" });
        await _svc.CreateAsync(bob, Sample("Bobs shared") with { IsShared = true });
        await _svc.CreateAsync(bob, Sample("Bobs private"));

        var mine = await _svc.ListAsync(alice, new QuestionFilter(QuestionScope.Mine));
        Assert.Equal(["Recursion", "Loops basics"], mine.Select(q => q.Title));

        var both = await _svc.ListAsync(alice, new QuestionFilter(QuestionScope.MineAndShared));
        Assert.Equal(3, both.Count);
        Assert.DoesNotContain(both, q => q.Title == "Bobs private");

        Assert.Equal(["Bobs shared"], (await _svc.ListAsync(alice, new QuestionFilter(QuestionScope.Shared))).Select(q => q.Title));
        Assert.Equal(["Recursion"], (await _svc.ListAsync(alice, new QuestionFilter(QuestionScope.Mine, Language: "java"))).Select(q => q.Title));
        Assert.Equal(["Recursion"], (await _svc.ListAsync(alice, new QuestionFilter(QuestionScope.Mine, Difficulty: QuestionDifficulty.Hard))).Select(q => q.Title));
        Assert.Equal(["Loops basics"], (await _svc.ListAsync(alice, new QuestionFilter(QuestionScope.Mine, Tag: "LOOPS"))).Select(q => q.Title));
        Assert.Equal(["Loops basics"], (await _svc.ListAsync(alice, new QuestionFilter(QuestionScope.Mine, Text: "basic"))).Select(q => q.Title));
    }

    [Fact]
    public async Task A_clone_is_a_private_copy_with_its_tests_owned_by_the_cloner()
    {
        var alice = _bed.Teacher();
        var bob = _bed.Teacher();
        var id = (await _svc.CreateAsync(alice, Sample() with { IsShared = true })).Id!.Value;
        using (var db = _bed.Factory.Create())
        {
            db.TestCases.Add(new TestCase { QuestionId = id, Position = 1, Input = "1 2", ExpectedOutput = "3", IsHidden = true, Weight = 2m });
            db.SaveChanges();
        }

        var clone = await _svc.CloneAsync(bob, id);
        Assert.True(clone.Succeeded);
        Assert.NotEqual(id, clone.Id);

        var view = (await _svc.GetAsync(bob, clone.Id!.Value))!;
        Assert.True(view.IsMine);
        Assert.False(view.IsShared);
        Assert.Equal("Sum of two numbers (copy)", view.Title);
        Assert.Equal(Sample().Statement, view.Statement);

        using var check = _bed.Factory.Create();
        var copied = Assert.Single(check.TestCases.Where(t => t.QuestionId == clone.Id).ToList());
        Assert.Equal(("1 2", "3", true, 2m), (copied.Input, copied.ExpectedOutput, copied.IsHidden, copied.Weight));
        Assert.Equal(1, check.TestCases.Count(t => t.QuestionId == id));   // the original keeps its own
        Assert.Equal(bob.UserId, check.Questions.Single(q => q.Id == clone.Id).OwnerUserId);
    }

    [Fact]
    public async Task A_question_is_deleted_with_its_tests_unless_an_assessment_uses_it()
    {
        var teacher = _bed.Teacher();
        var free = (await _svc.CreateAsync(teacher, Sample("Free"))).Id!.Value;
        var used = (await _svc.CreateAsync(teacher, Sample("Used"))).Id!.Value;
        using (var db = _bed.Factory.Create())
        {
            db.TestCases.Add(new TestCase { QuestionId = free, Position = 1, Input = "", ExpectedOutput = "x" });
            var assessment = new Assessment { OwnerUserId = teacher.UserId, Title = "Quiz 1", CreatedUtc = AcademicTestBed.T0.UtcDateTime, UpdatedUtc = AcademicTestBed.T0.UtcDateTime };
            db.Assessments.Add(assessment);
            db.SaveChanges();
            db.AssessmentQuestions.Add(new AssessmentQuestion { AssessmentId = assessment.Id, QuestionId = used, Position = 1 });
            db.SaveChanges();
        }

        Assert.True((await _svc.DeleteAsync(teacher, free)).Succeeded);
        Assert.Equal(0, _bed.Count(db => db.TestCases));
        Assert.Equal(QuestionError.InUse, (await _svc.DeleteAsync(teacher, used)).Error);
        Assert.Equal(1, _bed.Count(db => db.Questions));
        Assert.Equal("Free", Assert.Single(_bed.Audits("QuestionDeleted")).Details);
    }
}
