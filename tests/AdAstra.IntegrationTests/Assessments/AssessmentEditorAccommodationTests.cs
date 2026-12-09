using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Application.SystemSettings;
using AdAstra.Domain;
using AdAstra.IntegrationTests.Academic;
using Xunit;

namespace AdAstra.IntegrationTests.Assessments;

/// <summary>
/// P05-F08 editor half (s83): the "Accommodations" tab of the assessment editor against the REAL services and a real SQLite
/// file. A teacher picks a student from the classes the assessment is given to and gives them extra minutes and / or an own
/// opening or closing time, typed in the PC's local time and stored in UTC. The tab has its own Save (like the schedule: a
/// published assessment's accommodations may still change). A student who has left the class is shown, kept and locked. The
/// service decides what is valid; these tests show the tab puts each answer beside the right student. The PC's zone is UTC+8.
/// </summary>
[Trait("Category", "Integration")]
public sealed class AssessmentEditorAccommodationTests : IDisposable
{
    private static readonly TimeZoneInfo PlusEight = TimeZoneInfo.CreateCustomTimeZone("Test+8", TimeSpan.FromHours(8), "Test+8", "Test+8");

    private readonly AcademicTestBed _bed = new();
    private readonly CurrentSession _session = new();
    private readonly AssessmentService _svc;
    private readonly QuestionService _questions;

    public AssessmentEditorAccommodationTests()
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

    private void SetStatus(long assessment, AssessmentStatus status)
    {
        using var db = _bed.Factory.Create();
        db.Assessments.Single(a => a.Id == assessment).Status = status;
        db.SaveChanges();
    }

    private sealed record Setup(Actor Admin, Actor Teacher, long A, long B, long Quiz, long Ana, long Ben, long Cid);

    /// <summary>A teacher with classes A and B; Quiz 1 given to A only. Ana and Ben are in A; Cid only in B.</summary>
    private async Task<Setup> SetupAsync()
    {
        var admin = _bed.Admin();
        var teacher = _bed.Teacher();
        var ids = await _bed.BuildBasicAsync(admin);
        var b = (await _bed.Service.CreateSectionAsync(admin, ids.Term, ids.Subject, "BSCS 1-B")).Id!.Value;
        Assert.True((await _bed.Service.AssignTeacherAsync(admin, ids.Section, teacher.UserId)).Succeeded);
        Assert.True((await _bed.Service.AssignTeacherAsync(admin, b, teacher.UserId)).Succeeded);
        var ben = _bed.AddUser("s-ben", UserStatus.Active, Role.Student);
        var ana = _bed.AddUser("s-ana", UserStatus.Active, Role.Student);
        var cid = _bed.AddUser("s-cid", UserStatus.Active, Role.Student);
        Assert.True((await _bed.Service.EnrolAsync(admin, ids.Section, ana)).Succeeded);
        Assert.True((await _bed.Service.EnrolAsync(admin, ids.Section, ben)).Succeeded);
        Assert.True((await _bed.Service.EnrolAsync(admin, b, cid)).Succeeded);
        var quiz = (await _svc.CreateAsync(teacher, new("Quiz 1", "", AssessmentMode.Exam, null, 0m, FeedbackRelease.Immediately))).Id!.Value;
        Assert.True((await _svc.SetScheduleAsync(teacher, quiz, [new(ids.Section, Utc(10, 13), Utc(10, 15), 90)])).Succeeded);
        SignIn(teacher);
        return new(admin, teacher, ids.Section, b, quiz, ana, ben, cid);
    }

    private static AccommodationRow Row(AssessmentEditorViewModel vm, long student) => vm.Accommodations.Single(r => r.StudentUserId == student);

    private static void Add(AssessmentEditorViewModel vm, long student)
    {
        vm.AddStudentId = student;
        Assert.True(vm.AddAccommodation());
    }

