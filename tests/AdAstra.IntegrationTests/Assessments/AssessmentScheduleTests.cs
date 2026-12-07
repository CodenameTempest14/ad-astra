using AdAstra.Application.Academic;
using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Domain;
using AdAstra.IntegrationTests.Academic;
using Xunit;
using static AdAstra.IntegrationTests.Academic.AcademicTestBed;

namespace AdAstra.IntegrationTests.Assessments;

/// <summary>
/// P05-F07 / F-TCH-09 (s79): a teacher gives an assessment to their own classes, each with an optional window (opens,
/// closes) and an optional time limit. The first test is the acceptance test. Rules: own sections only (another teacher's
/// or a missing one answers NotFound, so ids don't leak); a class in an archived term can't be added or changed, only kept;
/// opens before closes; time limit 1..1440 minutes; each class once; the whole list is replaced in one transaction with
/// one audit row; a draft or a published assessment may be scheduled (a deadline can be moved), a closed one can't.
/// </summary>
[Trait("Category", "Integration")]
public sealed class AssessmentScheduleTests : IDisposable
{
    private readonly AcademicTestBed _bed = new();
    private readonly AssessmentService _svc;

    public AssessmentScheduleTests()
    {
        var guard = new Guard(_bed.Factory, _bed.Clock);
        _svc = new AssessmentService(_bed.Factory, guard, _bed.Clock);
    }

    public void Dispose() => _bed.Dispose();

    private static DateTime At(int day, int hour) => new(2026, 12, day, hour, 0, 0, DateTimeKind.Utc);

    private async Task<long> DraftAsync(Actor owner, string title = "Quiz 1") =>
        (await _svc.CreateAsync(owner, new(title, "", AssessmentMode.Exam, null, 0m, FeedbackRelease.Immediately))).Id!.Value;

    private void SetStatus(long assessment, AssessmentStatus status)
    {
        using var db = _bed.Factory.Create();
        db.Assessments.Single(a => a.Id == assessment).Status = status;
        db.SaveChanges();
    }

    private int Rows(long assessment) => _bed.Count(db => db.AssessmentSections.Where(s => s.AssessmentId == assessment));

    /// <summary>Admin, a teacher assigned to BSCS 1-A and BSCS 1-B (active term), and the ids.</summary>
    private async Task<(Actor Admin, Actor Teacher, long Term, long Subject, long A, long B)> ClassesAsync()
    {
        var admin = _bed.Admin();
        var teacher = _bed.Teacher();
        var ids = await _bed.BuildBasicAsync(admin);
        var b = (await _bed.Service.CreateSectionAsync(admin, ids.Term, ids.Subject, "BSCS 1-B")).Id!.Value;
        Assert.True((await _bed.Service.AssignTeacherAsync(admin, ids.Section, teacher.UserId)).Succeeded);
        Assert.True((await _bed.Service.AssignTeacherAsync(admin, b, teacher.UserId)).Succeeded);
        return (admin, teacher, ids.Term, ids.Subject, ids.Section, b);
    }

    [Fact]
    public async Task A_teacher_gives_an_assessment_to_two_of_their_classes_each_with_its_own_window_and_time_limit()
    {
        var (_, me, _, _, a, b) = await ClassesAsync();
        var quiz = await DraftAsync(me);

        var set = await _svc.SetScheduleAsync(me, quiz,
        [
            new(b, At(10, 13), At(10, 15), 90),
            new(a, At(9, 8), null, null),
        ]);

        Assert.True(set.Succeeded, set.Error?.ToString());
        var schedule = await _svc.GetScheduleAsync(me, quiz);
        Assert.NotNull(schedule);
        Assert.Collection(schedule,                                                         // by subject code, then section name
            s =>
            {
                Assert.Equal((a, "CS101", "BSCS 1-A", "1st Semester", TermStatus.Active), (s.SectionId, s.SubjectCode, s.SectionName, s.TermName, s.TermStatus));
                Assert.Equal((At(9, 8), (DateTime?)null, (int?)null), (s.OpensUtc, s.ClosesUtc, s.TimeLimitMinutes));
            },
            s => Assert.Equal((b, At(10, 13), At(10, 15), 90), (s.SectionId, s.OpensUtc, s.ClosesUtc, s.TimeLimitMinutes)));
        var audit = Assert.Single(_bed.Audits("AssessmentScheduled"));
        Assert.Equal(quiz.ToString(System.Globalization.CultureInfo.InvariantCulture), audit.TargetId);
        Assert.Equal("Quiz 1 (2 classes)", audit.Details);

        // Saving again replaces the list: BSCS 1-A is taken off, BSCS 1-B's deadline moves.
        Assert.True((await _svc.SetScheduleAsync(me, quiz, [new(b, At(10, 13), At(11, 15), 90)])).Succeeded);
        var after = Assert.Single((await _svc.GetScheduleAsync(me, quiz))!);
        Assert.Equal((b, At(11, 15)), (after.SectionId, after.ClosesUtc));
        Assert.Equal(1, Rows(quiz));
    }

