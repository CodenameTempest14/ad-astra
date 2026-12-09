using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Application.Dashboard;
using AdAstra.Application.Execution;
using AdAstra.Domain;
using AdAstra.IntegrationTests.Academic;
using Xunit;
using static AdAstra.IntegrationTests.Academic.AcademicTestBed;

namespace AdAstra.IntegrationTests.Dashboard;

/// <summary>
/// P05-F01 / F-TCH-01: the teacher dashboard against a real SQLite file. The first test is the acceptance test: a teacher
/// sees only their own classes (active terms) and their own assessments, with the right counts, and only the windows that
/// are open now or open later. Windows are written straight into <c>AssessmentSections</c>: no service sets them before F07.
/// </summary>
[Trait("Category", "Integration")]
public sealed class TeacherDashboardServiceTests : IDisposable
{
    private readonly AcademicTestBed _bed = new();
    private readonly QuestionService _questions;
    private readonly TestCaseService _tests;
    private readonly AssessmentService _assessments;
    private readonly TeacherDashboardService _svc;

    public TeacherDashboardServiceTests()
    {
        var guard = new Guard(_bed.Factory, _bed.Clock);
        _questions = new QuestionService(_bed.Factory, guard, _bed.Clock);
        _tests = new TestCaseService(_bed.Factory, guard, _bed.Clock);
        _assessments = new AssessmentService(_bed.Factory, guard, _bed.Clock);
        _svc = new TeacherDashboardService(_bed.Factory, guard, _bed.MyClasses, _bed.Clock);
    }

    public void Dispose() => _bed.Dispose();

    private static DateTime Now => T0.UtcDateTime;

    private async Task<long> DraftAsync(Actor owner, string title, AssessmentMode mode = AssessmentMode.Assignment) =>
        (await _assessments.CreateAsync(owner, new(title, "", mode, null, 0m, FeedbackRelease.Immediately))).Id!.Value;

    private async Task<long> PublishedAsync(Actor owner, string title, AssessmentMode mode = AssessmentMode.Assignment)
    {
        var question = (await _questions.CreateAsync(owner, new(title + " q", "Print 1.", "", "python", QuestionDifficulty.Easy, "", false, ScoringMode.PartialCredit, "print(1)"))).Id!.Value;
        Assert.True((await _tests.AddAsync(owner, question, new("", "1", false, ComparisonKind.Exact, 0, 0, 1m))).Succeeded);
        using (var db = _bed.Factory.Create())
        {
            db.Questions.Single(q => q.Id == question).IsReady = true;
            db.SaveChanges();
        }
        var id = await DraftAsync(owner, title, mode);
        Assert.True((await _assessments.AddQuestionAsync(owner, id, question, 1m)).Succeeded);
        var published = await _assessments.PublishAsync(owner, id);
        Assert.True(published.Succeeded, published.Error?.ToString());
        return id;
    }

    private void Window(long assessment, long section, DateTime? opens, DateTime? closes)
    {
        using var db = _bed.Factory.Create();
        db.AssessmentSections.Add(new AssessmentSection { AssessmentId = assessment, SectionId = section, OpensUtc = opens, ClosesUtc = closes });
        db.SaveChanges();
    }

    private async Task EnrolAsync(Actor admin, long section, int students)
    {
        for (var i = 0; i < students; i++)
            Assert.True((await _bed.Service.EnrolAsync(admin, section, _bed.Student().UserId)).Succeeded);
    }