    // ---- acceptance --------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_teacher_gives_one_student_extra_minutes_and_another_an_own_window_in_local_time_and_it_is_stored_in_utc()
    {
        var s = await SetupAsync();
        var vm = NewViewModel();
        await vm.LoadAsync(s.Quiz);

        Assert.True(vm.CanEditAccommodations);
        Assert.Empty(vm.Accommodations);
        Assert.Equal([s.Ana, s.Ben], vm.AddableStudents.Select(x => x.StudentUserId));   // Cid's class isn't given the quiz
        Assert.False(vm.AccommodationsChanged);

        Add(vm, s.Ana);
        Row(vm, s.Ana).ExtraMinutes = 30m;
        Add(vm, s.Ben);
        Row(vm, s.Ben).Opens = "2026-12-11T21:00";                                       // 13:00 UTC at UTC+8
        Row(vm, s.Ben).Closes = "2026-12-11T23:00";
        Assert.True(vm.AccommodationsChanged);
        Assert.False(vm.IsChanged);                                                      // fields and schedule are other saves
        Assert.False(vm.ScheduleChanged);
        Assert.Empty(vm.AddableStudents);                                                // each student once

        Assert.True(await vm.SaveAccommodationsAsync());

        var stored = (await _svc.GetAccommodationsAsync(s.Teacher, s.Quiz))!.Accommodations;
        Assert.Collection(stored,
            r => Assert.Equal((s.Ana, 30, (DateTime?)null, (DateTime?)null), (r.StudentUserId, r.ExtraMinutes, r.OpensUtc, r.ClosesUtc)),
            r => Assert.Equal((s.Ben, 0, (DateTime?)Utc(11, 13), (DateTime?)Utc(11, 15)), (r.StudentUserId, r.ExtraMinutes, r.OpensUtc, r.ClosesUtc)));
        Assert.False(vm.AccommodationsChanged);
        Assert.Null(Row(vm, s.Ben).ExtraMinutes);                                        // none shows as an empty box, not 0
        Assert.Equal(AssessmentEditorText.AccommodationsSaved, vm.Message);
        Assert.False(vm.MessageIsError);
    }

    // ---- loading -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Reopening_shows_each_row_by_name_in_local_time_and_only_unlisted_students_can_be_added()
    {
        var s = await SetupAsync();
        Assert.True((await _svc.SetAccommodationsAsync(s.Teacher, s.Quiz, [new(s.Ben, 15, null, Utc(11, 16))])).Succeeded);
        var vm = NewViewModel();

        await vm.LoadAsync(s.Quiz);

        var ben = Assert.Single(vm.Accommodations);
        Assert.Equal(("Sample s-ben · s-ben", true, false), (ben.Name, ben.InClass, ben.Locked));
        Assert.Equal(((decimal?)15m, (string?)null, "2026-12-12T00:00"), (ben.ExtraMinutes, ben.Opens, ben.Closes));
        Assert.Equal([s.Ana], vm.AddableStudents.Select(x => x.StudentUserId));
        Assert.False(vm.AccommodationsChanged);
    }

    [Fact]
    public async Task A_new_assessment_has_no_accommodations_and_offers_no_change()
    {
        var s = await SetupAsync();
        var vm = NewViewModel();

        await vm.LoadAsync(null);

        Assert.False(vm.CanEditAccommodations);
        Assert.Empty(vm.Accommodations);
        Assert.Empty(vm.AddableStudents);
        vm.AddStudentId = s.Ana;
        Assert.False(vm.AddAccommodation());
        Assert.False(await vm.SaveAccommodationsAsync());
    }

    // ---- add, remove, discard ----------------------------------------------------------------------------------

    [Fact]
    public async Task Adding_without_choosing_a_student_says_so_and_adds_nothing()
    {
        var s = await SetupAsync();
        var vm = NewViewModel();
        await vm.LoadAsync(s.Quiz);

        Assert.False(vm.AddAccommodation());

        Assert.Equal(AssessmentEditorText.ChooseStudent, vm.AccommodationAddError);
        Assert.Empty(vm.Accommodations);
        Add(vm, s.Ana);
        Assert.Null(vm.AccommodationAddError);
        Assert.Null(vm.AddStudentId);                                                    // the picker is cleared for the next one
        vm.AddStudentId = s.Ana;                                                         // already listed
        Assert.False(vm.AddAccommodation());
        Assert.Single(vm.Accommodations);
    }

    [Fact]
    public async Task Removing_a_row_and_saving_takes_the_student_off_the_list()
    {
        var s = await SetupAsync();
        Assert.True((await _svc.SetAccommodationsAsync(s.Teacher, s.Quiz, [new(s.Ana, 30, null, null), new(s.Ben, 10, null, null)])).Succeeded);
        var vm = NewViewModel();
        await vm.LoadAsync(s.Quiz);

        vm.RemoveAccommodation(s.Ana);

        Assert.True(vm.AccommodationsChanged);
        Assert.Contains(vm.AddableStudents, x => x.StudentUserId == s.Ana);              // may be added again
        Assert.True(await vm.SaveAccommodationsAsync());
        Assert.Equal([s.Ben], (await _svc.GetAccommodationsAsync(s.Teacher, s.Quiz))!.Accommodations.Select(r => r.StudentUserId));
    }

