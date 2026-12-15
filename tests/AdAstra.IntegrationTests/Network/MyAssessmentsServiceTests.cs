using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Application.Execution;
using AdAstra.Application.Network;
using AdAstra.Domain;
using AdAstra.IntegrationTests.Academic;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static AdAstra.IntegrationTests.Academic.AcademicTestBed;

namespace AdAstra.IntegrationTests.Network;

/// <summary>
/// P6 plan step 5 (s94): "my assessments", the list a student sees on a lab PC (P06-08), on a real SQLite file.
/// Rules under test:
/// <list type="bullet">
/// <item>Only Published assessments given to a class of an Active term the student is enrolled in. Drafts, Closed
/// assessments, other classes' assessments and archived-term classes stay out.</item>
/// <item>The window is the student's own: <see cref="AccommodationRules.Effective"/> with THEIR accommodation only.</item>
/// <item>Upcoming ones are listed; one whose (own) closing time has passed is not (closing time itself = ended).</item>
/// <item>Two classes given the same assessment make one line: the window that closes last, then opens first, then the
/// longer limit.</item>
/// <item>Order: open now (soonest closing first, none last), then upcoming (soonest opening first), then title.</item>
/// <item>Students only (<see cref="Permission.TakeAssessments"/>); a listing writes no audit row.</item>
/// </list>
/// Windows and accommodations are written straight into their tables: the rules of who may set them are P05's and
/// tested there. Placeholder names only: no real student data.
/// </summary>
[Trait("Category", "Integration")]
public sealed class MyAssessmentsServiceTests : IDisposable
{
    private readonly AcademicTestBed _bed = new();
    private readonly QuestionService _questions;
    private readonly TestCaseService _tests;
    private readonly AssessmentService _assessments;
    private readonly MyAssessmentsService _svc;
    private readonly Actor _admin;
    private readonly Actor _teacher;
    private readonly Actor _student;
    private readonly (long Year, long Term, long Subject, long Section) _ids;

    public MyAssessmentsServiceTests()
    {
        var guard = new Guard(_bed.Factory, _bed.Clock);
        _questions = new QuestionService(_bed.Factory, guard, _bed.Clock);
        _tests = new TestCaseService(_bed.Factory, guard, _bed.Clock);
        _assessments = new AssessmentService(_bed.Factory, guard, _bed.Clock);
        _svc = new MyAssessmentsService(_bed.Factory, guard, _bed.Clock);
        _admin = _bed.Admin();
        _teacher = _bed.Teacher();
        _student = _bed.Student();
        _ids = _bed.BuildBasicAsync(_admin).GetAwaiter().GetResult();
        Assert.True(_bed.Service.AssignTeacherAsync(_admin, _ids.Section, _teacher.UserId).GetAwaiter().GetResult().Succeeded);
        Enrol(_ids.Section, _student);
    }

    public void Dispose() => _bed.Dispose();

    private static DateTime Now => T0.UtcDateTime;

    // ---- helpers -----------------------------------------------------------------------------------

    private void Enrol(long section, Actor student) =>
        Assert.True(_bed.Service.EnrolAsync(_admin, section, student.UserId).GetAwaiter().GetResult().Succeeded);

    private async Task<long> DraftAsync(string title, AssessmentMode mode = AssessmentMode.Assignment) =>
        (await _assessments.CreateAsync(_teacher, new(title, "", mode, null, 0m, FeedbackRelease.Immediately))).Id!.Value;

    private async Task<long> PublishedAsync(string title, AssessmentMode mode = AssessmentMode.Assignment)
    {
        var question = (await _questions.CreateAsync(_teacher, new(title + " q", "Print 1.", "", "python", QuestionDifficulty.Easy, "", false, ScoringMode.PartialCredit, "print(1)"))).Id!.Value;
        Assert.True((await _tests.AddAsync(_teacher, question, new("", "1", false, ComparisonKind.Exact, 0, 0, 1m))).Succeeded);
        using (var db = _bed.Factory.Create())
        {
            db.Questions.Single(q => q.Id == question).IsReady = true;
            db.SaveChanges();
        }
        var id = await DraftAsync(title, mode);
        Assert.True((await _assessments.AddQuestionAsync(_teacher, id, question, 1m)).Succeeded);
        var published = await _assessments.PublishAsync(_teacher, id);
        Assert.True(published.Succeeded, published.Error?.ToString());
        return id;
    }

