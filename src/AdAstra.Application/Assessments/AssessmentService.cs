using System.Globalization;
using AdAstra.Application.Accounts;
using AdAstra.Application.Data;
using AdAstra.Domain;
using Microsoft.EntityFrameworkCore;

namespace AdAstra.Application.Assessments;

/// <summary>
/// P05-04 / D-044: a teacher's assessments, from Draft to Published. Edits need <see cref="Permission.ManageAssessments"/>
/// (reads too: assessments are not shared), publishing needs <see cref="Permission.PublishAssessment"/>; each is checked first.
/// Rules held here:
/// <list type="bullet">
/// <item>only the owner reads or changes an assessment; a foreign or missing id answers NotFound;</item>
/// <item>only the owner's own bank questions go in (a shared one is cloned first), each once, with points above 0;</item>
/// <item>a draft reads the live bank questions; <see cref="PublishAsync"/> checks every question is ready and has tests, then,
/// in ONE transaction, freezes a copy of each question and its tests and sets Published (D-044);</item>
/// <item>after that nothing changes: every edit, delete and a second publish answer NotDraft, and the assessment is read
/// from its frozen copy only, so later bank edits never reach it;</item>
/// <item>audit rows name the assessment and question titles and counts, never a test's input or expected output.</item>
/// </list>
/// </summary>
public sealed class AssessmentService(IAppDbContextFactory factory, Guard guard, TimeProvider clock)
{
    // ---- reading ---------------------------------------------------------------------------------------------

    /// <summary>The actor's own assessments, the most recently edited first.</summary>
    public async Task<IReadOnlyList<AssessmentSummary>> ListAsync(Actor? actor)
    {
        await guard.RequireAsync(actor, Permission.ManageAssessments, "ListAssessments");

        using var db = factory.Create();
        var me = actor!.UserId;
        var rows = await db.Assessments.AsNoTracking().Where(a => a.OwnerUserId == me).ToListAsync();
        if (rows.Count == 0) return [];

        var ids = rows.Select(a => a.Id).ToList();
        // One row per question: its points, plus both languages; which one counts depends on the assessment's status (D-044).
        var questions = (await (from aq in db.AssessmentQuestions.AsNoTracking()
                                join q in db.Questions.AsNoTracking() on aq.QuestionId equals q.Id
                                where ids.Contains(aq.AssessmentId)
                                select new { aq.AssessmentId, aq.Points, Live = q.Language, aq.FrozenLanguage }).ToListAsync())
            .ToLookup(q => q.AssessmentId);

        return rows
            .OrderByDescending(a => a.UpdatedUtc).ThenByDescending(a => a.Id)
            .Select(a =>
            {
                var mine = questions[a.Id].ToList();
                var languages = mine.Select(q => a.Status == AssessmentStatus.Draft ? q.Live : q.FrozenLanguage ?? "").ToHashSet();
                return new AssessmentSummary(a.Id, a.Title, a.Mode, a.Status, mine.Count, mine.Sum(q => q.Points), a.UpdatedUtc, a.PublishedUtc,
                    QuestionRules.Languages.Where(languages.Contains).ToList());
            })
            .ToList();
    }

    /// <summary>The assessment for the editor, or null when it doesn't exist or is another teacher's.</summary>
    public async Task<AssessmentView?> GetAsync(Actor? actor, long id)
    {
        await guard.RequireAsync(actor, Permission.ManageAssessments, "ViewAssessment");

        using var db = factory.Create();
        var a = await db.Assessments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.OwnerUserId == actor!.UserId);
        if (a is null) return null;

        var rows = await db.AssessmentQuestions.AsNoTracking().Where(q => q.AssessmentId == id).OrderBy(q => q.Position).ToListAsync();
        var questions = new List<AssessmentQuestionView>(rows.Count);
        if (a.Status == AssessmentStatus.Draft)
        {
            // A draft shows the live bank question.
            var bankIds = rows.Select(r => r.QuestionId).ToList();
            var bank = await db.Questions.AsNoTracking().Where(q => bankIds.Contains(q.Id)).ToDictionaryAsync(q => q.Id);
            var counts = await CountsAsync(db.TestCases.AsNoTracking().Where(t => bankIds.Contains(t.QuestionId)).Select(t => t.QuestionId));
            questions.AddRange(rows.Select(r => new AssessmentQuestionView(r.Id, r.QuestionId, r.Position, r.Points, bank[r.QuestionId].Title,
                bank[r.QuestionId].Language, bank[r.QuestionId].IsReady, counts.GetValueOrDefault(r.QuestionId), IsFrozen: false)));
        }
        else
        {
            // Published or closed: the frozen copy only, never the bank (D-044).
            var rowIds = rows.Select(r => r.Id).ToList();
            var counts = await CountsAsync(db.AssessmentTestCases.AsNoTracking().Where(t => rowIds.Contains(t.AssessmentQuestionId)).Select(t => t.AssessmentQuestionId));
            questions.AddRange(rows.Select(r => new AssessmentQuestionView(r.Id, r.QuestionId, r.Position, r.Points, r.FrozenTitle ?? "",
                r.FrozenLanguage ?? "", IsReady: true, counts.GetValueOrDefault(r.Id), IsFrozen: true)));
        }