    [Fact]
    public async Task An_empty_list_takes_the_assessment_off_every_class()
    {
        var (_, me, _, _, a, _) = await ClassesAsync();
        var quiz = await DraftAsync(me);
        Assert.True((await _svc.SetScheduleAsync(me, quiz, [new(a, null, null, null)])).Succeeded);

        Assert.True((await _svc.SetScheduleAsync(me, quiz, [])).Succeeded);

        Assert.Empty((await _svc.GetScheduleAsync(me, quiz))!);
        Assert.Equal("Quiz 1 (0 classes)", _bed.Audits("AssessmentScheduled").Last().Details);
    }

    [Fact]
    public async Task Another_teachers_class_or_a_missing_one_is_not_found_and_nothing_is_saved()
    {
        var (admin, me, term, subject, a, _) = await ClassesAsync();
        var foreign = (await _bed.Service.CreateSectionAsync(admin, term, subject, "BSCS 1-C")).Id!.Value;   // nobody's, so not mine
        Assert.True((await _bed.Service.AssignTeacherAsync(admin, foreign, _bed.Teacher().UserId)).Succeeded);
        var quiz = await DraftAsync(me);

        Assert.Equal(AssessmentError.NotFound, (await _svc.SetScheduleAsync(me, quiz, [new(a, null, null, null), new(foreign, null, null, null)])).Error);
        Assert.Equal(AssessmentError.NotFound, (await _svc.SetScheduleAsync(me, quiz, [new(a, null, null, null), new(999_999, null, null, null)])).Error);

        Assert.Equal(0, Rows(quiz));
        Assert.Empty(_bed.Audits("AssessmentScheduled"));
    }

    [Fact]
    public async Task Another_teachers_assessment_is_not_found_for_reading_or_scheduling()
    {
        var (_, me, _, _, a, _) = await ClassesAsync();
        var theirs = await DraftAsync(_bed.Teacher());

        Assert.Null(await _svc.GetScheduleAsync(me, theirs));
        Assert.Null(await _svc.GetScheduleAsync(me, 999_999));
        Assert.Equal(AssessmentError.NotFound, (await _svc.SetScheduleAsync(me, theirs, [new(a, null, null, null)])).Error);
        Assert.Equal(0, Rows(theirs));
    }

    [Fact]
    public async Task The_window_must_open_before_it_closes_and_either_end_may_be_left_open()
    {
        var (_, me, _, _, a, b) = await ClassesAsync();
        var quiz = await DraftAsync(me);

        var same = await _svc.SetScheduleAsync(me, quiz, [new(a, null, null, null), new(b, At(10, 13), At(10, 13), null)]);
        var reversed = await _svc.SetScheduleAsync(me, quiz, [new(b, At(10, 13), At(10, 12), null)]);

        var problem = Assert.Single(same.Problems);
        Assert.Equal((AssessmentField.Window, (long?)b), (problem.Field, problem.SectionId));
        Assert.Equal("The closing time must be after the opening time.", problem.Message);
        Assert.Equal(AssessmentField.Window, Assert.Single(reversed.Problems).Field);
        Assert.Equal(0, Rows(quiz));

        Assert.True((await _svc.SetScheduleAsync(me, quiz, [new(a, At(10, 13), null, null), new(b, null, At(10, 13), null)])).Succeeded);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(-5, false)]
    [InlineData(1, true)]
    [InlineData(1440, true)]
    [InlineData(1441, false)]
    public async Task The_time_limit_is_from_one_minute_to_one_day(int minutes, bool accepted)
    {
        var (_, me, _, _, a, _) = await ClassesAsync();
        var quiz = await DraftAsync(me);

        var result = await _svc.SetScheduleAsync(me, quiz, [new(a, null, null, minutes)]);

        Assert.Equal(accepted, result.Succeeded);
        if (!accepted)
        {
            var problem = Assert.Single(result.Problems);
            Assert.Equal((AssessmentField.TimeLimit, (long?)a), (problem.Field, problem.SectionId));
            Assert.Equal("Set a time limit from 1 to 1,440 minutes, or leave it untimed.", problem.Message);
            Assert.Equal(0, Rows(quiz));
        }
    }