    private void Window(long assessment, long section, DateTime? opens = null, DateTime? closes = null, int? limit = null)
    {
        using var db = _bed.Factory.Create();
        db.AssessmentSections.Add(new AssessmentSection
        {
            AssessmentId = assessment, SectionId = section, OpensUtc = opens, ClosesUtc = closes, TimeLimitMinutes = limit,
        });
        db.SaveChanges();
    }

    private void Accommodate(long assessment, Actor student, int extra = 0, DateTime? opens = null, DateTime? closes = null)
    {
        using var db = _bed.Factory.Create();
        db.Accommodations.Add(new Accommodation
        {
            AssessmentId = assessment, StudentUserId = student.UserId, ExtraMinutes = extra, OpensUtc = opens, ClosesUtc = closes,
        });
        db.SaveChanges();
    }

    private void SetStatus(long assessment, AssessmentStatus status)
    {
        using var db = _bed.Factory.Create();
        db.Assessments.Single(a => a.Id == assessment).Status = status;
        db.SaveChanges();
    }

    private async Task<long> OtherSectionAsync(string name)
    {
        var section = await _bed.Service.CreateSectionAsync(_admin, _ids.Term, _ids.Subject, name);
        Assert.True(section.Succeeded, section.Error?.ToString());
        Assert.True((await _bed.Service.AssignTeacherAsync(_admin, section.Id!.Value, _teacher.UserId)).Succeeded);
        return section.Id!.Value;
    }

    private async Task<IReadOnlyList<StudentAssessmentSummary>> MineAsync(Actor? who = null) =>
        (await _svc.ListAsync(who ?? _student)).Assessments;

    private static List<string> Titles(IEnumerable<StudentAssessmentSummary> list) => list.Select(a => a.Title).ToList();

    // ---- acceptance --------------------------------------------------------------------------------

    [Fact]
    public async Task A_student_sees_the_published_assessment_given_to_their_class_with_its_window()
    {
        var exam = await PublishedAsync("Loops lab", AssessmentMode.Exam);
        Window(exam, _ids.Section, Now.AddHours(-1), Now.AddHours(2), 45);

        var line = Assert.Single(await MineAsync());

        Assert.Equal(new StudentAssessmentSummary(exam, "Loops lab", AssessmentMode.Exam, Now.AddHours(-1), Now.AddHours(2), 45), line);
    }

    // ---- what is listed ----------------------------------------------------------------------------

    [Fact]
    public async Task A_draft_given_to_the_class_is_not_listed()
    {
        var draft = await DraftAsync("Draft lab");
        Window(draft, _ids.Section);
        var shown = await PublishedAsync("Shown lab");
        Window(shown, _ids.Section);

        Assert.Equal(["Shown lab"], Titles(await MineAsync()));
    }

    [Fact]
    public async Task A_closed_assessment_is_not_listed_even_inside_its_window()
    {
        var closed = await PublishedAsync("Closed lab");
        Window(closed, _ids.Section, null, Now.AddDays(1));
        SetStatus(closed, AssessmentStatus.Closed);
        var shown = await PublishedAsync("Shown lab");
        Window(shown, _ids.Section, null, Now.AddDays(1));

        Assert.Equal(["Shown lab"], Titles(await MineAsync()));
    }

    [Fact]
    public async Task An_assessment_given_only_to_another_class_is_not_listed()
    {
        var other = await OtherSectionAsync("BSCS 1-B");
        var theirs = await PublishedAsync("Their lab");
        Window(theirs, other);
        var mine = await PublishedAsync("My lab");
        Window(mine, _ids.Section);

        Assert.Equal(["My lab"], Titles(await MineAsync()));
    }

