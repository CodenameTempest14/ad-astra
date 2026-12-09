using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Domain;
using AdAstra.IntegrationTests.Academic;
using Xunit;

namespace AdAstra.IntegrationTests.Assessments;

/// <summary>
/// P05-F08 / F-TCH-10 (s82): a teacher gives single students extra time or an own window on one assessment. The first test is
/// the acceptance test. Rules: only students enrolled in a class the assessment is given to may be added or changed (a row for a
/// student who later left is kept as it is and shown as no longer in class); each student once; extra minutes 0..1440; an own
/// window opens before it closes; a row must give something (extra time or a window end); the whole list is replaced in one
/// transaction with one audit row that names no student; a draft or a published assessment may change, a closed one can't.
/// </summary>
[Trait("Category", "Integration")]
public sealed class AssessmentAccommodationTests : IDisposable
{
    private readonly AcademicTestBed _bed = new();
    private readonly AssessmentService _svc;

    public AssessmentAccommodationTests()
    {
        var guard = new Guard(_bed.Factory, _bed.Clock);
        _svc = new AssessmentService(_bed.Factory, guard, _bed.Clock);
    }

    public void Dispose() => _bed.Dispose();

    private static DateTime At(int day, int hour) => new(2026, 12, day, hour, 0, 0, DateTimeKind.Utc);

    private int Rows(long assessment) => _bed.Count(db => db.Accommodations.Where(a => a.AssessmentId == assessment));

    private void SetStatus(long assessment, AssessmentStatus status)
    {
        using var db = _bed.Factory.Create();
        db.Assessments.Single(a => a.Id == assessment).Status = status;
        db.SaveChanges();
    }

    private sealed record Setup(Actor Admin, Actor Teacher, long A, long B, long Quiz, long Ana, long Ben, long Cid);

    /// <summary>
    /// A teacher with classes A and B; Quiz 1 given to A only. Ana and Ben are in A; Cid is only in B (not given the quiz).
    /// </summary>
    private async Task<Setup> SetupAsync()
    {
        var admin = _bed.Admin();
        var teacher = _bed.Teacher();
        var ids = await _bed.BuildBasicAsync(admin);
        var b = (await _bed.Service.CreateSectionAsync(admin, ids.Term, ids.Subject, "BSCS 1-B")).Id!.Value;
        Assert.True((await _bed.Service.AssignTeacherAsync(admin, ids.Section, teacher.UserId)).Succeeded);
        Assert.True((await _bed.Service.AssignTeacherAsync(admin, b, teacher.UserId)).Succeeded);

        var ben = _bed.AddUser("s-ben", UserStatus.Active, Role.Student);   // added first: the list must still sort by name
        var ana = _bed.AddUser("s-ana", UserStatus.Active, Role.Student);
        var cid = _bed.AddUser("s-cid", UserStatus.Active, Role.Student);
        Assert.True((await _bed.Service.EnrolAsync(admin, ids.Section, ana)).Succeeded);
        Assert.True((await _bed.Service.EnrolAsync(admin, ids.Section, ben)).Succeeded);
        Assert.True((await _bed.Service.EnrolAsync(admin, b, cid)).Succeeded);

        var quiz = (await _svc.CreateAsync(teacher, new("Quiz 1", "", AssessmentMode.Exam, null, 0m, FeedbackRelease.Immediately))).Id!.Value;
        Assert.True((await _svc.SetScheduleAsync(teacher, quiz, [new(ids.Section, At(10, 13), At(10, 15), 90)])).Succeeded);
        return new(admin, teacher, ids.Section, b, quiz, ana, ben, cid);
    }

