using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Application.Execution;
using AdAstra.Domain;
using AdAstra.IntegrationTests.Academic;
using Xunit;

namespace AdAstra.IntegrationTests.Assessments;

/// <summary>P05-UI-07: the question bank screen's state against the REAL services and a real SQLite file, without a browser.
/// The service decides what may be read, cloned and deleted; these tests show the screen filters what it got, offers Delete
/// only on the teacher's own questions, and turns every refusal into words.</summary>
[Trait("Category", "Integration")]
public sealed class QuestionBankViewModelTests : IDisposable
{
    private readonly AcademicTestBed _bed = new();
    private readonly CurrentSession _session = new();
    private readonly QuestionService _questions;
    private readonly TestCaseService _tests;
    private readonly AssessmentService _assessments;

    public QuestionBankViewModelTests()
    {
        var guard = new Guard(_bed.Factory, _bed.Clock);
        _questions = new QuestionService(_bed.Factory, guard, _bed.Clock);
        _tests = new TestCaseService(_bed.Factory, guard, _bed.Clock);
        _assessments = new AssessmentService(_bed.Factory, guard, _bed.Clock);
    }

    public void Dispose() => _bed.Dispose();

    private QuestionBankViewModel NewViewModel() => new(_questions, _session);

    private void SignIn(Actor actor) =>
        _session.SignIn(new SignedInUser(actor.UserId, "someone", "Sample Teacher", actor.Roles, false));

    private async Task<long> QuestionAsync(Actor owner, string title, bool shared = false, string language = "python",
        QuestionDifficulty difficulty = QuestionDifficulty.Easy, string tags = "")
    {
        _bed.Clock.Advance(TimeSpan.FromMinutes(1));   // a distinct edit time, so "newest first" is a real order
        var result = await _questions.CreateAsync(owner, new(title, "Do it.", "", language, difficulty, tags, shared, ScoringMode.PartialCredit, "print(3)"));
        Assert.True(result.Succeeded);
        return result.Id!.Value;
    }

    private static TestCaseInput Test(string input, string output, bool hidden) =>
        new(input, output, hidden, ComparisonKind.IgnoreTrailingWhitespace, 0, 0, 1m);

    private async Task<QuestionBankViewModel> LoadedAsync(Actor actor)
    {
        SignIn(actor);
        var vm = NewViewModel();
        await vm.LoadAsync();
        return vm;
    }

    [Fact]
    public async Task A_teacher_sees_their_own_and_other_teachers_shared_questions_never_a_private_foreign_one()
    {
        var me = _bed.Teacher();
        var other = _bed.Teacher();
        var mine = await QuestionAsync(me, "Loops");
        var hidden = await QuestionAsync(other, "Other's private");
        var shared = await QuestionAsync(other, "Other's shared", shared: true);
        var mineShared = await QuestionAsync(me, "Arrays", shared: true);

        var vm = await LoadedAsync(me);

        Assert.True(vm.Loaded);
        Assert.False(vm.AccessDenied);
        Assert.Equal([mineShared, shared, mine], vm.Shown.Select(q => q.Id));
        Assert.DoesNotContain(vm.All, q => q.Id == hidden);
        Assert.Equal("3 questions", vm.CountText);
        Assert.Equal(3, vm.ScopeCount(QuestionScope.MineAndShared));
        Assert.Equal(2, vm.ScopeCount(QuestionScope.Mine));
        Assert.Equal(1, vm.ScopeCount(QuestionScope.Shared));
        Assert.False(vm.HasFilters);
    }

    [Fact]
    public async Task The_scope_narrows_to_my_questions_or_to_the_ones_shared_with_me()
    {
        var me = _bed.Teacher();
        var other = _bed.Teacher();
        var mine = await QuestionAsync(me, "Loops", shared: true);
        var shared = await QuestionAsync(other, "Other's shared", shared: true);
        var vm = await LoadedAsync(me);

        vm.Scope = QuestionScope.Mine;
        Assert.Equal([mine], vm.Shown.Select(q => q.Id));
        Assert.Equal("1 question", vm.CountText);

        vm.Scope = QuestionScope.Shared;
        Assert.Equal([shared], vm.Shown.Select(q => q.Id));
        Assert.False(vm.HasFilters);   // the scope is where you look, not a filter that hides
    }