    [Fact]
    public async Task A_published_assessment_given_to_no_class_is_not_listed()
    {
        await PublishedAsync("Nobody's lab");
        var mine = await PublishedAsync("My lab");
        Window(mine, _ids.Section);

        Assert.Equal(["My lab"], Titles(await MineAsync()));
    }

    [Fact]
    public async Task A_class_the_student_left_no_longer_lists_its_assessments()
    {
        var lab = await PublishedAsync("Loops lab");
        Window(lab, _ids.Section);
        Assert.Single(await MineAsync());

        Assert.True((await _bed.Service.UnenrolAsync(_admin, _ids.Section, _student.UserId)).Succeeded);

        Assert.Empty(await MineAsync());
    }

    [Fact]
    public async Task A_class_of_an_archived_term_lists_nothing_but_an_active_one_does()
    {
        var nextTerm = (await _bed.Service.CreateTermAsync(_admin, _ids.Year, "2nd Semester", D(2027, 1, 5), D(2027, 5, 20))).Id!.Value;
        var later = (await _bed.Service.CreateSectionAsync(_admin, nextTerm, _ids.Subject, "BSCS 1-A")).Id!.Value;
        Enrol(later, _student);
        var old = await PublishedAsync("Old lab");
        Window(old, _ids.Section);
        var current = await PublishedAsync("Current lab");
        Window(current, later);

        Assert.True((await _bed.Service.SetTermStatusAsync(_admin, _ids.Term, TermStatus.Archived)).Succeeded);

        Assert.Equal(["Current lab"], Titles(await MineAsync()));
    }

    [Fact]
    public async Task Another_students_class_does_not_leak_into_the_list()
    {
        var other = await OtherSectionAsync("BSCS 1-B");
        var classmate = _bed.Student();
        Enrol(other, classmate);
        var theirs = await PublishedAsync("Their lab");
        Window(theirs, other);

        Assert.Empty(await MineAsync());
        Assert.Equal(["Their lab"], Titles(await MineAsync(classmate)));
    }

    // ---- the window --------------------------------------------------------------------------------

    [Fact]
    public async Task An_upcoming_assessment_is_listed_with_its_opening_time()
    {
        var lab = await PublishedAsync("Later lab");
        Window(lab, _ids.Section, Now.AddDays(2), Now.AddDays(3));

        var line = Assert.Single(await MineAsync());
        Assert.Equal(Now.AddDays(2), line.OpensUtc);
    }

    [Fact]
    public async Task An_assessment_whose_window_ended_is_not_listed_and_its_closing_moment_counts_as_ended()
    {
        var ended = await PublishedAsync("Ended lab");
        Window(ended, _ids.Section, null, Now.AddMinutes(-1));
        var atClose = await PublishedAsync("Closing now lab");
        Window(atClose, _ids.Section, null, Now);
        var stillOpen = await PublishedAsync("Open lab");
        Window(stillOpen, _ids.Section, null, Now.AddMinutes(1));

        Assert.Equal(["Open lab"], Titles(await MineAsync()));
    }

    [Fact]
    public async Task Extra_minutes_lengthen_the_students_limit_and_move_their_closing_time()
    {
        var lab = await PublishedAsync("Loops lab");
        Window(lab, _ids.Section, Now.AddHours(-1), Now.AddHours(1), 60);
        Accommodate(lab, _student, extra: 30);

        var line = Assert.Single(await MineAsync());

        Assert.Equal(Now.AddHours(1).AddMinutes(30), line.ClosesUtc);
        Assert.Equal(90, line.TimeLimitMinutes);
    }

    [Fact]
    public async Task Extra_minutes_keep_an_assessment_listed_after_the_class_window_ended()
    {
        var lab = await PublishedAsync("Loops lab");
        Window(lab, _ids.Section, Now.AddHours(-2), Now.AddMinutes(-10));
        Accommodate(lab, _student, extra: 30);

        var line = Assert.Single(await MineAsync());
        Assert.Equal(Now.AddMinutes(20), line.ClosesUtc);
    }