    [Fact]
    public async Task A_teacher_gives_one_student_extra_time_and_another_an_own_window_and_reads_them_back()
    {
        var s = await SetupAsync();

        var set = await _svc.SetAccommodationsAsync(s.Teacher, s.Quiz,
        [
            new(s.Ben, 0, At(11, 13), At(11, 15)),
            new(s.Ana, 30, null, null),
        ]);

        Assert.True(set.Succeeded, set.Error?.ToString());
        var view = await _svc.GetAccommodationsAsync(s.Teacher, s.Quiz);
        Assert.NotNull(view);
        Assert.Collection(view.Accommodations,                                                // by display name
            r => Assert.Equal((s.Ana, "s-ana", "Sample s-ana", 30, (DateTime?)null, (DateTime?)null, true),
                (r.StudentUserId, r.Username, r.DisplayName, r.ExtraMinutes, r.OpensUtc, r.ClosesUtc, r.InClass)),
            r => Assert.Equal((s.Ben, 0, At(11, 13), At(11, 15), true), (r.StudentUserId, r.ExtraMinutes, r.OpensUtc, r.ClosesUtc, r.InClass)));
        Assert.Equal([s.Ana, s.Ben], view.Students.Select(x => x.StudentUserId));     // Cid is not in a class given the quiz
        var audit = Assert.Single(_bed.Audits("AssessmentAccommodationsSet"));
        Assert.Equal(s.Quiz.ToString(System.Globalization.CultureInfo.InvariantCulture), audit.TargetId);
        Assert.Equal("Quiz 1 (2 students)", audit.Details);                              // no student named in the audit

        // Saving again replaces the list: Ben is taken off, Ana gets more time.
        Assert.True((await _svc.SetAccommodationsAsync(s.Teacher, s.Quiz, [new(s.Ana, 45, null, null)])).Succeeded);
        var after = Assert.Single((await _svc.GetAccommodationsAsync(s.Teacher, s.Quiz))!.Accommodations);
        Assert.Equal((s.Ana, 45), (after.StudentUserId, after.ExtraMinutes));
        Assert.Equal(1, Rows(s.Quiz));
        Assert.Equal("Quiz 1 (1 student)", _bed.Audits("AssessmentAccommodationsSet").Last().Details);
    }

    [Fact]
    public async Task An_empty_list_removes_every_accommodation()
    {
        var s = await SetupAsync();
        Assert.True((await _svc.SetAccommodationsAsync(s.Teacher, s.Quiz, [new(s.Ana, 30, null, null)])).Succeeded);

        Assert.True((await _svc.SetAccommodationsAsync(s.Teacher, s.Quiz, [])).Succeeded);

        Assert.Empty((await _svc.GetAccommodationsAsync(s.Teacher, s.Quiz))!.Accommodations);
        Assert.Equal(0, Rows(s.Quiz));
    }

    [Fact]
    public async Task A_student_outside_the_classes_given_the_assessment_is_refused_beside_that_student_and_nothing_is_saved()
    {
        var s = await SetupAsync();

        var other = await _svc.SetAccommodationsAsync(s.Teacher, s.Quiz, [new(s.Ana, 30, null, null), new(s.Cid, 30, null, null)]);
        var missing = await _svc.SetAccommodationsAsync(s.Teacher, s.Quiz, [new(999_999, 30, null, null)]);

        var problem = Assert.Single(other.Problems);
        Assert.Equal((AssessmentField.Accommodation, (long?)s.Cid), (problem.Field, problem.StudentUserId));
        Assert.Equal("This student isn't in a class the assessment is given to.", problem.Message);
        Assert.Equal((long?)999_999, Assert.Single(missing.Problems).StudentUserId);
        Assert.Equal(0, Rows(s.Quiz));
        Assert.Empty(_bed.Audits("AssessmentAccommodationsSet"));
    }

    [Fact]
    public async Task A_student_who_left_the_class_keeps_their_row_as_it_is_but_it_cannot_be_changed()
    {
        var s = await SetupAsync();
        Assert.True((await _svc.SetAccommodationsAsync(s.Teacher, s.Quiz, [new(s.Ana, 30, null, null)])).Succeeded);
        Assert.True((await _bed.Service.UnenrolAsync(s.Admin, s.A, s.Ana)).Succeeded);

        var row = Assert.Single((await _svc.GetAccommodationsAsync(s.Teacher, s.Quiz))!.Accommodations);
        Assert.False(row.InClass);
        Assert.DoesNotContain(s.Ana, (await _svc.GetAccommodationsAsync(s.Teacher, s.Quiz))!.Students.Select(x => x.StudentUserId));
        // Kept unchanged while Ben is added: fine.
        Assert.True((await _svc.SetAccommodationsAsync(s.Teacher, s.Quiz, [new(s.Ana, 30, null, null), new(s.Ben, 10, null, null)])).Succeeded);
        // Changed: refused beside Ana.
        var changed = await _svc.SetAccommodationsAsync(s.Teacher, s.Quiz, [new(s.Ana, 60, null, null), new(s.Ben, 10, null, null)]);

        var problem = Assert.Single(changed.Problems);
        Assert.Equal((AssessmentField.Accommodation, (long?)s.Ana), (problem.Field, problem.StudentUserId));
        Assert.Equal(30, (await _svc.GetAccommodationsAsync(s.Teacher, s.Quiz))!.Accommodations.Single(r => r.StudentUserId == s.Ana).ExtraMinutes);
    }