    [Fact]
    public async Task A_window_of_a_class_whose_term_was_archived_is_left_out_like_the_class_itself()
    {
        // s86 code review #2: the classes were filtered to active terms but the windows were not, so a published assessment given to
        // a class with no closing time stayed "Running" on the dashboard for ever after the term was archived.
        var admin = _bed.Admin();
        var me = _bed.Teacher();
        var ids = await _bed.BuildBasicAsync(admin);                                     // CS101 BSCS 1-A, active term
        var nextTerm = (await _bed.Service.CreateTermAsync(admin, ids.Year, "2nd Semester", D(2027, 1, 5), D(2027, 5, 20))).Id!.Value;
        var later = (await _bed.Service.CreateSectionAsync(admin, nextTerm, ids.Subject, "BSCS 1-A")).Id!.Value;
        foreach (var s in new[] { ids.Section, later }) Assert.True((await _bed.Service.AssignTeacherAsync(admin, s, me.UserId)).Succeeded);
        var exam = await PublishedAsync(me, "Loops lab");
        Window(exam, ids.Section, null, null);                                           // open, no end
        Window(exam, later, null, null);                                                 // the same assessment, a class in a term still active

        Assert.True((await _bed.Service.SetTermStatusAsync(admin, ids.Term, TermStatus.Archived)).Succeeded);
        var board = await _svc.GetAsync(me);

        Assert.Equal(later, Assert.Single(board.Classes).Id);
        var window = Assert.Single(board.Windows);
        Assert.Equal(later, window.SectionId);
        Assert.Equal(1, board.PublishedCount);                                              // the assessment itself is still counted
    }

    [Fact]
    public async Task A_teacher_sees_only_their_own_active_classes_and_assessments_with_open_and_upcoming_windows()
    {
        var admin = _bed.Admin();
        var me = _bed.Teacher();
        var other = _bed.Teacher();
        var oldYear = await _bed.Service.CreateSchoolYearAsync(admin, "2025-2026", D(2025, 8, 1), D(2026, 5, 31));
        var oldTerm = (await _bed.Service.CreateTermAsync(admin, oldYear.Id!.Value, "2nd Semester", D(2026, 1, 5), D(2026, 5, 20))).Id!.Value;
        var ids = await _bed.BuildBasicAsync(admin);                                     // CS101 BSCS 1-A, active term
        var mine2 = (await _bed.Service.CreateSectionAsync(admin, ids.Term, ids.Subject, "BSCS 1-B")).Id!.Value;
        var archived = (await _bed.Service.CreateSectionAsync(admin, oldTerm, ids.Subject, "BSCS 1-A")).Id!.Value;
        var theirs = (await _bed.Service.CreateSectionAsync(admin, ids.Term, ids.Subject, "BSCS 1-C")).Id!.Value;
        foreach (var s in new[] { ids.Section, mine2, archived }) Assert.True((await _bed.Service.AssignTeacherAsync(admin, s, me.UserId)).Succeeded);
        Assert.True((await _bed.Service.AssignTeacherAsync(admin, theirs, other.UserId)).Succeeded);
        await EnrolAsync(admin, ids.Section, 3);
        await EnrolAsync(admin, mine2, 1);
        await EnrolAsync(admin, archived, 5);                                             // archived below: not counted
        await EnrolAsync(admin, theirs, 7);                                               // another teacher's: not counted
        Assert.True((await _bed.Service.SetTermStatusAsync(admin, oldTerm, TermStatus.Archived)).Succeeded);   // read-only after this (s52)

        await DraftAsync(me, "Loops draft");
        var running = await PublishedAsync(me, "Loops lab", AssessmentMode.Exam);
        var upcoming = await PublishedAsync(me, "Arrays quiz");
        var ended = await PublishedAsync(me, "Intro exercise");
        Window(running, ids.Section, Now.AddHours(-1), Now.AddHours(1));
        Window(upcoming, mine2, Now.AddDays(2), Now.AddDays(3));
        Window(ended, ids.Section, Now.AddDays(-2), Now.AddHours(-1));
        await DraftAsync(other, "Their draft");
        var foreign = await PublishedAsync(other, "Their exam");
        Window(foreign, ids.Section, Now.AddHours(-1), Now.AddHours(1));                   // on MY section, but not mine

        var dash = await _svc.GetAsync(me);

        Assert.Equal(["CS101 BSCS 1-A", "CS101 BSCS 1-B"], dash.Classes.Select(c => $"{c.SubjectCode} {c.Name}"));
        Assert.Equal(4, dash.StudentCount);
        Assert.Equal((1, 3), (dash.DraftCount, dash.PublishedCount));
        Assert.Equal(
            [("Loops lab", AssessmentMode.Exam, "CS101 BSCS 1-A", WindowState.Running), ("Arrays quiz", AssessmentMode.Assignment, "CS101 BSCS 1-B", WindowState.Upcoming)],
            dash.Windows.Select(w => (w.Title, w.Mode, w.SectionLabel, w.State)));
        Assert.Equal((running, ids.Section, Now.AddHours(-1), Now.AddHours(1)), (dash.Windows[0].AssessmentId, dash.Windows[0].SectionId, dash.Windows[0].OpensUtc, dash.Windows[0].ClosesUtc));
    }