        return new AssessmentView(a.Id, a.Title, a.Instructions, a.Mode, a.Status, a.MaxSubmissions, a.PenaltyPercent, a.FeedbackRelease,
            questions, questions.Sum(q => q.Points), a.CreatedUtc, a.UpdatedUtc, a.PublishedUtc, a.MaxRunsPerQuestion);
    }

    /// <summary>
    /// F-TCH-14 / P05-05: the assessment as a student would see it. A draft reads the live bank questions, a published one
    /// its frozen copy (D-044); either way the tests go through <see cref="TestCaseVisibility.ForStudent(IEnumerable{TestCase})"/>,
    /// the one filter the student path uses, so a hidden test is only a count. Null when it doesn't exist or isn't the actor's.
    /// </summary>
    public async Task<AssessmentPreview?> PreviewAsync(Actor? actor, long id)
    {
        await guard.RequireAsync(actor, Permission.ManageAssessments, "PreviewAssessment");

        using var db = factory.Create();
        var a = await db.Assessments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.OwnerUserId == actor!.UserId);
        if (a is null) return null;

        var rows = await db.AssessmentQuestions.AsNoTracking().Where(q => q.AssessmentId == id).OrderBy(q => q.Position).ToListAsync();
        var questions = new List<PreviewQuestion>(rows.Count);
        if (a.Status == AssessmentStatus.Draft)
        {
            var bankIds = rows.Select(r => r.QuestionId).ToList();
            var bank = await db.Questions.AsNoTracking().Where(q => bankIds.Contains(q.Id)).ToDictionaryAsync(q => q.Id);
            var tests = (await db.TestCases.AsNoTracking().Where(t => bankIds.Contains(t.QuestionId)).ToListAsync()).ToLookup(t => t.QuestionId);
            questions.AddRange(rows.Select(r => new PreviewQuestion(r.Position, r.Points, bank[r.QuestionId].Title, bank[r.QuestionId].Language,
                StatementRenderer.ToHtml(bank[r.QuestionId].Statement), bank[r.QuestionId].StarterCode, TestCaseVisibility.ForStudent(tests[r.QuestionId]))));
        }
        else
        {
            var rowIds = rows.Select(r => r.Id).ToList();
            var tests = (await db.AssessmentTestCases.AsNoTracking().Where(t => rowIds.Contains(t.AssessmentQuestionId)).ToListAsync()).ToLookup(t => t.AssessmentQuestionId);
            questions.AddRange(rows.Select(r => new PreviewQuestion(r.Position, r.Points, r.FrozenTitle ?? "", r.FrozenLanguage ?? "",
                StatementRenderer.ToHtml(r.FrozenStatement), r.FrozenStarterCode ?? "", TestCaseVisibility.ForStudent(tests[r.Id]))));
        }

        return new AssessmentPreview(a.Id, a.Title, a.Instructions, a.Mode, a.Status, a.MaxSubmissions, a.PenaltyPercent, a.FeedbackRelease,
            questions.Sum(q => q.Points), questions, a.MaxRunsPerQuestion);
    }

    // ---- the draft -------------------------------------------------------------------------------------------

    public async Task<AssessmentResult> CreateAsync(Actor? actor, AssessmentInput input)
    {
        await guard.RequireAsync(actor, Permission.ManageAssessments, "CreateAssessment");

        var problems = Validate(input);
        if (problems.Count > 0) return AssessmentResult.Invalid(problems);

        var now = Now();
        var assessment = new Assessment { OwnerUserId = actor!.UserId, Title = input.Title.Trim(), Status = AssessmentStatus.Draft, CreatedUtc = now, UpdatedUtc = now };
        Apply(assessment, input);

        using var db = factory.Create();
        using var transaction = await db.Database.BeginTransactionAsync();
        db.Assessments.Add(assessment);
        await db.SaveChangesAsync();   // the audit row needs the new id
        db.AuditEvents.Add(Audit(actor, "AssessmentCreated", assessment.Id, assessment.Title));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return AssessmentResult.Ok(assessment.Id);
    }

    public async Task<AssessmentResult> UpdateAsync(Actor? actor, long id, AssessmentInput input)
    {
        await guard.RequireAsync(actor, Permission.ManageAssessments, "UpdateAssessment");

        using var db = factory.Create();
        var assessment = await FindOwnedAsync(db, actor!, id);
        if (assessment is null) return AssessmentResult.Refused(AssessmentError.NotFound);
        if (assessment.Status != AssessmentStatus.Draft) return AssessmentResult.Refused(AssessmentError.NotDraft);

        var problems = Validate(input);
        if (problems.Count > 0) return AssessmentResult.Invalid(problems);

        Apply(assessment, input);
        assessment.UpdatedUtc = Now();

        using var transaction = await db.Database.BeginTransactionAsync();
        db.AuditEvents.Add(Audit(actor!, "AssessmentUpdated", assessment.Id, assessment.Title));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return AssessmentResult.Ok(assessment.Id);
    }

    /// <summary>Deletes a draft and its question rows (CASCADE). A published assessment is kept: students' work will point at it (P7).</summary>
    public async Task<AssessmentResult> DeleteAsync(Actor? actor, long id)
    {
        await guard.RequireAsync(actor, Permission.ManageAssessments, "DeleteAssessment");

        using var db = factory.Create();
        var assessment = await FindOwnedAsync(db, actor!, id);
        if (assessment is null) return AssessmentResult.Refused(AssessmentError.NotFound);
        if (assessment.Status != AssessmentStatus.Draft) return AssessmentResult.Refused(AssessmentError.NotDraft);

        using var transaction = await db.Database.BeginTransactionAsync();
        db.Assessments.Remove(assessment);
        db.AuditEvents.Add(Audit(actor!, "AssessmentDeleted", id, assessment.Title));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return AssessmentResult.Ok(id);
    }

    /// <summary>Puts one of the actor's own bank questions at the end of a draft. Returns the new row's id.</summary>
    public async Task<AssessmentResult> AddQuestionAsync(Actor? actor, long assessmentId, long questionId, decimal points)
    {
        await guard.RequireAsync(actor, Permission.ManageAssessments, "AddAssessmentQuestion");

        using var db = factory.Create();
        var assessment = await FindOwnedAsync(db, actor!, assessmentId);
        if (assessment is null) return AssessmentResult.Refused(AssessmentError.NotFound);
        if (assessment.Status != AssessmentStatus.Draft) return AssessmentResult.Refused(AssessmentError.NotDraft);

        // Own questions only: a shared one is cloned first, so its hidden tests and its delete stay the other teacher's.
        var question = await db.Questions.AsNoTracking().SingleOrDefaultAsync(q => q.Id == questionId && q.OwnerUserId == actor!.UserId);
        if (question is null) return AssessmentResult.Refused(AssessmentError.NotFound);

        var problem = ValidatePoints(points);
        if (problem is not null) return AssessmentResult.Invalid([problem]);

        var existing = await db.AssessmentQuestions.Where(q => q.AssessmentId == assessmentId).Select(q => new { q.QuestionId, q.Position }).ToListAsync();
        if (existing.Any(q => q.QuestionId == questionId)) return AssessmentResult.Refused(AssessmentError.AlreadyAdded);
        if (existing.Count >= AssessmentRules.MaxQuestions) return AssessmentResult.Refused(AssessmentError.TooMany);

        var row = new AssessmentQuestion { AssessmentId = assessmentId, QuestionId = questionId, Points = points, Position = existing.Count == 0 ? 1 : existing.Max(q => q.Position) + 1 };
        assessment.UpdatedUtc = Now();

        using var transaction = await db.Database.BeginTransactionAsync();
        db.AssessmentQuestions.Add(row);
        await db.SaveChangesAsync();
        db.AuditEvents.Add(Audit(actor!, "AssessmentQuestionAdded", assessmentId, $"{assessment.Title}: {question.Title}"));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return AssessmentResult.Ok(row.Id);
    }

    public async Task<AssessmentResult> SetPointsAsync(Actor? actor, long assessmentQuestionId, decimal points)
    {
        await guard.RequireAsync(actor, Permission.ManageAssessments, "SetAssessmentQuestionPoints");

        using var db = factory.Create();
        var (row, assessment) = await FindOwnedRowAsync(db, actor!, assessmentQuestionId);
        if (row is null || assessment is null) return AssessmentResult.Refused(AssessmentError.NotFound);
        if (assessment.Status != AssessmentStatus.Draft) return AssessmentResult.Refused(AssessmentError.NotDraft);

        var problem = ValidatePoints(points);
        if (problem is not null) return AssessmentResult.Invalid([problem]);

        row.Points = points;
        assessment.UpdatedUtc = Now();
        using var transaction = await db.Database.BeginTransactionAsync();
        db.AuditEvents.Add(Audit(actor!, "AssessmentQuestionPointsSet", assessment.Id, $"{assessment.Title} (question {row.Position}: {points.ToString(CultureInfo.InvariantCulture)} points)"));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return AssessmentResult.Ok(row.Id);
    }

    /// <summary>Takes a question out of a draft. The others keep their places (a gap is left, as with test cases).</summary>
    public async Task<AssessmentResult> RemoveQuestionAsync(Actor? actor, long assessmentQuestionId)
    {
        await guard.RequireAsync(actor, Permission.ManageAssessments, "RemoveAssessmentQuestion");

        using var db = factory.Create();
        var (row, assessment) = await FindOwnedRowAsync(db, actor!, assessmentQuestionId);
        if (row is null || assessment is null) return AssessmentResult.Refused(AssessmentError.NotFound);
        if (assessment.Status != AssessmentStatus.Draft) return AssessmentResult.Refused(AssessmentError.NotDraft);

        assessment.UpdatedUtc = Now();
        using var transaction = await db.Database.BeginTransactionAsync();
        db.AssessmentQuestions.Remove(row);
        db.AuditEvents.Add(Audit(actor!, "AssessmentQuestionRemoved", assessment.Id, $"{assessment.Title} (question {row.Position})"));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return AssessmentResult.Ok(assessmentQuestionId);
    }

    // ---- publish (D-044) -------------------------------------------------------------------------------------

    /// <summary>
    /// Draft → Published. Every read, check and write happens inside one transaction: the draft's status is checked there (so two
    /// publishes can't both copy), the questions and tests are read there (so what is checked is what is copied), and a failure
    /// at any write rolls back everything: never Published without its copy, never a copy on a draft.
    /// </summary>
    public async Task<AssessmentResult> PublishAsync(Actor? actor, long id)
    {
        await guard.RequireAsync(actor, Permission.PublishAssessment, "PublishAssessment");

        using var db = factory.Create();
        using var transaction = await db.Database.BeginTransactionAsync();

        var assessment = await FindOwnedAsync(db, actor!, id);
        if (assessment is null) return AssessmentResult.Refused(AssessmentError.NotFound);
        if (assessment.Status != AssessmentStatus.Draft) return AssessmentResult.Refused(AssessmentError.NotDraft);

        var rows = await db.AssessmentQuestions.Where(q => q.AssessmentId == id).OrderBy(q => q.Position).ToListAsync();
        if (rows.Count == 0) return AssessmentResult.Invalid([new(AssessmentField.Questions, "Add at least one question before publishing.")]);

        var bankIds = rows.Select(r => r.QuestionId).ToList();
        var bank = await db.Questions.AsNoTracking().Where(q => bankIds.Contains(q.Id)).ToDictionaryAsync(q => q.Id);
        var tests = (await db.TestCases.AsNoTracking().Where(t => bankIds.Contains(t.QuestionId)).ToListAsync())
            .ToLookup(t => t.QuestionId);

        var problems = new List<AssessmentProblem>();
        foreach (var row in rows)
        {
            var q = bank[row.QuestionId];
            if (!tests[q.Id].Any()) problems.Add(new(AssessmentField.Questions, $"\"{q.Title}\" has no test cases.", q.Id));
            else if (!q.IsReady) problems.Add(new(AssessmentField.Questions, $"\"{q.Title}\" is not ready: run its reference solution against its tests first.", q.Id));
        }
        if (problems.Count > 0) return AssessmentResult.Invalid(problems);

        var copied = 0;
        foreach (var row in rows)
        {
            var q = bank[row.QuestionId];
            row.FrozenTitle = q.Title;
            row.FrozenStatement = q.Statement;
            row.FrozenStarterCode = q.StarterCode;
            row.FrozenLanguage = q.Language;
            row.FrozenScoringMode = q.ScoringMode;
            foreach (var t in tests[q.Id].OrderBy(t => t.Position))
            {
                db.AssessmentTestCases.Add(new AssessmentTestCase
                {
                    AssessmentQuestionId = row.Id, Position = t.Position, Input = t.Input, ExpectedOutput = t.ExpectedOutput, IsHidden = t.IsHidden,
                    ComparisonKind = t.ComparisonKind, AbsoluteTolerance = t.AbsoluteTolerance, RelativeTolerance = t.RelativeTolerance, Weight = t.Weight,
                });
                copied++;
            }
        }

        var now = Now();
        assessment.Status = AssessmentStatus.Published;
        assessment.PublishedUtc = now;
        assessment.UpdatedUtc = now;
        db.AuditEvents.Add(Audit(actor!, "AssessmentPublished", id,
            $"{assessment.Title} ({Count(rows.Count, "question")}, {Count(copied, "test")})"));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return AssessmentResult.Ok(id);
    }

    // ---- schedule (F-TCH-09) ---------------------------------------------------------------------------------

    /// <summary>
    /// The classes the assessment is given to, by subject code then section name, or null when the assessment doesn't exist or
    /// isn't the actor's. A class whose teacher was later changed by the administrator is still listed: the row is the assessment's.
    /// </summary>
    public async Task<IReadOnlyList<ScheduleView>?> GetScheduleAsync(Actor? actor, long assessmentId)
    {
        await guard.RequireAsync(actor, Permission.ManageAssessments, "ViewAssessmentSchedule");

        using var db = factory.Create();
        if (!await db.Assessments.AnyAsync(a => a.Id == assessmentId && a.OwnerUserId == actor!.UserId)) return null;

        var rows = await (from w in db.AssessmentSections.AsNoTracking()
                          where w.AssessmentId == assessmentId
                          join s in db.Sections on w.SectionId equals s.Id
                          join t in db.Terms on s.TermId equals t.Id
                          join sub in db.Subjects on s.SubjectId equals sub.Id
                          select new ScheduleView(s.Id, sub.Code, s.Name, t.Name, t.Status, w.OpensUtc, w.ClosesUtc, w.TimeLimitMinutes)).ToListAsync();
        return rows
            .OrderBy(r => r.SubjectCode, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.SectionName, StringComparer.OrdinalIgnoreCase)
            .Select(r => r with { OpensUtc = AsUtc(r.OpensUtc), ClosesUtc = AsUtc(r.ClosesUtc) })
            .ToList();
    }

    /// <summary>
    /// F-TCH-09: replaces the classes the assessment is given to, with their windows and time limits, in one transaction with one
    /// audit row. Own sections only (another teacher's or a missing one answers NotFound); a class in an archived term, or one already
    /// given that the administrator has since moved to another teacher, may be kept unchanged (to the minute) but not added or changed;
    /// a draft or a published assessment may be scheduled (moving a deadline), a closed one not.
    /// </summary>
    public async Task<AssessmentResult> SetScheduleAsync(Actor? actor, long assessmentId, IReadOnlyList<ScheduleEntry> schedule)
    {
        await guard.RequireAsync(actor, Permission.ManageAssessments, "ScheduleAssessment");
        ArgumentNullException.ThrowIfNull(schedule);

        using var db = factory.Create();
        using var transaction = await db.Database.BeginTransactionAsync();

        var assessment = await FindOwnedAsync(db, actor!, assessmentId);
        if (assessment is null) return AssessmentResult.Refused(AssessmentError.NotFound);
        if (assessment.Status == AssessmentStatus.Closed) return AssessmentResult.Refused(AssessmentError.Closed);

        var existing = await db.AssessmentSections.Where(w => w.AssessmentId == assessmentId).ToListAsync();
        var before = existing.ToDictionary(w => w.SectionId);

        // A class already given keeps its row even when the administrator has since moved it to another teacher (s87, code review #3):
        // it may come back unchanged, like an archived one. Any other class must be the actor's own, or it is "not found".
        var wanted = schedule.Select(e => e.SectionId).Distinct().ToList();
        var mine = (await db.SectionTeachers
            .Where(st => st.TeacherUserId == actor!.UserId && wanted.Contains(st.SectionId))
            .Select(st => st.SectionId).ToListAsync()).ToHashSet();
        if (wanted.Any(id => !mine.Contains(id) && !before.ContainsKey(id))) return AssessmentResult.Refused(AssessmentError.NotFound);
        var termStatus = await (from s in db.Sections
                                where wanted.Contains(s.Id)
                                join t in db.Terms on s.TermId equals t.Id
                                select new { s.Id, t.Status }).ToDictionaryAsync(x => x.Id, x => x.Status);

        var problems = ValidateSchedule(schedule, entry =>
            before.TryGetValue(entry.SectionId, out var old) && Same(old, entry) ? null
            : !mine.Contains(entry.SectionId) ? "You no longer teach this class, so its schedule can't change."
            : termStatus[entry.SectionId] == TermStatus.Archived ? "This class's term is archived, so its schedule can't change."
            : null);
        if (problems.Count > 0) return AssessmentResult.Invalid(problems);

        db.AssessmentSections.RemoveRange(existing);
        await db.SaveChangesAsync();   // removed first, so a class kept in the list is re-added without a key clash
        // A row sent back unchanged (to the minute, all the editor shows) keeps its exact stored times (s87, code review #4).
        db.AssessmentSections.AddRange(schedule.Select(e => before.TryGetValue(e.SectionId, out var old) && Same(old, e)
            ? new AssessmentSection
            {
                AssessmentId = assessmentId, SectionId = e.SectionId, OpensUtc = old.OpensUtc, ClosesUtc = old.ClosesUtc, TimeLimitMinutes = old.TimeLimitMinutes,
            }
            : new AssessmentSection
            {
                AssessmentId = assessmentId, SectionId = e.SectionId, OpensUtc = e.OpensUtc, ClosesUtc = e.ClosesUtc, TimeLimitMinutes = e.TimeLimitMinutes,
            }));
        assessment.UpdatedUtc = Now();
        db.AuditEvents.Add(Audit(actor!, "AssessmentScheduled", assessmentId, $"{assessment.Title} ({Count(schedule.Count, "class", "classes")})"));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return AssessmentResult.Ok(assessmentId);
    }

    // ---- accommodations (F-TCH-10) ---------------------------------------------------------------------------

    /// <summary>
    /// The assessment's accommodations by student name, and the students who may be given one (enrolled in a class the
    /// assessment is given to), or null when the assessment doesn't exist or isn't the actor's.
    /// </summary>
    public async Task<AccommodationsView?> GetAccommodationsAsync(Actor? actor, long assessmentId)
    {
        await guard.RequireAsync(actor, Permission.ManageAssessments, "ViewAssessmentAccommodations");

        using var db = factory.Create();
        if (!await db.Assessments.AnyAsync(a => a.Id == assessmentId && a.OwnerUserId == actor!.UserId)) return null;

        var inClass = await StudentsInClassAsync(db, assessmentId);
        var students = await db.Users.AsNoTracking()
            .Where(u => inClass.Contains(u.Id))
            .Select(u => new AccommodationStudent(u.Id, u.Username, u.DisplayName))
            .ToListAsync();
        var rows = await (from a in db.Accommodations.AsNoTracking()
                          where a.AssessmentId == assessmentId
                          join u in db.Users on a.StudentUserId equals u.Id
                          select new AccommodationView(u.Id, u.Username, u.DisplayName, a.ExtraMinutes, a.OpensUtc, a.ClosesUtc, false)).ToListAsync();
        return new(
            rows.Select(r => r with { OpensUtc = AsUtc(r.OpensUtc), ClosesUtc = AsUtc(r.ClosesUtc), InClass = inClass.Contains(r.StudentUserId) })
                .OrderBy(r => r.DisplayName, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Username, StringComparer.OrdinalIgnoreCase).ToList(),
            students.OrderBy(s => s.DisplayName, StringComparer.OrdinalIgnoreCase).ThenBy(s => s.Username, StringComparer.OrdinalIgnoreCase).ToList());
    }

    /// <summary>
    /// F-TCH-10: replaces the assessment's accommodations in one transaction with one audit row (counts only, no student named).
    /// A student must be enrolled in a class the assessment is given to before a row is added or changed; a row for a student
    /// who has since left is kept if it is sent back unchanged. Like the schedule, a draft or a published assessment may change,
    /// a closed one not.
    /// </summary>
    public async Task<AssessmentResult> SetAccommodationsAsync(Actor? actor, long assessmentId, IReadOnlyList<AccommodationEntry> accommodations)
    {
        await guard.RequireAsync(actor, Permission.ManageAssessments, "SetAssessmentAccommodations");
        ArgumentNullException.ThrowIfNull(accommodations);

        using var db = factory.Create();
        using var transaction = await db.Database.BeginTransactionAsync();

        var assessment = await FindOwnedAsync(db, actor!, assessmentId);
        if (assessment is null) return AssessmentResult.Refused(AssessmentError.NotFound);
        if (assessment.Status == AssessmentStatus.Closed) return AssessmentResult.Refused(AssessmentError.Closed);

        var inClass = await StudentsInClassAsync(db, assessmentId);
        var existing = await db.Accommodations.Where(a => a.AssessmentId == assessmentId).ToListAsync();
        var before = existing.ToDictionary(a => a.StudentUserId);
        var problems = ValidateAccommodations(accommodations, entry =>
            inClass.Contains(entry.StudentUserId)
            || (before.TryGetValue(entry.StudentUserId, out var old) && Same(old, entry)));
        if (problems.Count > 0) return AssessmentResult.Invalid(problems);

        db.Accommodations.RemoveRange(existing);
        await db.SaveChangesAsync();   // removed first, so a student kept in the list is re-added without a key clash
        // A row sent back unchanged (to the minute, all the editor shows) keeps its exact stored times (s87, code review #4).
        db.Accommodations.AddRange(accommodations.Select(e => before.TryGetValue(e.StudentUserId, out var old) && Same(old, e)
            ? new Accommodation
            {
                AssessmentId = assessmentId, StudentUserId = e.StudentUserId, ExtraMinutes = old.ExtraMinutes, OpensUtc = old.OpensUtc, ClosesUtc = old.ClosesUtc,
            }
            : new Accommodation
            {
                AssessmentId = assessmentId, StudentUserId = e.StudentUserId, ExtraMinutes = e.ExtraMinutes, OpensUtc = e.OpensUtc, ClosesUtc = e.ClosesUtc,
            }));
        assessment.UpdatedUtc = Now();
        db.AuditEvents.Add(Audit(actor!, "AssessmentAccommodationsSet", assessmentId, $"{assessment.Title} ({Count(accommodations.Count, "student", "students")})"));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return AssessmentResult.Ok(assessmentId);
    }

    /// <summary>The students enrolled in any class the assessment is given to.</summary>
    private static async Task<HashSet<long>> StudentsInClassAsync(IAppDbContext db, long assessmentId) =>
        (await (from w in db.AssessmentSections
                where w.AssessmentId == assessmentId
                join e in db.Enrolments on w.SectionId equals e.SectionId
                select e.StudentUserId).Distinct().ToListAsync()).ToHashSet();

    // ---- rules -----------------------------------------------------------------------------------------------

    private DateTime Now() => clock.GetUtcNow().UtcDateTime;

    private static Task<Assessment?> FindOwnedAsync(IAppDbContext db, Actor actor, long id) =>
        db.Assessments.SingleOrDefaultAsync(a => a.Id == id && a.OwnerUserId == actor.UserId);

    private static async Task<(AssessmentQuestion?, Assessment?)> FindOwnedRowAsync(IAppDbContext db, Actor actor, long rowId)
    {
        var row = await db.AssessmentQuestions.SingleOrDefaultAsync(q => q.Id == rowId);
        if (row is null) return (null, null);
        var assessment = await FindOwnedAsync(db, actor, row.AssessmentId);
        return assessment is null ? (null, null) : (row, assessment);
    }

    private static async Task<Dictionary<long, int>> CountsAsync(IQueryable<long> keys) =>
        (await keys.ToListAsync()).GroupBy(k => k).ToDictionary(g => g.Key, g => g.Count());

    private static List<AssessmentProblem> Validate(AssessmentInput input)
    {
        var problems = new List<AssessmentProblem>();
        var title = input.Title?.Trim() ?? "";
        if (title.Length == 0) problems.Add(new(AssessmentField.Title, "Give the assessment a title."));
        else if (title.Length > AssessmentRules.MaxTitleLength) problems.Add(new(AssessmentField.Title, $"The title can be at most {AssessmentRules.MaxTitleLength} characters."));

        if ((input.Instructions?.Length ?? 0) > AssessmentRules.MaxInstructionsLength)
            problems.Add(new(AssessmentField.Instructions, $"The instructions can be at most {AssessmentRules.MaxInstructionsLength.ToString("N0", CultureInfo.InvariantCulture)} characters."));

        if (!Enum.IsDefined(input.Mode)) problems.Add(new(AssessmentField.Mode, "Choose practice, assignment or exam."));

        if (input.MaxSubmissions is < 1 or > AssessmentRules.MaxSubmissionsLimit)
            problems.Add(new(AssessmentField.MaxSubmissions, $"Allow from 1 to {AssessmentRules.MaxSubmissionsLimit} submissions, or leave it unlimited."));

        if (input.MaxRunsPerQuestion is < 1 or > AssessmentRules.MaxRunsLimit)
            problems.Add(new(AssessmentField.MaxRuns, $"Allow from 1 to {AssessmentRules.MaxRunsLimit} runs per question, or leave it unlimited."));

        if (input.PenaltyPercent is < 0 or > 100) problems.Add(new(AssessmentField.Penalty, "The penalty must be from 0 to 100 percent."));
        else if (input.PenaltyPercent > 0 && input.MaxSubmissions == 1)
            problems.Add(new(AssessmentField.Penalty, "A penalty needs more than one submission allowed; set it to 0 or allow more submissions."));

        if (!Enum.IsDefined(input.FeedbackRelease))
            problems.Add(new(AssessmentField.FeedbackRelease, "Choose when students see their feedback: immediately, after the assessment closes, or never."));
        return problems;
    }

    /// <summary>Per class: listed once, not frozen (an archived term, or a class the actor no longer teaches: <paramref name="frozen"/>
    /// gives the reason, or null), opens before closes, time limit in range. Messages name the class.</summary>
    private static List<AssessmentProblem> ValidateSchedule(IReadOnlyList<ScheduleEntry> schedule, Func<ScheduleEntry, string?> frozen)
    {
        var problems = new List<AssessmentProblem>();
        var seen = new HashSet<long>();
        foreach (var e in schedule)
        {
            if (!seen.Add(e.SectionId))
            {
                problems.Add(new(AssessmentField.Schedule, "A class is listed twice; give each class the assessment once.", SectionId: e.SectionId));
                continue;
            }
            if (frozen(e) is { } reason)
                problems.Add(new(AssessmentField.Schedule, reason, SectionId: e.SectionId));
            if (e.OpensUtc is { } opens && e.ClosesUtc is { } closes && closes <= opens)
                problems.Add(new(AssessmentField.Window, "The closing time must be after the opening time.", SectionId: e.SectionId));
            if (e.TimeLimitMinutes is < 1 or > AssessmentRules.MaxTimeLimitMinutes)
                problems.Add(new(AssessmentField.TimeLimit,
                    $"Set a time limit from 1 to {AssessmentRules.MaxTimeLimitMinutes.ToString("N0", CultureInfo.InvariantCulture)} minutes, or leave it untimed.", SectionId: e.SectionId));
        }
        return problems;
    }

    /// <summary>Per student: listed once, allowed (in class, or kept unchanged), gives something, extra minutes in range, own
    /// window opens before it closes. Messages name the student by id so the screen can put them beside the row.</summary>
    private static List<AssessmentProblem> ValidateAccommodations(IReadOnlyList<AccommodationEntry> rows, Func<AccommodationEntry, bool> allowed)
    {
        var problems = new List<AssessmentProblem>();
        var seen = new HashSet<long>();
        foreach (var e in rows)
        {
            if (!seen.Add(e.StudentUserId))
            {
                problems.Add(new(AssessmentField.Accommodation, "This student is listed twice; give each student one row.", StudentUserId: e.StudentUserId));
                continue;
            }
            if (!allowed(e))
                problems.Add(new(AssessmentField.Accommodation, "This student isn't in a class the assessment is given to.", StudentUserId: e.StudentUserId));
            if (e.ExtraMinutes is < 0 or > AssessmentRules.MaxExtraMinutes)
                problems.Add(new(AssessmentField.ExtraTime,
                    $"Give from 1 to {AssessmentRules.MaxExtraMinutes.ToString("N0", CultureInfo.InvariantCulture)} extra minutes, or none.", StudentUserId: e.StudentUserId));
            else if (e.ExtraMinutes == 0 && e.OpensUtc is null && e.ClosesUtc is null)
                problems.Add(new(AssessmentField.Accommodation,
                    "Give this student extra time or an own opening or closing time, or take them off the list.", StudentUserId: e.StudentUserId));
            if (e.OpensUtc is { } opens && e.ClosesUtc is { } closes && closes <= opens)
                problems.Add(new(AssessmentField.Window, "The closing time must be after the opening time.", StudentUserId: e.StudentUserId));
        }
        return problems;
    }

    // "Unchanged" compares times to the minute: the editor's date-time field shows no seconds, so a stored time with seconds comes
    // back without them (s87, code review #4). The kept row then keeps the stored value, so nothing is lost.
    private static bool Same(Accommodation old, AccommodationEntry e) =>
        old.ExtraMinutes == e.ExtraMinutes && ToMinute(old.OpensUtc) == ToMinute(e.OpensUtc) && ToMinute(old.ClosesUtc) == ToMinute(e.ClosesUtc);

    private static bool Same(AssessmentSection old, ScheduleEntry e) =>
        ToMinute(old.OpensUtc) == ToMinute(e.OpensUtc) && ToMinute(old.ClosesUtc) == ToMinute(e.ClosesUtc) && old.TimeLimitMinutes == e.TimeLimitMinutes;

    private static DateTime? ToMinute(DateTime? t) =>
        AsUtc(t) is { } v ? new DateTime(v.Ticks - v.Ticks % TimeSpan.TicksPerMinute, DateTimeKind.Utc) : null;

    /// <summary>SQLite gives the times back without a kind; they were stored as UTC.</summary>
    private static DateTime? AsUtc(DateTime? t) => t is { } v ? DateTime.SpecifyKind(v, DateTimeKind.Utc) : null;

    private static AssessmentProblem? ValidatePoints(decimal points) =>
        points <= 0 || points > AssessmentRules.MaxPoints
            ? new(AssessmentField.Points, $"Points must be above 0 and at most {AssessmentRules.MaxPoints.ToString("N0", CultureInfo.InvariantCulture)}.")
            : null;

    private static void Apply(Assessment a, AssessmentInput input)
    {
        a.Title = input.Title.Trim();
        a.Instructions = input.Instructions ?? "";
        a.Mode = input.Mode;
        a.MaxSubmissions = input.MaxSubmissions;
        a.MaxRunsPerQuestion = input.MaxRunsPerQuestion;
        a.PenaltyPercent = input.PenaltyPercent;
        a.FeedbackRelease = input.FeedbackRelease;
    }

    private static string Count(int n, string noun, string? plural = null) =>
        n == 1 ? $"1 {noun}" : $"{n.ToString(CultureInfo.InvariantCulture)} {plural ?? noun + "s"}";

    /// <summary>Titles and counts only (never a test's input or expected output).</summary>
    private AuditEvent Audit(Actor actor, string action, long assessmentId, string details) => new()
    {
        OccurredUtc = Now(),
        ActorUserId = actor.UserId,
        Action = action,
        TargetType = "Assessment",
        TargetId = assessmentId.ToString(CultureInfo.InvariantCulture),
        Outcome = AuditOutcome.Succeeded,
        Details = details,
    };
}
