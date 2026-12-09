using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Application.SystemSettings;
using AdAstra.Domain;
using AdAstra.IntegrationTests.Academic;
using Xunit;

namespace AdAstra.IntegrationTests.Assessments;

/// <summary>
/// P05-F07 editor half (s80): the "Classes and schedule" tab of the assessment editor against the REAL services and a real
/// SQLite file. The teacher's own active classes are listed; a ticked class has opening / closing times typed in the PC's
/// local time (stored in UTC) and a time limit. The schedule has its own Save, because a published assessment's schedule may
/// still change (s79 decision 1) while its fields may not. The service decides what is valid; these tests show the tab puts
/// each answer beside the right class and converts times both ways. The PC's zone here is UTC+8, so a missed conversion shows.
/// </summary>
[Trait("Category", "Integration")]
public sealed class AssessmentEditorScheduleTests : IDisposable
{
    private static readonly TimeZoneInfo PlusEight = TimeZoneInfo.CreateCustomTimeZone("Test+8", TimeSpan.FromHours(8), "Test+8", "Test+8");

    private readonly AcademicTestBed _bed = new();
    private readonly CurrentSession _session = new();
    private readonly AssessmentService _svc;
    private readonly QuestionService _questions;

    public AssessmentEditorScheduleTests()
    {
        var guard = new Guard(_bed.Factory, _bed.Clock);
        _svc = new AssessmentService(_bed.Factory, guard, _bed.Clock);
        _questions = new QuestionService(_bed.Factory, guard, _bed.Clock);
        _bed.Clock.SetLocalTimeZone(PlusEight);
    }

    public void Dispose() => _bed.Dispose();

    private AssessmentEditorViewModel NewViewModel() => new(_svc, _questions, _bed.MyClasses, new SystemSettingsService(_bed.Factory, new Guard(_bed.Factory, _bed.Clock), _bed.Clock), _session, _bed.Clock);

    private void SignIn(Actor actor) =>
        _session.SignIn(new SignedInUser(actor.UserId, "someone", "Sample Teacher", actor.Roles, false));

    private static DateTime Utc(int day, int hour) => new(2026, 12, day, hour, 0, 0, DateTimeKind.Utc);

    private async Task<long> DraftAsync(Actor owner, string title = "Quiz 1") =>
        (await _svc.CreateAsync(owner, new(title, "", AssessmentMode.Exam, null, 0m, FeedbackRelease.Immediately))).Id!.Value;

    private void SetStatus(long assessment, AssessmentStatus status)
    {
        using var db = _bed.Factory.Create();
        db.Assessments.Single(a => a.Id == assessment).Status = status;
        db.SaveChanges();
    }

    /// <summary>Admin, a teacher assigned to BSCS 1-A and BSCS 1-B (CS101, active term), and a class of another teacher.</summary>
    private async Task<(Actor Admin, Actor Teacher, long Term, long A, long B, long Foreign)> ClassesAsync()
    {
        var admin = _bed.Admin();
        var teacher = _bed.Teacher();
        var other = _bed.Teacher();
        var ids = await _bed.BuildBasicAsync(admin);
        var b = (await _bed.Service.CreateSectionAsync(admin, ids.Term, ids.Subject, "BSCS 1-B")).Id!.Value;
        var foreign = (await _bed.Service.CreateSectionAsync(admin, ids.Term, ids.Subject, "BSCS 1-C")).Id!.Value;
        Assert.True((await _bed.Service.AssignTeacherAsync(admin, ids.Section, teacher.UserId)).Succeeded);
        Assert.True((await _bed.Service.AssignTeacherAsync(admin, b, teacher.UserId)).Succeeded);
        Assert.True((await _bed.Service.AssignTeacherAsync(admin, foreign, other.UserId)).Succeeded);
        return (admin, teacher, ids.Term, ids.Section, b, foreign);
    }

    private static ScheduleRow Row(AssessmentEditorViewModel vm, long sectionId) => vm.Schedule.Single(r => r.SectionId == sectionId);