    [Fact]
    public async Task Discard_puts_back_removed_rows_drops_added_ones_and_restores_typed_values()
    {
        var s = await SetupAsync();
        Assert.True((await _svc.SetAccommodationsAsync(s.Teacher, s.Quiz, [new(s.Ana, 30, null, null)])).Succeeded);
        var vm = NewViewModel();
        await vm.LoadAsync(s.Quiz);

        Row(vm, s.Ana).ExtraMinutes = 99m;
        Add(vm, s.Ben);
        vm.RemoveAccommodation(s.Ana);
        vm.DiscardAccommodations();

        var ana = Assert.Single(vm.Accommodations);
        Assert.Equal((s.Ana, (decimal?)30m), (ana.StudentUserId, ana.ExtraMinutes));
        Assert.False(vm.AccommodationsChanged);
        Assert.Equal([s.Ben], vm.AddableStudents.Select(x => x.StudentUserId));
    }

    [Fact]
    public async Task Editing_a_saved_row_and_putting_the_value_back_is_not_a_change()
    {
        var s = await SetupAsync();
        Assert.True((await _svc.SetAccommodationsAsync(s.Teacher, s.Quiz, [new(s.Ana, 30, null, null)])).Succeeded);
        var vm = NewViewModel();
        await vm.LoadAsync(s.Quiz);

        Row(vm, s.Ana).ExtraMinutes = 45m;
        Assert.True(vm.AccommodationsChanged);
        Row(vm, s.Ana).ExtraMinutes = 30m;
        Assert.False(vm.AccommodationsChanged);
    }

    // ---- a student who left ------------------------------------------------------------------------------------

    [Fact]
    public async Task A_student_who_left_is_shown_locked_and_saving_the_list_keeps_their_row()
    {
        var s = await SetupAsync();
        Assert.True((await _svc.SetAccommodationsAsync(s.Teacher, s.Quiz, [new(s.Ana, 30, null, null)])).Succeeded);
        Assert.True((await _bed.Service.UnenrolAsync(s.Admin, s.A, s.Ana)).Succeeded);
        var vm = NewViewModel();
        await vm.LoadAsync(s.Quiz);

        var ana = Row(vm, s.Ana);
        Assert.Equal((false, true), (ana.InClass, ana.Locked));
        Assert.Equal([s.Ben], vm.AddableStudents.Select(x => x.StudentUserId));
        Add(vm, s.Ben);
        Row(vm, s.Ben).ExtraMinutes = 20m;

        Assert.True(await vm.SaveAccommodationsAsync());

        Assert.Equal([s.Ana, s.Ben], (await _svc.GetAccommodationsAsync(s.Teacher, s.Quiz))!.Accommodations.Select(r => r.StudentUserId));
        Assert.False(Row(vm, s.Ana).InClass);
    }

    // ---- refusals ----------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_services_refusals_go_beside_each_student_and_field_and_nothing_is_saved()
    {
        var s = await SetupAsync();
        var vm = NewViewModel();
        await vm.LoadAsync(s.Quiz);
        vm.Tab = AssessmentEditorViewModel.DetailsTab;
        Add(vm, s.Ana);                                                                  // gives nothing
        Add(vm, s.Ben);
        Row(vm, s.Ben).ExtraMinutes = 2000m;
        Row(vm, s.Ben).Opens = "2026-12-11T23:00";
        Row(vm, s.Ben).Closes = "2026-12-11T21:00";

        Assert.False(await vm.SaveAccommodationsAsync());

        Assert.NotNull(vm.AccommodationError(s.Ana, AccommodationField.Student));
        Assert.Null(vm.AccommodationError(s.Ana, AccommodationField.ExtraMinutes));
        Assert.Contains("1,440", vm.AccommodationError(s.Ben, AccommodationField.ExtraMinutes));
        Assert.Equal("The closing time must be after the opening time.", vm.AccommodationError(s.Ben, AccommodationField.Closes));
        Assert.True(vm.AccommodationsHaveErrors);
        Assert.Equal(AssessmentEditorViewModel.AccommodationsTab, vm.Tab);
        Assert.Equal((AssessmentEditorText.AccommodationsFixErrors, true), (vm.Message, vm.MessageIsError));
        Assert.True(vm.AccommodationsChanged);                                           // what was typed stays
        Assert.Empty((await _svc.GetAccommodationsAsync(s.Teacher, s.Quiz))!.Accommodations);

        vm.DiscardAccommodations();
        Assert.False(vm.AccommodationsHaveErrors);
    }