    [Fact]
    public async Task A_leavers_row_sent_back_as_the_editor_shows_it_to_the_minute_is_kept_with_its_exact_stored_time()
    {
        // s86 code review #4, same cause in the accommodations: the editor shows minutes only, so a stored own closing time with
        // seconds came back without them and the leaver's row counted as "changed". Kept rows keep the stored value.
        var s = await SetupAsync();
        var closes = new DateTime(2026, 12, 10, 16, 0, 45, DateTimeKind.Utc);
        using (var db = _bed.Factory.Create())
        {
            db.Accommodations.Add(new Accommodation { AssessmentId = s.Quiz, StudentUserId = s.Ana, ExtraMinutes = 0, ClosesUtc = closes });
            db.SaveChanges();
        }
        Assert.True((await _bed.Service.UnenrolAsync(s.Admin, s.A, s.Ana)).Succeeded);

        var kept = await _svc.SetAccommodationsAsync(s.Teacher, s.Quiz, [new(s.Ana, 0, null, At(10, 16)), new(s.Ben, 10, null, null)]);

        Assert.True(kept.Succeeded, kept.Error?.ToString());
        Assert.Equal(closes, (await _svc.GetAccommodationsAsync(s.Teacher, s.Quiz))!.Accommodations.Single(r => r.StudentUserId == s.Ana).ClosesUtc);
    }

    [Fact]
    public async Task A_student_in_a_class_added_to_the_schedule_later_can_then_be_given_an_accommodation()
    {
        var s = await SetupAsync();
        Assert.False((await _svc.SetAccommodationsAsync(s.Teacher, s.Quiz, [new(s.Cid, 30, null, null)])).Succeeded);

        Assert.True((await _svc.SetScheduleAsync(s.Teacher, s.Quiz, [new(s.A, At(10, 13), At(10, 15), 90), new(s.B, null, null, null)])).Succeeded);

        Assert.True((await _svc.SetAccommodationsAsync(s.Teacher, s.Quiz, [new(s.Cid, 30, null, null)])).Succeeded);
        Assert.Equal([s.Ana, s.Ben, s.Cid], (await _svc.GetAccommodationsAsync(s.Teacher, s.Quiz))!.Students.Select(x => x.StudentUserId));
    }

    [Fact]
    public async Task Another_teachers_assessment_is_not_found_for_reading_or_changing()
    {
        var s = await SetupAsync();
        var theirs = (await _svc.CreateAsync(_bed.Teacher(), new("Theirs", "", AssessmentMode.Exam, null, 0m, FeedbackRelease.Immediately))).Id!.Value;

        Assert.Null(await _svc.GetAccommodationsAsync(s.Teacher, theirs));
        Assert.Null(await _svc.GetAccommodationsAsync(s.Teacher, 999_999));
        Assert.Equal(AssessmentError.NotFound, (await _svc.SetAccommodationsAsync(s.Teacher, theirs, [new(s.Ana, 30, null, null)])).Error);
        Assert.Equal(0, Rows(theirs));
    }