    [Fact]
    public async Task An_own_window_replaces_the_class_window_both_ways()
    {
        var earlier = await PublishedAsync("Own end passed");
        Window(earlier, _ids.Section, null, Now.AddDays(1));
        Accommodate(earlier, _student, closes: Now.AddMinutes(-5));          // the class is open, the student's own window ended
        var later = await PublishedAsync("Own window later");
        Window(later, _ids.Section, Now.AddDays(-2), Now.AddDays(-1));         // the class window ended
        Accommodate(later, _student, opens: Now.AddDays(1), closes: Now.AddDays(2));

        var line = Assert.Single(await MineAsync());

        Assert.Equal("Own window later", line.Title);
        Assert.Equal(Now.AddDays(1), line.OpensUtc);
        Assert.Equal(Now.AddDays(2), line.ClosesUtc);
    }

    [Fact]
    public async Task Another_students_accommodation_is_not_applied()
    {
        var classmate = _bed.Student();
        Enrol(_ids.Section, classmate);
        var lab = await PublishedAsync("Loops lab");
        Window(lab, _ids.Section, null, Now.AddHours(1), 60);
        Accommodate(lab, classmate, extra: 30);

        var line = Assert.Single(await MineAsync());

        Assert.Equal(Now.AddHours(1), line.ClosesUtc);
        Assert.Equal(60, line.TimeLimitMinutes);
    }

    [Fact]
    public async Task An_accommodation_on_another_assessment_is_not_applied()
    {
        var lab = await PublishedAsync("Loops lab");
        Window(lab, _ids.Section, null, Now.AddHours(1), 60);
        var other = await PublishedAsync("Arrays lab");
        Window(other, _ids.Section, null, Now.AddHours(2), 60);
        Accommodate(other, _student, extra: 30);

        var line = (await MineAsync()).Single(a => a.Title == "Loops lab");

        Assert.Equal(Now.AddHours(1), line.ClosesUtc);
        Assert.Equal(60, line.TimeLimitMinutes);
    }

    // ---- two classes, one assessment ---------------------------------------------------------------

    [Fact]
    public async Task Two_classes_given_the_same_assessment_make_one_line_with_the_window_that_closes_last()
    {
        var other = await OtherSectionAsync("BSCS 1-B");
        Enrol(other, _student);
        var lab = await PublishedAsync("Loops lab");
        Window(lab, _ids.Section, Now.AddHours(-1), Now.AddHours(1), 30);
        Window(lab, other, Now.AddHours(-2), Now.AddHours(3), 20);

        var line = Assert.Single(await MineAsync());

        Assert.Equal(new StudentAssessmentSummary(lab, "Loops lab", AssessmentMode.Assignment, Now.AddHours(-2), Now.AddHours(3), 20), line);
    }

    [Fact]
    public async Task Of_two_class_windows_one_that_never_closes_counts_as_closing_last()
    {
        var other = await OtherSectionAsync("BSCS 1-B");
        Enrol(other, _student);
        var lab = await PublishedAsync("Loops lab");
        Window(lab, _ids.Section, null, Now.AddDays(5));
        Window(lab, other, Now.AddHours(-1), null);

        var line = Assert.Single(await MineAsync());
        Assert.Null(line.ClosesUtc);
        Assert.Equal(Now.AddHours(-1), line.OpensUtc);
    }

