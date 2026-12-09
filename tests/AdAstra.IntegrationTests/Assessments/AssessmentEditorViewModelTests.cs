using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Application.SystemSettings;
using AdAstra.Application.Execution;
using AdAstra.Domain;
using AdAstra.IntegrationTests.Academic;
using Xunit;

namespace AdAstra.IntegrationTests.Assessments;

/// <summary>P05-UI-04: the assessment editor's state against the REAL services and a real SQLite file, without a browser.
/// The service decides what is valid and allowed; these tests show the screen puts each answer in the right place and never
/// offers more than the service allows.</summary>
[Trait("Category", "Integration")]
public sealed class AssessmentEditorViewModelTests : IDisposable
{
    private readonly AcademicTestBed _bed = new();
    private readonly CurrentSession _session = new();
    private readonly AssessmentService _svc;
    private readonly QuestionService _questions;
    private readonly TestCaseService _tests;

    public AssessmentEditorViewModelTests()
    {
        var guard = new Guard(_bed.Factory, _bed.Clock);
        _svc = new AssessmentService(_bed.Factory, guard, _bed.Clock);
        _questions = new QuestionService(_bed.Factory, guard, _bed.Clock);
        _tests = new TestCaseService(_bed.Factory, guard, _bed.Clock);
    }

    public void Dispose() => _bed.Dispose();

    private AssessmentEditorViewModel NewViewModel() => new(_svc, _questions, _bed.MyClasses, new SystemSettingsService(_bed.Factory, new Guard(_bed.Factory, _bed.Clock), _bed.Clock), _session, _bed.Clock);

    private void SignIn(Actor actor) =>
        _session.SignIn(new SignedInUser(actor.UserId, "someone", "Sample Teacher", actor.Roles, false));

    private async Task<long> DraftAsync(Actor owner, string title, AssessmentMode mode = AssessmentMode.Exam)
    {
        var result = await _svc.CreateAsync(owner, new(title, "Read carefully.", mode, 3, 10m, FeedbackRelease.AfterClose));
        Assert.True(result.Succeeded);
        return result.Id!.Value;
    }

    private async Task<long> QuestionAsync(Actor owner, string title, bool ready = true, bool withTest = true, bool shared = false)
    {
        var id = (await _questions.CreateAsync(owner, new(title, "Add.", "", "python", QuestionDifficulty.Easy, "", shared, ScoringMode.PartialCredit, "print(3)"))).Id!.Value;
        if (withTest) Assert.True((await _tests.AddAsync(owner, id, new("1 2", "3", false, ComparisonKind.IgnoreTrailingWhitespace, 0, 0, 1m))).Succeeded);
        if (ready) SetReady(id, true);
        return id;
    }

    private void SetReady(long questionId, bool ready)
    {
        using var db = _bed.Factory.Create();
        db.Questions.Single(q => q.Id == questionId).IsReady = ready;
        db.SaveChanges();
    }

    // ---- create, reopen, edit --------------------------------------------------------------------------------

    [Fact]
    public async Task A_new_assessment_starts_empty_refuses_a_missing_title_in_its_field_then_saves_as_a_draft()
    {
        var teacher = _bed.Teacher();
        SignIn(teacher);
        var vm = NewViewModel();

        await vm.LoadAsync(null);

        Assert.True(vm.Loaded);
        Assert.True(vm.IsNew);
        Assert.False(vm.IsReadOnly);
        Assert.Equal("", vm.Title);
        Assert.Equal(AssessmentMode.Assignment, vm.Mode);
        Assert.Null(vm.MaxSubmissions);
        Assert.Equal(0m, vm.PenaltyPercent);
        Assert.Equal(FeedbackRelease.Immediately, vm.FeedbackRelease);

        vm.Title = "   ";
        Assert.False(await vm.SaveAsync());
        Assert.True(vm.HasErrors);
        Assert.Equal("Give the assessment a title.", vm.Error(AssessmentField.Title));
        Assert.Null(vm.Error(AssessmentField.Penalty));
        Assert.Equal(AssessmentEditorViewModel.DetailsTab, vm.Tab);
        Assert.False(vm.RulesHaveErrors);
        Assert.True(vm.IsNew);
        Assert.Empty(await _svc.ListAsync(teacher));

        vm.Title = "Loops quiz";
        vm.Mode = AssessmentMode.Exam;
        Assert.True(await vm.SaveAsync());

        Assert.False(vm.IsNew);
        Assert.False(vm.HasErrors);
        Assert.Null(vm.Error(AssessmentField.Title));
        Assert.False(vm.IsChanged);
        Assert.Equal(AssessmentEditorText.Created, vm.Message);
        Assert.False(vm.MessageIsError);
        var saved = Assert.Single(await _svc.ListAsync(teacher));
        Assert.Equal(saved.Id, vm.Id);
        Assert.Equal(("Loops quiz", AssessmentMode.Exam, AssessmentStatus.Draft), (saved.Title, saved.Mode, saved.Status));
    }