    [Fact]
    public async Task A_window_runs_from_its_opening_moment_up_to_but_not_including_its_closing_moment_and_null_ends_are_open()
    {
        var admin = _bed.Admin();
        var me = _bed.Teacher();
        var ids = await _bed.BuildBasicAsync(admin);
        var openingNow = await PublishedAsync(me, "Opens now");
        var closingNow = await PublishedAsync(me, "Closes now");
        var noEnds = await PublishedAsync(me, "Always open");
        var noOpen = await PublishedAsync(me, "Open until tomorrow");
        var noClose = await PublishedAsync(me, "Opens tomorrow");
        Window(openingNow, ids.Section, Now, Now.AddHours(1));
        Window(closingNow, ids.Section, Now.AddHours(-1), Now);
        Window(noEnds, ids.Section, null, null);
        Window(noOpen, ids.Section, null, Now.AddDays(1));
        Window(noClose, ids.Section, Now.AddDays(1), null);

        var dash = await _svc.GetAsync(me);

        // Running first, soonest closing first (no closing time last); then upcoming, soonest opening first.
        Assert.Equal(
            [("Opens now", WindowState.Running), ("Open until tomorrow", WindowState.Running), ("Always open", WindowState.Running), ("Opens tomorrow", WindowState.Upcoming)],
            dash.Windows.Select(w => (w.Title, w.State)));
    }

    [Fact]
    public async Task Upcoming_windows_come_soonest_first_and_one_assessment_given_to_two_sections_is_listed_once_per_section()
    {
        var admin = _bed.Admin();
        var me = _bed.Teacher();
        var ids = await _bed.BuildBasicAsync(admin);
        var b = (await _bed.Service.CreateSectionAsync(admin, ids.Term, ids.Subject, "BSCS 1-B")).Id!.Value;
        var later = await PublishedAsync(me, "Later");
        var sooner = await PublishedAsync(me, "Sooner");
        Window(later, ids.Section, Now.AddDays(5), null);
        Window(later, b, Now.AddDays(4), null);
        Window(sooner, ids.Section, Now.AddDays(1), null);

        var dash = await _svc.GetAsync(me);

        Assert.Equal(["Sooner CS101 BSCS 1-A", "Later CS101 BSCS 1-B", "Later CS101 BSCS 1-A"], dash.Windows.Select(w => $"{w.Title} {w.SectionLabel}"));
    }

    [Fact]
    public async Task A_closed_assessment_is_neither_counted_as_published_nor_listed()
    {
        var admin = _bed.Admin();
        var me = _bed.Teacher();
        var ids = await _bed.BuildBasicAsync(admin);
        var closed = await PublishedAsync(me, "Finished");
        Window(closed, ids.Section, null, null);
        using (var db = _bed.Factory.Create())
        {
            db.Assessments.Single(a => a.Id == closed).Status = AssessmentStatus.Closed;   // no service closes one before P07
            db.SaveChanges();
        }

        var dash = await _svc.GetAsync(me);

        Assert.Equal((0, 0), (dash.DraftCount, dash.PublishedCount));
        Assert.Empty(dash.Windows);
    }

    [Fact]
    public async Task A_new_teacher_gets_an_empty_dashboard()
    {
        var dash = await _svc.GetAsync(_bed.Teacher());

        Assert.Empty(dash.Classes);
        Assert.Equal((0, 0, 0), (dash.StudentCount, dash.DraftCount, dash.PublishedCount));
        Assert.Empty(dash.Windows);
    }

    [Fact]
    public async Task A_student_or_nobody_is_refused_and_the_refusal_is_audited()
    {
        await Assert.ThrowsAsync<NotAuthorizedException>(() => _svc.GetAsync(_bed.Student()));
        await Assert.ThrowsAsync<NotAuthorizedException>(() => _svc.GetAsync(null));

        Assert.Equal(2, _bed.Audits(TeacherDashboardService.Action).Count(a => a.Outcome == AuditOutcome.Refused));
    }
}