    [Fact]
    public async Task An_own_window_must_open_before_it_closes_and_either_end_may_be_left_to_the_class()
    {
        var s = await SetupAsync();

        var same = await _svc.SetAccommodationsAsync(s.Teacher, s.Quiz, [new(s.Ana, 0, At(11, 13), At(11, 13))]);
        var reversed = await _svc.SetAccommodationsAsync(s.Teacher, s.Quiz, [new(s.Ana, 0, At(11, 13), At(11, 12))]);

        var problem = Assert.Single(same.Problems);
        Assert.Equal((AssessmentField.Window, (long?)s.Ana), (problem.Field, problem.StudentUserId));
        Assert.Equal("The closing time must be after the opening time.", problem.Message);
        Assert.Equal(AssessmentField.Window, Assert.Single(reversed.Problems).Field);
        Assert.Equal(0, Rows(s.Quiz));

        Assert.True((await _svc.SetAccommodationsAsync(s.Teacher, s.Quiz, [new(s.Ana, 0, null, At(11, 15)), new(s.Ben, 0, At(10, 14), null)])).Succeeded);
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(1, true)]
    [InlineData(1440, true)]
    [InlineData(1441, false)]
    public async Task Extra_time_is_from_one_minute_to_one_day(int minutes, bool accepted)
    {
        var s = await SetupAsync();

        var result = await _svc.SetAccommodationsAsync(s.Teacher, s.Quiz, [new(s.Ana, minutes, null, null)]);

        Assert.Equal(accepted, result.Succeeded);
        if (!accepted)
        {
            var problem = Assert.Single(result.Problems);
            Assert.Equal((AssessmentField.ExtraTime, (long?)s.Ana), (problem.Field, problem.StudentUserId));
            Assert.Equal("Give from 1 to 1,440 extra minutes, or none.", problem.Message);
            Assert.Equal(0, Rows(s.Quiz));
        }
    }

    [Fact]
    public async Task A_row_that_gives_nothing_is_refused()
    {
        var s = await SetupAsync();

        var result = await _svc.SetAccommodationsAsync(s.Teacher, s.Quiz, [new(s.Ana, 0, null, null)]);

        var problem = Assert.Single(result.Problems);
        Assert.Equal((AssessmentField.Accommodation, (long?)s.Ana), (problem.Field, problem.StudentUserId));
        Assert.Equal("Give this student extra time or an own opening or closing time, or take them off the list.", problem.Message);
        Assert.Equal(0, Rows(s.Quiz));
    }

    [Fact]
    public async Task Each_student_is_listed_once()
    {
        var s = await SetupAsync();

        var result = await _svc.SetAccommodationsAsync(s.Teacher, s.Quiz, [new(s.Ana, 30, null, null), new(s.Ana, 10, null, null)]);

        var problem = Assert.Single(result.Problems);
        Assert.Equal((AssessmentField.Accommodation, (long?)s.Ana), (problem.Field, problem.StudentUserId));
        Assert.Equal("This student is listed twice; give each student one row.", problem.Message);
        Assert.Equal(0, Rows(s.Quiz));
    }

    [Fact]
    public async Task A_published_assessment_can_still_change_its_accommodations_but_a_closed_one_cannot()
    {
        var s = await SetupAsync();
        SetStatus(s.Quiz, AssessmentStatus.Published);

        Assert.True((await _svc.SetAccommodationsAsync(s.Teacher, s.Quiz, [new(s.Ana, 30, null, null)])).Succeeded);

        SetStatus(s.Quiz, AssessmentStatus.Closed);
        Assert.Equal(AssessmentError.Closed, (await _svc.SetAccommodationsAsync(s.Teacher, s.Quiz, [new(s.Ana, 60, null, null)])).Error);
        Assert.Equal(30, Assert.Single((await _svc.GetAccommodationsAsync(s.Teacher, s.Quiz))!.Accommodations).ExtraMinutes);
    }

    [Fact]
    public async Task Changing_accommodations_moves_the_last_edited_time()
    {
        var s = await SetupAsync();
        _bed.Clock.Advance(TimeSpan.FromMinutes(5));

        Assert.True((await _svc.SetAccommodationsAsync(s.Teacher, s.Quiz, [new(s.Ana, 30, null, null)])).Succeeded);

        Assert.Equal(AcademicTestBed.T0.UtcDateTime.AddMinutes(5), (await _svc.GetAsync(s.Teacher, s.Quiz))!.UpdatedUtc);
    }

    [Fact]
    public async Task A_student_in_two_classes_given_the_assessment_is_offered_once()
    {
        var s = await SetupAsync();
        Assert.True((await _bed.Service.EnrolAsync(s.Admin, s.B, s.Ana)).Succeeded);
        Assert.True((await _svc.SetScheduleAsync(s.Teacher, s.Quiz, [new(s.A, null, null, null), new(s.B, null, null, null)])).Succeeded);

        var students = (await _svc.GetAccommodationsAsync(s.Teacher, s.Quiz))!.Students;

        Assert.Equal([s.Ana, s.Ben, s.Cid], students.Select(x => x.StudentUserId));
    }
}