    [Fact]
    public async Task Each_class_is_given_the_assessment_once()
    {
        var (_, me, _, _, a, _) = await ClassesAsync();
        var quiz = await DraftAsync(me);

        var result = await _svc.SetScheduleAsync(me, quiz, [new(a, null, null, null), new(a, At(10, 13), null, 30)]);

        var problem = Assert.Single(result.Problems);
        Assert.Equal((AssessmentField.Schedule, (long?)a), (problem.Field, problem.SectionId));
        Assert.Equal("A class is listed twice; give each class the assessment once.", problem.Message);
        Assert.Equal(0, Rows(quiz));
    }

    [Fact]
    public async Task A_class_in_an_archived_term_can_be_kept_as_it_is_but_not_added_or_changed()
    {
        var (admin, me, term, _, a, b) = await ClassesAsync();
        var quiz = await DraftAsync(me);
        Assert.True((await _svc.SetScheduleAsync(me, quiz, [new(a, At(9, 8), At(9, 10), 60)])).Succeeded);
        Assert.True((await _bed.Service.SetTermStatusAsync(admin, term, TermStatus.Archived)).Succeeded);

        // Kept unchanged: fine (the teacher is saving something else).
        Assert.True((await _svc.SetScheduleAsync(me, quiz, [new(a, At(9, 8), At(9, 10), 60)])).Succeeded);
        // Changed, or newly added: refused beside that class.
        var changed = await _svc.SetScheduleAsync(me, quiz, [new(a, At(9, 8), At(9, 11), 60)]);
        var added = await _svc.SetScheduleAsync(me, quiz, [new(a, At(9, 8), At(9, 10), 60), new(b, null, null, null)]);

        var problem = Assert.Single(changed.Problems);
        Assert.Equal((AssessmentField.Schedule, (long?)a), (problem.Field, problem.SectionId));
        Assert.Equal("This class's term is archived, so its schedule can't change.", problem.Message);
        Assert.Equal((long?)b, Assert.Single(added.Problems).SectionId);
        Assert.Equal(At(9, 10), Assert.Single((await _svc.GetScheduleAsync(me, quiz))!).ClosesUtc);
        Assert.Equal(1, Rows(quiz));
    }

    [Fact]
    public async Task A_published_assessment_can_still_be_rescheduled_but_a_closed_one_cannot()
    {
        var (_, me, _, _, a, _) = await ClassesAsync();
        var quiz = await DraftAsync(me);
        SetStatus(quiz, AssessmentStatus.Published);

        Assert.True((await _svc.SetScheduleAsync(me, quiz, [new(a, null, At(10, 15), null)])).Succeeded);

        SetStatus(quiz, AssessmentStatus.Closed);
        Assert.Equal(AssessmentError.Closed, (await _svc.SetScheduleAsync(me, quiz, [new(a, null, At(12, 15), null)])).Error);
        Assert.Equal(At(10, 15), Assert.Single((await _svc.GetScheduleAsync(me, quiz))!).ClosesUtc);
    }

    [Fact]
    public async Task Scheduling_moves_the_drafts_last_edited_time()
    {
        var (_, me, _, _, a, _) = await ClassesAsync();
        var quiz = await DraftAsync(me);
        _bed.Clock.Advance(TimeSpan.FromMinutes(5));

        Assert.True((await _svc.SetScheduleAsync(me, quiz, [new(a, null, null, null)])).Succeeded);

        Assert.Equal(T0.UtcDateTime.AddMinutes(5), (await _svc.GetAsync(me, quiz))!.UpdatedUtc);
    }

    [Fact]
    public async Task A_section_an_assessment_is_scheduled_to_cannot_be_deleted_and_says_so_instead_of_crashing()
    {
        var (admin, me, _, _, a, _) = await ClassesAsync();
        var quiz = await DraftAsync(me);
        Assert.True((await _svc.SetScheduleAsync(me, quiz, [new(a, null, null, null)])).Succeeded);

        var deleted = await _bed.Service.DeleteSectionAsync(admin, a);

        Assert.Equal(AcademicError.NotEmpty, deleted.Error);
        Assert.Equal(1, Rows(quiz));
    }
}