    [Fact]
    public async Task An_unreadable_time_is_refused_on_screen_before_the_service_is_asked()
    {
        var s = await SetupAsync();
        var vm = NewViewModel();
        await vm.LoadAsync(s.Quiz);
        Add(vm, s.Ana);
        Row(vm, s.Ana).Opens = "tomorrow";
        Row(vm, s.Ana).ExtraMinutes = 10m;

        Assert.False(await vm.SaveAccommodationsAsync());

        Assert.Equal(AssessmentEditorText.UnreadableTime, vm.AccommodationError(s.Ana, AccommodationField.Opens));
        Assert.Empty(_bed.Audits("AssessmentAccommodationsSet"));
    }

    [Fact]
    public async Task A_published_assessment_still_takes_accommodations_but_a_closed_one_does_not()
    {
        var s = await SetupAsync();
        SetStatus(s.Quiz, AssessmentStatus.Published);
        var vm = NewViewModel();
        await vm.LoadAsync(s.Quiz);
        Assert.True(vm.CanEditAccommodations);
        Add(vm, s.Ana);
        Row(vm, s.Ana).ExtraMinutes = 15m;
        Assert.True(await vm.SaveAccommodationsAsync());

        SetStatus(s.Quiz, AssessmentStatus.Closed);
        var closed = NewViewModel();
        await closed.LoadAsync(s.Quiz);
        Assert.False(closed.CanEditAccommodations);
        Assert.Single(closed.Accommodations);                                            // still shown
        Assert.False(await closed.SaveAccommodationsAsync());
    }

    [Fact]
    public async Task Closed_in_another_window_meanwhile_the_save_is_refused_with_the_services_words()
    {
        var s = await SetupAsync();
        var vm = NewViewModel();
        await vm.LoadAsync(s.Quiz);
        Add(vm, s.Ana);
        Row(vm, s.Ana).ExtraMinutes = 15m;
        SetStatus(s.Quiz, AssessmentStatus.Closed);

        Assert.False(await vm.SaveAccommodationsAsync());

        Assert.Equal((AssessmentEditorText.Describe(AssessmentError.Closed), true), (vm.Message, vm.MessageIsError));
        Assert.False(vm.CanEditAccommodations);
    }

    // ---- with the schedule -------------------------------------------------------------------------------------

    [Fact]
    public async Task Saving_the_schedule_updates_who_can_be_added_and_keeps_typed_rows()
    {
        var s = await SetupAsync();
        var vm = NewViewModel();
        await vm.LoadAsync(s.Quiz);
        Add(vm, s.Ana);
        Row(vm, s.Ana).ExtraMinutes = 25m;

        vm.Schedule.Single(r => r.SectionId == s.B).Given = true;                        // give the quiz to Cid's class too
        Assert.True(await vm.SaveScheduleAsync());

        Assert.Equal([s.Ben, s.Cid], vm.AddableStudents.Select(x => x.StudentUserId));
        Assert.Equal((decimal?)25m, Row(vm, s.Ana).ExtraMinutes);
        Assert.True(vm.AccommodationsChanged);
    }

    [Fact]
    public async Task Taking_a_class_off_the_schedule_marks_its_listed_students_as_no_longer_in_class()
    {
        var s = await SetupAsync();
        Assert.True((await _svc.SetAccommodationsAsync(s.Teacher, s.Quiz, [new(s.Ana, 30, null, null)])).Succeeded);
        var vm = NewViewModel();
        await vm.LoadAsync(s.Quiz);
        Add(vm, s.Ben);                                                                  // added, not saved yet

        vm.Schedule.Single(r => r.SectionId == s.A).Given = false;
        Assert.True(await vm.SaveScheduleAsync());

        Assert.True(Row(vm, s.Ana).Locked);
        Assert.True(Row(vm, s.Ben).Locked);                                              // an unsaved row follows the classes too
        Assert.Empty(vm.AddableStudents);
    }
}
