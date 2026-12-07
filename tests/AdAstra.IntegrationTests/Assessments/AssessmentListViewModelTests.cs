using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Application.Execution;
using AdAstra.Domain;
using AdAstra.IntegrationTests.Academic;
using Xunit;

namespace AdAstra.IntegrationTests.Assessments;

/// <summary>P05-UI-03: the assessment list screen's state against the REAL service and a real SQLite file, without a browser.
/// The service decides what is allowed; these tests show the screen filters what it got and never offers more.</summary>
[Trait("Category", "Integration")]
public sealed class AssessmentListViewModelTests : IDisposable
{
    private readonly AcademicTestBed _bed = new();
    private readonly CurrentSession _session = new();
    private readonly AssessmentService _svc;
    private readonly QuestionService _questions;
    private readonly TestCaseService _tests;

    public AssessmentListViewModelTests()
    {
        var guard = new Guard(_bed.Factory, _bed.Clock);
        _svc = new AssessmentService(_bed.Factory, guard, _bed.Clock);
        _questions = new QuestionService(_bed.Factory, guard, _bed.Clock);
        _tests = new TestCaseService(_bed.Factory, guard, _bed.Clock);
    }

    public void Dispose() => _bed.Dispose();

    private AssessmentListViewModel NewViewModel() => new(_svc, _session, _bed.Clock);

    private void SignIn(Actor actor) =>
        _session.SignIn(new SignedInUser(actor.UserId, "someone", "Sample Teacher", actor.Roles, false));

    private async Task<long> DraftAsync(Actor owner, string title)
    {
        _bed.Clock.Advance(TimeSpan.FromMinutes(1));   // a distinct edit time, so "newest first" is a real order
        var result = await _svc.CreateAsync(owner, new(title, "", AssessmentMode.Exam, null, 0m, FeedbackRelease.Immediately));
        Assert.True(result.Succeeded);
        return result.Id!.Value;
    }

    private async Task<long> PublishedAsync(Actor owner, string title)
    {
        var question = (await _questions.CreateAsync(owner, new(title + " Q", "Add.", "", "python", QuestionDifficulty.Easy, "", false, ScoringMode.PartialCredit, "print(3)"))).Id!.Value;
        Assert.True((await _tests.AddAsync(owner, question, new("1 2", "3", false, ComparisonKind.IgnoreTrailingWhitespace, 0, 0, 1m))).Succeeded);
        using (var db = _bed.Factory.Create())
        {
            db.Questions.Single(q => q.Id == question).IsReady = true;
            db.SaveChanges();
        }
        var id = await DraftAsync(owner, title);
        Assert.True((await _svc.AddQuestionAsync(owner, id, question, 2m)).Succeeded);
        Assert.True((await _svc.PublishAsync(owner, id)).Succeeded);
        return id;
    }

    [Fact]
    public async Task A_teacher_sees_only_their_own_assessments_newest_edit_first_with_a_count()
    {
        var teacher = _bed.Teacher();
        var other = _bed.Teacher();
        var first = await DraftAsync(teacher, "Loops lab");
        await DraftAsync(other, "Someone else's quiz");
        var second = await PublishedAsync(teacher, "Arrays quiz");
        SignIn(teacher);
        var vm = NewViewModel();

        await vm.LoadAsync();

        Assert.True(vm.Loaded);
        Assert.False(vm.AccessDenied);
        Assert.Equal([second, first], vm.Shown.Select(a => a.Id));
        Assert.Equal("2 assessments", vm.CountText);
        Assert.False(vm.HasFilters);
        Assert.Same(_bed.Clock.LocalTimeZone, vm.Zone);
    }