    // ---- acceptance --------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_teacher_gives_a_draft_to_one_of_their_classes_in_local_time_and_it_is_stored_in_utc()
    {
        var (_, me, _, a, b, foreign) = await ClassesAsync();
        var quiz = await DraftAsync(me);
        SignIn(me);
        var vm = NewViewModel();

        await vm.LoadAsync(quiz);

        Assert.True(vm.CanEditSchedule);
        Assert.Equal([a, b], vm.Schedule.Select(r => r.SectionId));                   // own classes only, by subject then section
        Assert.DoesNotContain(vm.Schedule, r => r.SectionId == foreign);
        Assert.Equal(("CS101 · BSCS 1-A", "1st Semester", false, false), (Row(vm, a).Name, Row(vm, a).TermName, Row(vm, a).Given, Row(vm, a).Locked));
        Assert.False(vm.ScheduleChanged);

        var row = Row(vm, b);
        row.Given = true;
        row.Opens = "2026-12-10T21:00";                                                // 13:00 UTC at UTC+8
        row.Closes = "2026-12-10T23:00";
        row.TimeLimit = 90m;
        Assert.True(vm.ScheduleChanged);
        Assert.False(vm.IsChanged);                                                    // the fields are a different save

        Assert.True(await vm.SaveScheduleAsync());

        var stored = Assert.Single((await _svc.GetScheduleAsync(me, quiz))!);
        Assert.Equal((b, Utc(10, 13), Utc(10, 15), 90), (stored.SectionId, stored.OpensUtc, stored.ClosesUtc, stored.TimeLimitMinutes));
        Assert.False(vm.ScheduleChanged);
        Assert.Equal(AssessmentEditorText.ScheduleSaved, vm.Message);
        Assert.False(vm.MessageIsError);
    }

    // ---- loading -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Reopening_shows_each_stored_class_in_local_time_and_untimed_empty_fields_stay_empty()
    {
        var (_, me, _, a, b, _) = await ClassesAsync();
        var quiz = await DraftAsync(me);
        Assert.True((await _svc.SetScheduleAsync(me, quiz, [new(a, Utc(9, 0), null, null), new(b, null, Utc(11, 16), 45)])).Succeeded);
        SignIn(me);
        var vm = NewViewModel();

        await vm.LoadAsync(quiz);

        Assert.Equal((true, "2026-12-09T08:00", (string?)null, (decimal?)null), (Row(vm, a).Given, Row(vm, a).Opens, Row(vm, a).Closes, Row(vm, a).TimeLimit));
        Assert.Equal((true, (string?)null, "2026-12-12T00:00", (decimal?)45m), (Row(vm, b).Given, Row(vm, b).Opens, Row(vm, b).Closes, Row(vm, b).TimeLimit));
        Assert.False(vm.ScheduleChanged);
    }

    [Fact]
    public async Task A_new_assessment_has_no_schedule_until_its_draft_is_saved_then_lists_the_classes()
    {
        var (_, me, _, a, b, _) = await ClassesAsync();
        SignIn(me);
        var vm = NewViewModel();

        await vm.LoadAsync(null);

        Assert.False(vm.CanEditSchedule);
        Assert.Empty(vm.Schedule);
        Assert.False(await vm.SaveScheduleAsync());

        vm.Title = "Loops quiz";
        Assert.True(await vm.SaveAsync());

        Assert.True(vm.CanEditSchedule);
        Assert.Equal([a, b], vm.Schedule.Select(r => r.SectionId));
    }

    [Fact]
    public async Task A_class_in_an_archived_term_is_shown_locked_when_given_hidden_otherwise_and_kept_when_another_change_is_saved()
    {
        var (admin, me, term, a, _, _) = await ClassesAsync();
        var quiz = await DraftAsync(me);
        Assert.True((await _svc.SetScheduleAsync(me, quiz, [new(a, Utc(9, 0), Utc(9, 2), 60)])).Succeeded);
        Assert.True((await _bed.Service.SetTermStatusAsync(admin, term, TermStatus.Archived)).Succeeded);
        SignIn(me);
        var vm = NewViewModel();

        await vm.LoadAsync(quiz);

        var row = Assert.Single(vm.Schedule);                                          // B is archived and not given: not offered
        Assert.Equal((a, true, true), (row.SectionId, row.Given, row.Locked));
        Assert.True(await vm.SaveScheduleAsync());                                     // kept as it is
        Assert.Equal(Utc(9, 2), Assert.Single((await _svc.GetScheduleAsync(me, quiz))!).ClosesUtc);
    }

    // ---- refusals beside the class -----------------------------------------------------------------------------