    [Fact]
    public async Task Search_language_difficulty_and_every_ticked_tag_narrow_the_list_and_clearing_keeps_the_scope()
    {
        var me = _bed.Teacher();
        var a = await QuestionAsync(me, "Sum of two numbers", language: "python", difficulty: QuestionDifficulty.Easy, tags: "loops, input");
        var b = await QuestionAsync(me, "Sum of a list", language: "python", difficulty: QuestionDifficulty.Medium, tags: "Loops");
        var c = await QuestionAsync(me, "Reverse a string", language: "java", difficulty: QuestionDifficulty.Easy, tags: "strings");
        var vm = await LoadedAsync(me);
        vm.Scope = QuestionScope.Mine;

        vm.Search = "  SUM ";
        Assert.Equal([b, a], vm.Shown.Select(q => q.Id));
        Assert.True(vm.HasFilters);
        Assert.Equal("2 of 3 questions", vm.CountText);

        vm.Search = "";
        vm.Language = "java";
        Assert.Equal([c], vm.Shown.Select(q => q.Id));

        vm.Language = null;
        vm.Difficulty = QuestionDifficulty.Easy;
        Assert.Equal([c, a], vm.Shown.Select(q => q.Id));

        vm.Difficulty = null;
        vm.ToggleTag("LOOPS");                 // tags match in any letter case
        Assert.Equal([b, a], vm.Shown.Select(q => q.Id));
        vm.ToggleTag("input");                 // a question must carry EVERY ticked tag
        Assert.Equal([a], vm.Shown.Select(q => q.Id));
        vm.ToggleTag("input");                 // ticking again unticks
        Assert.Equal([b, a], vm.Shown.Select(q => q.Id));

        vm.ClearFilters();
        Assert.False(vm.HasFilters);
        Assert.Empty(vm.SelectedTags);
        Assert.Equal(QuestionScope.Mine, vm.Scope);
        Assert.Equal(3, vm.Shown.Count);
    }

    [Fact]
    public async Task Tag_choices_come_from_the_scope_most_used_first_at_most_eight_and_a_ticked_tag_is_always_offered()
    {
        var me = _bed.Teacher();
        var other = _bed.Teacher();
        await QuestionAsync(me, "Q1", tags: "loops, arrays, input");
        await QuestionAsync(me, "Q2", tags: "Loops, arrays");
        await QuestionAsync(me, "Q3", tags: "loops, a1, a2, a3, a4, a5, a6, zeta");
        await QuestionAsync(other, "Shared", shared: true, tags: "graphs");
        var vm = await LoadedAsync(me);

        vm.Scope = QuestionScope.Mine;
        Assert.Equal(["loops", "arrays", "a1", "a2", "a3", "a4", "a5", "a6"], vm.TagOptions);
        Assert.DoesNotContain("graphs", vm.TagOptions);

        vm.ToggleTag("zeta");                  // ticked, but outside the top eight: it stays on screen so it can be unticked
        Assert.Contains("zeta", vm.TagOptions);

        vm.Scope = QuestionScope.Shared;
        Assert.Contains("graphs", vm.TagOptions);
    }

    [Fact]
    public async Task Cloning_a_shared_question_makes_my_private_copy_with_its_tests_listed_first_with_a_note()
    {
        var me = _bed.Teacher();
        var other = _bed.Teacher();
        var shared = await QuestionAsync(other, "Fizz buzz", shared: true);
        Assert.True((await _tests.AddAsync(other, shared, Test("3", "Fizz", false))).Succeeded);
        Assert.True((await _tests.AddAsync(other, shared, Test("15", "FizzBuzz", true))).Succeeded);
        var vm = await LoadedAsync(me);

        Assert.True(await vm.CloneAsync(shared));

        var copy = vm.All[0];
        Assert.Equal("Fizz buzz (copy)", copy.Title);
        Assert.True(copy.IsMine);
        Assert.False(copy.IsShared);
        Assert.Equal(2, copy.TestCount);
        Assert.Equal("Copy made: “Fizz buzz (copy)”. It is private until you share it.", vm.Message);
        Assert.False(vm.MessageIsError);
        Assert.Equal(2, vm.All.Count);
    }

