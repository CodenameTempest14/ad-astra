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
    public async Task A_class_the_teacher_no_longer_teaches_can_be_kept_as_it_is_but_not_changed()
    {
        // s86 code review #3: the administrator moved one of the given classes to another teacher. The row is still the assessment's
        // (GetScheduleAsync lists it), so the editor sends it back with every save; that used to answer NotFound for the whole save.
        var (admin, me, _, _, a, b) = await ClassesAsync();
        var quiz = await DraftAsync(me);
        Assert.True((await _svc.SetScheduleAsync(me, quiz, [new(a, At(9, 8), At(9, 10), 60), new(b, null, null, null)])).Succeeded);
        Assert.True((await _bed.Service.RemoveTeacherAsync(admin, a, me.UserId)).Succeeded);
        Assert.True((await _bed.Service.AssignTeacherAsync(admin, a, _bed.Teacher().UserId)).Succeeded);

        // Kept unchanged while the teacher changes their own class: saved.
        var kept = await _svc.SetScheduleAsync(me, quiz, [new(a, At(9, 8), At(9, 10), 60), new(b, null, At(12, 17), null)]);
        // Changed: refused beside that class, nothing saved.
        var changed = await _svc.SetScheduleAsync(me, quiz, [new(a, At(9, 8), At(9, 11), 60), new(b, null, At(12, 17), null)]);

        Assert.True(kept.Succeeded, kept.Error?.ToString());
        Assert.Equal(AssessmentError.Invalid, changed.Error);
        var problem = Assert.Single(changed.Problems);
        Assert.Equal((AssessmentField.Schedule, (long?)a), (problem.Field, problem.SectionId));
        Assert.Equal("You no longer teach this class, so its schedule can't change.", problem.Message);
        var schedule = (await _svc.GetScheduleAsync(me, quiz))!;
        Assert.Equal(At(9, 10), schedule.Single(s => s.SectionId == a).ClosesUtc);
        Assert.Equal(At(12, 17), schedule.Single(s => s.SectionId == b).ClosesUtc);
        // Taking it off the assessment is still allowed, and once it is gone it can't come back.
        Assert.True((await _svc.SetScheduleAsync(me, quiz, [new(b, null, At(12, 17), null)])).Succeeded);
        Assert.Equal(AssessmentError.NotFound, (await _svc.SetScheduleAsync(me, quiz, [new(a, At(9, 8), At(9, 10), 60)])).Error);
    }

    [Fact]
    public async Task A_locked_class_sent_back_as_the_editor_shows_it_to_the_minute_is_kept_with_its_exact_stored_time()
    {
        // s86 code review #4: the date-time field shows minutes only, so a stored time with seconds came back without them and the
        // exact comparison called the archived class "changed": every schedule save was refused. Kept rows keep the stored value.
        var (admin, me, term, _, a, _) = await ClassesAsync();
        var quiz = await DraftAsync(me);
        var opens = new DateTime(2026, 12, 9, 8, 0, 30, DateTimeKind.Utc).AddTicks(1234);
        using (var db = _bed.Factory.Create())
        {
            db.AssessmentSections.Add(new AssessmentSection { AssessmentId = quiz, SectionId = a, OpensUtc = opens, ClosesUtc = At(9, 10) });
            db.SaveChanges();
        }
        Assert.True((await _bed.Service.SetTermStatusAsync(admin, term, TermStatus.Archived)).Succeeded);

        var kept = await _svc.SetScheduleAsync(me, quiz, [new(a, At(9, 8), At(9, 10), null)]);
        var changed = await _svc.SetScheduleAsync(me, quiz, [new(a, At(9, 8).AddMinutes(1), At(9, 10), null)]);

        Assert.True(kept.Succeeded, kept.Error?.ToString());
        Assert.Equal(AssessmentError.Invalid, changed.Error);
        Assert.Equal(opens, Assert.Single((await _svc.GetScheduleAsync(me, quiz))!).OpensUtc);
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