    [Fact]
    public async Task A_closing_time_before_the_opening_time_is_refused_beside_that_class_and_nothing_is_saved()
    {
        var (_, me, _, a, b, _) = await ClassesAsync();
        var quiz = await DraftAsync(me);
        SignIn(me);
        var vm = NewViewModel();
        await vm.LoadAsync(quiz);
        vm.Tab = AssessmentEditorViewModel.DetailsTab;

        Row(vm, a).Given = true;
        var row = Row(vm, b);
        row.Given = true;
        row.Opens = "2026-12-10T21:00";
        row.Closes = "2026-12-10T20:00";
        row.TimeLimit = 2000m;

        Assert.False(await vm.SaveScheduleAsync());

        Assert.Equal("The closing time must be after the opening time.", vm.ScheduleError(b, ScheduleField.Closes));
        Assert.Equal("Set a time limit from 1 to 1,440 minutes, or leave it untimed.", vm.ScheduleError(b, ScheduleField.TimeLimit));
        Assert.Null(vm.ScheduleError(a, ScheduleField.Closes));
        Assert.True(vm.ScheduleHasErrors);
        Assert.Equal(AssessmentEditorViewModel.ScheduleTab, vm.Tab);
        Assert.Equal((AssessmentEditorText.ScheduleFixErrors, true), (vm.Message, vm.MessageIsError));
        Assert.True(vm.ScheduleChanged);                                               // what was typed stays
        Assert.Empty((await _svc.GetScheduleAsync(me, quiz))!);
    }

    [Fact]
    public async Task An_unreadable_time_is_refused_on_the_screen_before_the_service_is_asked()
    {
        var (_, me, _, a, _, _) = await ClassesAsync();
        var quiz = await DraftAsync(me);
        SignIn(me);
        var vm = NewViewModel();
        await vm.LoadAsync(quiz);

        var row = Row(vm, a);
        row.Given = true;
        row.Opens = "next tuesday";

        Assert.False(await vm.SaveScheduleAsync());

        Assert.Equal(AssessmentEditorText.UnreadableTime, vm.ScheduleError(a, ScheduleField.Opens));
        Assert.Empty((await _svc.GetScheduleAsync(me, quiz))!);
        Assert.Empty(_bed.Audits("AssessmentScheduled"));
    }

    [Fact]
    public async Task Fixing_the_field_and_saving_again_clears_the_message_beside_the_class()
    {
        var (_, me, _, a, _, _) = await ClassesAsync();
        var quiz = await DraftAsync(me);
        SignIn(me);
        var vm = NewViewModel();
        await vm.LoadAsync(quiz);
        var row = Row(vm, a);
        row.Given = true;
        row.TimeLimit = 0m;
        Assert.False(await vm.SaveScheduleAsync());
        Assert.NotNull(vm.ScheduleError(a, ScheduleField.TimeLimit));

        row.TimeLimit = 30m;
        Assert.True(await vm.SaveScheduleAsync());

        Assert.Null(vm.ScheduleError(a, ScheduleField.TimeLimit));
        Assert.False(vm.ScheduleHasErrors);
        Assert.Equal(30, Assert.Single((await _svc.GetScheduleAsync(me, quiz))!).TimeLimitMinutes);
    }

    // ---- changes -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Unticking_a_class_takes_the_assessment_away_from_it_and_its_times_are_not_sent()
    {
        var (_, me, _, a, b, _) = await ClassesAsync();
        var quiz = await DraftAsync(me);
        Assert.True((await _svc.SetScheduleAsync(me, quiz, [new(a, Utc(9, 0), null, null), new(b, null, null, 30)])).Succeeded);
        SignIn(me);
        var vm = NewViewModel();
        await vm.LoadAsync(quiz);

        Row(vm, a).Given = false;
        Row(vm, a).TimeLimit = 5000m;                                                  // ignored: the class is no longer given

        Assert.True(await vm.SaveScheduleAsync());
        Assert.Equal(b, Assert.Single((await _svc.GetScheduleAsync(me, quiz))!).SectionId);
    }

    [Fact]
    public async Task Discard_puts_the_saved_schedule_back_and_clears_its_messages()
    {
        var (_, me, _, a, _, _) = await ClassesAsync();
        var quiz = await DraftAsync(me);
        Assert.True((await _svc.SetScheduleAsync(me, quiz, [new(a, Utc(9, 0), null, 20)])).Succeeded);
        SignIn(me);
        var vm = NewViewModel();
        await vm.LoadAsync(quiz);
        var row = Row(vm, a);
        row.Opens = "garbage";
        row.TimeLimit = 25m;
        Assert.False(await vm.SaveScheduleAsync());

        vm.DiscardSchedule();

        Assert.Equal(("2026-12-09T08:00", (decimal?)20m, true), (row.Opens, row.TimeLimit, row.Given));
        Assert.False(vm.ScheduleChanged);
        Assert.False(vm.ScheduleHasErrors);
        Assert.Null(vm.Message);
    }