    [Fact]
    public async Task Search_ignores_case_and_spaces_combines_with_the_status_filter_and_clears()
    {
        var teacher = _bed.Teacher();
        var loops = await DraftAsync(teacher, "Loops lab");
        var loopsQuiz = await PublishedAsync(teacher, "LOOPS quiz");
        await DraftAsync(teacher, "Arrays practice");
        SignIn(teacher);
        var vm = NewViewModel();
        await vm.LoadAsync();

        vm.Search = "  loops ";
        Assert.Equal([loopsQuiz, loops], vm.Shown.Select(a => a.Id));
        Assert.Equal("2 of 3 assessments", vm.CountText);
        Assert.True(vm.HasFilters);

        vm.StatusFilter = AssessmentStatus.Draft;
        Assert.Equal([loops], vm.Shown.Select(a => a.Id));

        vm.Search = "nothing like this";
        Assert.Empty(vm.Shown);
        Assert.Equal("0 of 3 assessments", vm.CountText);

        vm.ClearFilters();
        Assert.Equal(("", (AssessmentStatus?)null, false, 3), (vm.Search, vm.StatusFilter, vm.HasFilters, vm.Shown.Count));
        Assert.Equal("3 assessments", vm.CountText);
    }

    [Fact]
    public async Task Deleting_a_draft_asks_first_then_removes_it_refreshes_the_list_and_says_so()
    {
        var teacher = _bed.Teacher();
        var keep = await DraftAsync(teacher, "Keep me");
        var draft = await DraftAsync(teacher, "Loops lab");
        SignIn(teacher);
        var vm = NewViewModel();
        await vm.LoadAsync();

        vm.OpenDelete(draft);
        Assert.Equal(draft, vm.DeleteTarget?.Id);
        Assert.NotNull(await _svc.GetAsync(teacher, draft));   // opening the dialog deletes nothing

        Assert.True(await vm.ConfirmDeleteAsync());

        Assert.Null(vm.DeleteTarget);
        Assert.Null(await _svc.GetAsync(teacher, draft));
        Assert.Equal([keep], vm.Shown.Select(a => a.Id));
        Assert.Equal(("“Loops lab” was deleted.", false), (vm.Message, vm.MessageIsError));
    }

    [Fact]
    public async Task Cancel_closes_the_dialog_and_keeps_the_draft()
    {
        var teacher = _bed.Teacher();
        var draft = await DraftAsync(teacher, "Loops lab");
        SignIn(teacher);
        var vm = NewViewModel();
        await vm.LoadAsync();

        vm.OpenDelete(draft);
        vm.CloseDelete();

        Assert.Null(vm.DeleteTarget);
        Assert.False(await vm.ConfirmDeleteAsync());   // nothing open: nothing happens
        Assert.Single(vm.Shown);
        Assert.NotNull(await _svc.GetAsync(teacher, draft));
    }

    [Fact]
    public async Task A_published_assessment_or_an_unknown_id_opens_no_delete_dialog()
    {
        var teacher = _bed.Teacher();
        var published = await PublishedAsync(teacher, "Arrays quiz");
        SignIn(teacher);
        var vm = NewViewModel();
        await vm.LoadAsync();

        vm.OpenDelete(published);
        Assert.Null(vm.DeleteTarget);
        vm.OpenDelete(999_999);
        Assert.Null(vm.DeleteTarget);
    }

    [Fact]
    public async Task A_draft_that_is_already_gone_closes_the_dialog_refreshes_and_explains()
    {
        var teacher = _bed.Teacher();
        var draft = await DraftAsync(teacher, "Loops lab");
        SignIn(teacher);
        var vm = NewViewModel();
        await vm.LoadAsync();
        vm.OpenDelete(draft);
        Assert.True((await _svc.DeleteAsync(teacher, draft)).Succeeded);   // deleted behind the screen's back

        Assert.False(await vm.ConfirmDeleteAsync());

        Assert.Null(vm.DeleteTarget);
        Assert.Empty(vm.Shown);
        Assert.Equal(("That assessment no longer exists. The list has been refreshed.", true), (vm.Message, vm.MessageIsError));
    }

    [Fact]
    public async Task A_student_gets_a_notice_not_an_error_and_no_rows()
    {
        SignIn(_bed.Student());
        var vm = NewViewModel();

        await vm.LoadAsync();

        Assert.True(vm.Loaded);
        Assert.True(vm.AccessDenied);
        Assert.Empty(vm.All);
        Assert.Equal((AssessmentListViewModel.NotAllowedMessage, true), (vm.Message, vm.MessageIsError));
    }

    [Fact]
    public async Task Nobody_signed_in_gets_the_notice_too()
    {
        var vm = NewViewModel();

        await vm.LoadAsync();

        Assert.True(vm.AccessDenied);
    }
}