    [Fact]
    public async Task Reopening_shows_the_stored_fields_an_edit_is_a_change_until_saved_and_discard_puts_them_back()
    {
        var teacher = _bed.Teacher();
        var id = await DraftAsync(teacher, "Arrays lab");
        SignIn(teacher);
        var vm = NewViewModel();

        await vm.LoadAsync(id);

        Assert.Equal(id, vm.Id);
        Assert.Equal(("Arrays lab", "Read carefully.", AssessmentMode.Exam, 3m, 10m, FeedbackRelease.AfterClose),
            (vm.Title, vm.Instructions, vm.Mode, vm.MaxSubmissions, vm.PenaltyPercent, vm.FeedbackRelease));
        Assert.False(vm.IsChanged);

        vm.Title = "Arrays lab 2";
        Assert.True(vm.IsChanged);
        vm.Discard();
        Assert.Equal("Arrays lab", vm.Title);
        Assert.False(vm.IsChanged);

        vm.Instructions = "New words.";
        vm.MaxSubmissions = null;
        vm.PenaltyPercent = 0m;
        vm.FeedbackRelease = FeedbackRelease.Never;
        Assert.True(await vm.SaveAsync());
        Assert.Equal(AssessmentEditorText.Saved, vm.Message);
        Assert.False(vm.IsChanged);

        var stored = await _svc.GetAsync(teacher, id);
        Assert.Equal(("New words.", (int?)null, 0m, FeedbackRelease.Never),
            (stored!.Instructions, stored.MaxSubmissions, stored.PenaltyPercent, stored.FeedbackRelease));
    }

    [Fact]
    public async Task Each_refused_field_gets_its_own_message_and_nothing_is_saved()
    {
        var teacher = _bed.Teacher();
        var id = await DraftAsync(teacher, "Strings quiz");
        SignIn(teacher);
        var vm = NewViewModel();
        await vm.LoadAsync(id);

        vm.MaxSubmissions = 1;
        vm.PenaltyPercent = 5m;
        Assert.False(await vm.SaveAsync());

        Assert.Equal(AssessmentEditorViewModel.RulesTab, vm.Tab);   // the first tab with a message opens
        Assert.True(vm.RulesHaveErrors);

        Assert.Equal("A penalty needs more than one submission allowed; set it to 0 or allow more submissions.", vm.Error(AssessmentField.Penalty));
        Assert.Null(vm.Error(AssessmentField.MaxSubmissions));
        Assert.Equal(AssessmentEditorText.FixErrors, vm.Message);
        Assert.True(vm.MessageIsError);
        Assert.True(vm.IsChanged);
        Assert.Equal(3, (await _svc.GetAsync(teacher, id))!.MaxSubmissions);

        // An empty penalty box is read as 0, not as an error.
        vm.PenaltyPercent = null;
        Assert.True(await vm.SaveAsync());
        Assert.False(vm.HasErrors);
        Assert.Equal((1, 0m), ((await _svc.GetAsync(teacher, id))!.MaxSubmissions, (await _svc.GetAsync(teacher, id))!.PenaltyPercent));
    }

    [Fact]
    public async Task Another_teachers_assessment_or_a_missing_id_shows_not_found_and_a_student_is_refused()
    {
        var owner = _bed.Teacher();
        var id = await DraftAsync(owner, "Private quiz");
        SignIn(_bed.Teacher());
        var vm = NewViewModel();

        await vm.LoadAsync(id);
        Assert.True(vm.Loaded);
        Assert.True(vm.NotFound);
        Assert.Equal("", vm.Title);
        Assert.Empty(vm.Questions);

        var missing = NewViewModel();
        await missing.LoadAsync(999_999);
        Assert.True(missing.NotFound);

        SignIn(_bed.Student());
        var student = NewViewModel();
        await student.LoadAsync(null);
        Assert.True(student.AccessDenied);
        Assert.Equal(AssessmentEditorViewModel.NotAllowedMessage, student.Message);
        Assert.False(await student.SaveAsync());
    }