    [Fact]
    public async Task Cloning_a_question_its_owner_has_stopped_sharing_is_refused_and_the_list_is_read_again()
    {
        var me = _bed.Teacher();
        var other = _bed.Teacher();
        var shared = await QuestionAsync(other, "Fizz buzz", shared: true);
        var vm = await LoadedAsync(me);
        using (var db = _bed.Factory.Create())
        {
            db.Questions.Single(q => q.Id == shared).IsShared = false;
            db.SaveChanges();
        }

        Assert.False(await vm.CloneAsync(shared));

        Assert.Equal(QuestionBankText.Describe(QuestionError.NotFound), vm.Message);
        Assert.True(vm.MessageIsError);
        Assert.Empty(vm.All);
        Assert.Equal(0, _bed.Count(db => db.Questions.Where(q => q.OwnerUserId == me.UserId)));
    }

    [Fact]
    public async Task Delete_is_offered_only_on_my_own_questions_and_removes_one_with_its_tests()
    {
        var me = _bed.Teacher();
        var other = _bed.Teacher();
        var mine = await QuestionAsync(me, "Loops");
        Assert.True((await _tests.AddAsync(me, mine, Test("1", "1", false))).Succeeded);
        var shared = await QuestionAsync(other, "Other's shared", shared: true);
        var vm = await LoadedAsync(me);

        vm.OpenDelete(shared);
        Assert.Null(vm.DeleteTarget);
        vm.OpenDelete(999_999);
        Assert.Null(vm.DeleteTarget);

        vm.OpenDelete(mine);
        Assert.Equal(mine, vm.DeleteTarget!.Id);
        Assert.True(await vm.ConfirmDeleteAsync());

        Assert.Null(vm.DeleteTarget);
        Assert.Equal("“Loops” was deleted.", vm.Message);
        Assert.False(vm.MessageIsError);
        Assert.Equal([shared], vm.All.Select(q => q.Id));
        Assert.Equal(0, _bed.Count(db => db.Questions.Where(q => q.Id == mine)));
        Assert.Equal(0, _bed.Count(db => db.TestCases.Where(t => t.QuestionId == mine)));
    }

    [Fact]
    public async Task A_question_an_assessment_uses_is_not_deleted_and_the_dialog_says_why()
    {
        var me = _bed.Teacher();
        var used = await QuestionAsync(me, "Used");
        var draft = (await _assessments.CreateAsync(me, new("Quiz", "", AssessmentMode.Exam, null, 0m, FeedbackRelease.Immediately))).Id!.Value;
        Assert.True((await _assessments.AddQuestionAsync(me, draft, used, 2m)).Succeeded);
        var vm = await LoadedAsync(me);

        vm.OpenDelete(used);
        Assert.False(await vm.ConfirmDeleteAsync());

        Assert.NotNull(vm.DeleteTarget);
        Assert.Equal(QuestionBankText.Describe(QuestionError.InUse), vm.DeleteError);
        Assert.Equal(1, _bed.Count(db => db.Questions.Where(q => q.Id == used)));

        vm.CloseDelete();
        Assert.Null(vm.DeleteTarget);
        Assert.Null(vm.DeleteError);
    }

    [Fact]
    public async Task A_student_is_refused_and_nothing_can_be_cloned()
    {
        var teacher = _bed.Teacher();
        var shared = await QuestionAsync(teacher, "Shared", shared: true);
        var vm = await LoadedAsync(_bed.Student());

        Assert.True(vm.Loaded);
        Assert.True(vm.AccessDenied);
        Assert.Equal(QuestionBankText.NotAllowed, vm.Message);
        Assert.Empty(vm.All);

        Assert.False(await vm.CloneAsync(shared));
        Assert.Equal(1, _bed.Count(db => db.Questions));
    }
}