    [Fact]
    public async Task Of_two_class_windows_that_close_together_the_one_that_opens_first_then_the_longer_limit_wins()
    {
        var b = await OtherSectionAsync("BSCS 1-B");
        var c = await OtherSectionAsync("BSCS 1-C");
        Enrol(b, _student);
        Enrol(c, _student);
        var opensFirst = await PublishedAsync("Opens first lab");
        Window(opensFirst, _ids.Section, Now.AddHours(-1), Now.AddHours(2));
        Window(opensFirst, b, Now.AddHours(-3), Now.AddHours(2));
        var longer = await PublishedAsync("Longer lab");
        Window(longer, _ids.Section, Now.AddHours(-1), Now.AddHours(2), 30);
        Window(longer, c, Now.AddHours(-1), Now.AddHours(2), 50);

        var lines = await MineAsync();

        Assert.Equal(Now.AddHours(-3), lines.Single(a => a.AssessmentId == opensFirst).OpensUtc);
        Assert.Equal(50, lines.Single(a => a.AssessmentId == longer).TimeLimitMinutes);
    }

    [Fact]
    public async Task An_ended_window_of_one_class_does_not_hide_an_open_window_of_another()
    {
        var other = await OtherSectionAsync("BSCS 1-B");
        Enrol(other, _student);
        var lab = await PublishedAsync("Loops lab");
        Window(lab, _ids.Section, null, Now.AddHours(-1));
        Window(lab, other, null, Now.AddHours(1));

        Assert.Equal(Now.AddHours(1), Assert.Single(await MineAsync()).ClosesUtc);
    }

    // ---- order -------------------------------------------------------------------------------------

    [Fact]
    public async Task Open_ones_come_first_soonest_closing_first_then_upcoming_soonest_opening_first_then_title()
    {
        async Task Add(string title, DateTime? opens, DateTime? closes)
        {
            var id = await PublishedAsync(title);
            Window(id, _ids.Section, opens, closes);
        }

        await Add("Upcoming later", Now.AddDays(3), null);
        await Add("Open no end", null, null);
        await Add("Upcoming soon", Now.AddDays(1), null);
        await Add("Open closes late", Now.AddHours(-1), Now.AddDays(2));
        await Add("B open closes soon", null, Now.AddHours(1));
        await Add("a open closes soon", Now.AddHours(-5), Now.AddHours(1));
        await Add("Opens right now", Now, Now.AddDays(1));

        Assert.Equal(
            ["a open closes soon", "B open closes soon", "Opens right now", "Open closes late", "Open no end", "Upcoming soon", "Upcoming later"],
            Titles(await MineAsync()));
    }

    // ---- who may ask -------------------------------------------------------------------------------

    [Fact]
    public async Task Nobody_signed_in_is_refused()
    {
        await Assert.ThrowsAsync<NotAuthorizedException>(() => _svc.ListAsync(null));
    }

    [Fact]
    public async Task A_teacher_or_administrator_is_refused()
    {
        var lab = await PublishedAsync("Loops lab");
        Window(lab, _ids.Section);

        await Assert.ThrowsAsync<NotAuthorizedException>(() => _svc.ListAsync(_teacher));
        await Assert.ThrowsAsync<NotAuthorizedException>(() => _svc.ListAsync(_admin));
    }

    [Fact]
    public async Task A_deactivated_student_is_refused()
    {
        var lab = await PublishedAsync("Loops lab");
        Window(lab, _ids.Section);
        using (var db = _bed.Factory.Create())
        {
            db.Users.Single(u => u.Id == _student.UserId).Status = UserStatus.Deactivated;
            db.SaveChanges();
        }

        await Assert.ThrowsAsync<NotAuthorizedException>(() => _svc.ListAsync(_student));
    }

    [Fact]
    public async Task A_listing_writes_no_audit_row_and_a_refusal_writes_one()
    {
        var lab = await PublishedAsync("Loops lab");
        Window(lab, _ids.Section);
        int Rows()
        {
            using var db = _bed.Factory.Create();
            return db.AuditEvents.AsNoTracking().Count(e => e.Action == MyAssessmentsService.Action);
        }

        await MineAsync();
        Assert.Equal(0, Rows());

        await Assert.ThrowsAsync<NotAuthorizedException>(() => _svc.ListAsync(_teacher));
        Assert.Equal(1, Rows());
    }
}