    // ---- questions ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_bank_offers_only_my_own_questions_not_yet_added_and_add_points_remove_go_to_the_service_at_once()
    {
        var teacher = _bed.Teacher();
        var other = _bed.Teacher();
        var mine1 = await QuestionAsync(teacher, "Sum of two numbers");
        var mine2 = await QuestionAsync(teacher, "Reverse a string", ready: false);
        await QuestionAsync(other, "Shared by another", shared: true);
        var id = await DraftAsync(teacher, "Loops quiz");
        SignIn(teacher);
        var vm = NewViewModel();
        await vm.LoadAsync(id);

        Assert.Equal([mine2, mine1], vm.Bank.Select(q => q.Id).Order().Reverse());
        Assert.Empty(vm.Questions);

        vm.AddQuestionId = mine1;
        vm.AddPoints = 15m;
        Assert.True(await vm.AddQuestionAsync());
        var row = Assert.Single(vm.Questions);
        Assert.Equal((mine1, 15m), (row.QuestionId, row.Points));
        Assert.Equal(15m, vm.TotalPoints);
        Assert.Equal([mine2], vm.Bank.Select(q => q.Id));
        Assert.Null(vm.AddQuestionId);
        Assert.Single((await _svc.GetAsync(teacher, id))!.Questions);

        Assert.False(await vm.SetPointsAsync(row.Id, 0m));
        Assert.Equal("Points must be above 0 and at most 1,000.", vm.QuestionError);
        Assert.Equal(15m, (await _svc.GetAsync(teacher, id))!.TotalPoints);

        Assert.True(await vm.SetPointsAsync(row.Id, 7.5m));
        Assert.Null(vm.QuestionError);
        Assert.Equal(7.5m, vm.TotalPoints);

        Assert.True(await vm.RemoveQuestionAsync(row.Id));
        Assert.Empty(vm.Questions);
        Assert.Equal(0m, vm.TotalPoints);
        Assert.Equal(2, vm.Bank.Count);
        Assert.Empty((await _svc.GetAsync(teacher, id))!.Questions);
    }

    [Fact]
    public async Task A_question_change_keeps_what_the_teacher_typed_but_has_not_saved()
    {
        var teacher = _bed.Teacher();
        var q = await QuestionAsync(teacher, "Sum of two numbers");
        var id = await DraftAsync(teacher, "Loops quiz");
        SignIn(teacher);
        var vm = NewViewModel();
        await vm.LoadAsync(id);

        vm.Title = "Typed, not saved";
        vm.AddQuestionId = q;
        Assert.True(await vm.AddQuestionAsync());

        Assert.Equal("Typed, not saved", vm.Title);
        Assert.True(vm.IsChanged);
        Assert.Equal("Loops quiz", (await _svc.GetAsync(teacher, id))!.Title);
    }

    [Fact]
    public async Task Adding_needs_a_saved_draft_and_a_chosen_question()
    {
        var teacher = _bed.Teacher();
        var q = await QuestionAsync(teacher, "Sum of two numbers");
        SignIn(teacher);
        var vm = NewViewModel();
        await vm.LoadAsync(null);

        vm.AddQuestionId = q;
        Assert.False(await vm.AddQuestionAsync());
        Assert.Empty(await _svc.ListAsync(teacher));

        vm.Title = "Quiz";
        Assert.True(await vm.SaveAsync());
        vm.AddQuestionId = null;
        Assert.False(await vm.AddQuestionAsync());
        Assert.Equal(AssessmentEditorText.ChooseQuestion, vm.QuestionError);
        Assert.Empty(vm.Questions);
    }

    // ---- publish -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Publish_lists_what_is_not_ready_and_is_refused_then_publishes_once_ready_and_the_draft_becomes_read_only()
    {
        var teacher = _bed.Teacher();
        var ready = await QuestionAsync(teacher, "Sum of two numbers");
        var notReady = await QuestionAsync(teacher, "Reverse a string", ready: false);
        var noTests = await QuestionAsync(teacher, "Binary search", ready: false, withTest: false);
        var id = await DraftAsync(teacher, "Loops quiz");
        foreach (var q in new[] { ready, notReady, noTests }) Assert.True((await _svc.AddQuestionAsync(teacher, id, q, 10m)).Succeeded);
        SignIn(teacher);
        var vm = NewViewModel();
        await vm.LoadAsync(id);

        vm.OpenPublish();
        Assert.True(vm.PublishOpen);
        Assert.False(vm.CanPublish);
        Assert.Contains(vm.PublishChecks, c => c.Passed && c.Text == "Question 1: Sum of two numbers is ready");
        Assert.Contains(vm.PublishChecks, c => !c.Passed && c.Text == "Question 2: Reverse a string is not ready");
        Assert.Contains(vm.PublishChecks, c => !c.Passed && c.Text == "Question 3: Binary search has no tests");
        Assert.False(await vm.ConfirmPublishAsync());
        Assert.Equal(AssessmentStatus.Draft, (await _svc.GetAsync(teacher, id))!.Status);

        vm.ClosePublish();
        Assert.False(vm.PublishOpen);
        SetReady(notReady, true);
        Assert.True(await vm.RemoveQuestionAsync(vm.Questions.Single(q => q.QuestionId == noTests).Id));
        await vm.LoadAsync(id);

        vm.OpenPublish();
        Assert.True(vm.CanPublish);
        Assert.All(vm.PublishChecks, c => Assert.True(c.Passed));
        Assert.True(await vm.ConfirmPublishAsync());

        Assert.False(vm.PublishOpen);
        Assert.Equal(AssessmentStatus.Published, vm.Status);
        Assert.True(vm.IsReadOnly);
        Assert.NotNull(vm.PublishedUtc);
        Assert.Equal(AssessmentEditorText.Published("Loops quiz"), vm.Message);
        Assert.Equal(AssessmentStatus.Published, (await _svc.GetAsync(teacher, id))!.Status);

        // Read-only means it: nothing more goes to the service from this screen.
        vm.Title = "Changed";
        Assert.False(await vm.SaveAsync());
        Assert.False(await vm.RemoveQuestionAsync(vm.Questions[0].Id));
        vm.OpenPublish();
        Assert.False(vm.PublishOpen);
        Assert.Equal("Loops quiz", (await _svc.GetAsync(teacher, id))!.Title);
        Assert.Equal(2, (await _svc.GetAsync(teacher, id))!.Questions.Count);
    }