    // ---- status ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_published_assessment_keeps_its_fields_read_only_but_its_schedule_can_still_be_saved()
    {
        var (_, me, _, a, _, _) = await ClassesAsync();
        var quiz = await DraftAsync(me);
        SetStatus(quiz, AssessmentStatus.Published);
        SignIn(me);
        var vm = NewViewModel();
        await vm.LoadAsync(quiz);

        Assert.True(vm.IsReadOnly);
        Assert.True(vm.CanEditSchedule);
        Row(vm, a).Given = true;
        Row(vm, a).Closes = "2026-12-20T17:00";

        Assert.True(await vm.SaveScheduleAsync());
        Assert.Equal(Utc(20, 9), Assert.Single((await _svc.GetScheduleAsync(me, quiz))!).ClosesUtc);
    }

    [Fact]
    public async Task A_closed_assessment_shows_its_schedule_but_offers_no_change()
    {
        var (_, me, _, a, _, _) = await ClassesAsync();
        var quiz = await DraftAsync(me);
        Assert.True((await _svc.SetScheduleAsync(me, quiz, [new(a, null, Utc(9, 0), null)])).Succeeded);
        SetStatus(quiz, AssessmentStatus.Closed);
        SignIn(me);
        var vm = NewViewModel();
        await vm.LoadAsync(quiz);

        Assert.False(vm.CanEditSchedule);
        Assert.True(Row(vm, a).Given);
        Row(vm, a).Closes = "2026-12-30T00:00";

        Assert.False(await vm.SaveScheduleAsync());
        Assert.Equal(Utc(9, 0), Assert.Single((await _svc.GetScheduleAsync(me, quiz))!).ClosesUtc);
    }

    [Fact]
    public async Task The_service_refusing_a_closed_assessment_after_the_page_loaded_is_shown_in_plain_words()
    {
        var (_, me, _, a, _, _) = await ClassesAsync();
        var quiz = await DraftAsync(me);
        SignIn(me);
        var vm = NewViewModel();
        await vm.LoadAsync(quiz);
        SetStatus(quiz, AssessmentStatus.Closed);                                      // closed in another window meanwhile

        Row(vm, a).Given = true;
        Assert.False(await vm.SaveScheduleAsync());

        Assert.Equal((AssessmentEditorText.Describe(AssessmentError.Closed), true), (vm.Message, vm.MessageIsError));
        Assert.False(vm.CanEditSchedule);                                              // read again: the page now knows it is closed
    }

    // ---- conversion ------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("2026-12-10T21:00", 13, 0)]
    [InlineData("2026-12-10T21:30:00", 13, 30)]                                        // the browser may add seconds
    [InlineData("2026-12-11T07:59", 23, 59)]
    public void A_local_time_from_the_date_time_field_is_read_in_the_pcs_zone(string local, int utcHour, int utcMinute)
    {
        Assert.True(AssessmentEditorViewModel.TryToUtc(local, PlusEight, out var utc));
        Assert.Equal(new DateTime(2026, 12, 10, utcHour, utcMinute, 0, DateTimeKind.Utc), utc);
        Assert.Equal(DateTimeKind.Utc, utc!.Value.Kind);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void An_empty_field_means_no_time(string? local)
    {
        Assert.True(AssessmentEditorViewModel.TryToUtc(local, PlusEight, out var utc));
        Assert.Null(utc);
    }

    [Theory]
    [InlineData("next tuesday")]
    [InlineData("2026-13-01T10:00")]
    [InlineData("10/12/2026 09:00")]
    public void An_unreadable_field_is_refused(string local) =>
        Assert.False(AssessmentEditorViewModel.TryToUtc(local, PlusEight, out _));

    [Fact]
    public void A_stored_utc_time_is_shown_in_the_format_the_date_time_field_takes()
    {
        Assert.Equal("2026-12-10T21:00", AssessmentEditorViewModel.ToLocalInput(Utc(10, 13), PlusEight));
        Assert.Null(AssessmentEditorViewModel.ToLocalInput(null, PlusEight));
    }
}