    [Fact]
    public async Task Publish_waits_for_unsaved_changes_and_for_at_least_one_question()
    {
        var teacher = _bed.Teacher();
        var id = await DraftAsync(teacher, "Empty quiz");
        SignIn(teacher);
        var vm = NewViewModel();
        await vm.LoadAsync(id);

        vm.OpenPublish();
        Assert.False(vm.CanPublish);
        Assert.Contains(vm.PublishChecks, c => !c.Passed && c.Text == AssessmentEditorText.NoQuestions);
        vm.ClosePublish();

        Assert.True(await vm.AddQuestionDirectAsync(teacher, _svc, await QuestionAsync(teacher, "Sum of two numbers")));
        await vm.LoadAsync(id);
        vm.Title = "Renamed";
        vm.OpenPublish();
        Assert.False(vm.CanPublish);
        Assert.Contains(vm.PublishChecks, c => !c.Passed && c.Text == AssessmentEditorText.UnsavedChanges);
    }

    [Fact]
    public async Task A_problem_only_the_service_sees_is_shown_in_the_dialog_and_nothing_is_published()
    {
        var teacher = _bed.Teacher();
        var q = await QuestionAsync(teacher, "Sum of two numbers");
        var id = await DraftAsync(teacher, "Loops quiz");
        Assert.True((await _svc.AddQuestionAsync(teacher, id, q, 10m)).Succeeded);
        SignIn(teacher);
        var vm = NewViewModel();
        await vm.LoadAsync(id);
        vm.OpenPublish();
        Assert.True(vm.CanPublish);

        SetReady(q, false);   // changed behind the screen's back (another window, a test edit)
        Assert.False(await vm.ConfirmPublishAsync());

        Assert.True(vm.PublishOpen);
        Assert.Equal(["\"Sum of two numbers\" is not ready: run its reference solution against its tests first."], vm.PublishProblems);
        Assert.Equal(AssessmentStatus.Draft, (await _svc.GetAsync(teacher, id))!.Status);
    }

    [Fact]
    public async Task A_published_assessment_opens_read_only_with_its_frozen_questions()
    {
        var teacher = _bed.Teacher();
        var q = await QuestionAsync(teacher, "Sum of two numbers");
        var id = await DraftAsync(teacher, "Loops quiz");
        Assert.True((await _svc.AddQuestionAsync(teacher, id, q, 10m)).Succeeded);
        Assert.True((await _svc.PublishAsync(teacher, id)).Succeeded);
        Assert.True((await _questions.UpdateAsync(teacher, q, new("Renamed in the bank", "Add.", "", "python", QuestionDifficulty.Easy, "", false, ScoringMode.PartialCredit, "print(3)"))).Succeeded);
        SignIn(teacher);
        var vm = NewViewModel();

        await vm.LoadAsync(id);

        Assert.True(vm.IsReadOnly);
        Assert.Equal(AssessmentStatus.Published, vm.Status);
        Assert.Equal("Sum of two numbers", Assert.Single(vm.Questions).Title);
        Assert.Empty(vm.Bank);
        Assert.Null(vm.Message);
    }
}

/// <summary>Test-only shortcut: adds a bank question through the service, as another window would.</summary>
internal static class EditorTestExtensions
{
    public static async Task<bool> AddQuestionDirectAsync(this AssessmentEditorViewModel vm, Actor actor, AssessmentService svc, long questionId) =>
        (await svc.AddQuestionAsync(actor, vm.Id!.Value, questionId, 10m)).Succeeded;
}
