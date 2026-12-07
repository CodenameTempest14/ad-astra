using System.Globalization;
using AdAstra.Application.Accounts;
using AdAstra.Application.Data;
using AdAstra.Domain;
using Microsoft.EntityFrameworkCore;

namespace AdAstra.Application.Academic;

/// <summary>
/// F-ADM-04 academic structure (P04-F03): school years, terms, subjects, sections, teacher assignment and enrolment.
/// Every method needs <see cref="Permission.ManageAcademicStructure"/> (checked first, so a refusal by role is audited
/// before anything is read). The database holds the keys, CHECKs and delete behaviour; this service holds the rules
/// that span rows (DATABASE.md §2.1 "keys and delete rules", s52):
/// <list type="bullet">
/// <item>a term lies inside its school year, and a year can't be changed so that a term falls outside;</item>
/// <item>an archived term is read-only: no new sections, no rename/delete/assign/enrol in its sections;</item>
/// <item>only an active Teacher is assigned and only an active Student is enrolled; repeating either is a no-op;</item>
/// <item>a used year, term or subject is not deleted (<see cref="AcademicError.NotEmpty"/>); a section is, with its rows.</item>
/// </list>
/// A refusal by rule changes nothing and writes no audit row; every change writes exactly one.
/// </summary>
public sealed class AcademicStructureService(IAppDbContextFactory factory, Guard guard, TimeProvider clock)
{
    private const Permission Needed = Permission.ManageAcademicStructure;

    // ---- reading ---------------------------------------------------------------------------------------------------

    /// <summary>The whole structure: newest school year first, terms by start date, subjects by code.</summary>
    public async Task<AcademicStructureView> GetAsync(Actor? actor)
    {
        await guard.RequireAsync(actor, Needed, "ViewAcademicStructure");

        using var db = factory.Create();
        var years = await db.SchoolYears.ToListAsync();
        var terms = await db.Terms.ToListAsync();
        var subjects = await db.Subjects.ToListAsync();
        var sections = await db.Sections.ToListAsync();
        var studentCounts = await db.Enrolments.GroupBy(e => e.SectionId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count);
        var teachers = await (from st in db.SectionTeachers
                              join u in db.Users on st.TeacherUserId equals u.Id
                              select new { st.SectionId, Person = new PersonView(u.Id, u.Username, u.DisplayName, u.Status) }).ToListAsync();

        var yearById = years.ToDictionary(y => y.Id);
        var termById = terms.ToDictionary(t => t.Id);
        var subjectById = subjects.ToDictionary(s => s.Id);
        int SectionsIn(Func<Section, bool> where) => sections.Count(where);

        var yearViews = years
            .OrderByDescending(y => y.StartsOn).ThenBy(y => y.Name, StringComparer.OrdinalIgnoreCase)
            .Select(y => new SchoolYearView(y.Id, y.Name, y.StartsOn, y.EndsOn, terms
                .Where(t => t.SchoolYearId == y.Id)
                .OrderBy(t => t.StartsOn).ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
                .Select(t => new TermView(t.Id, t.SchoolYearId, t.Name, t.StartsOn, t.EndsOn, t.Status, SectionsIn(s => s.TermId == t.Id)))
                .ToList()))
            .ToList();

        var subjectViews = subjects
            .OrderBy(s => s.Code, StringComparer.OrdinalIgnoreCase)
            .Select(s => new SubjectView(s.Id, s.Code, s.Name, SectionsIn(x => x.SubjectId == s.Id)))
            .ToList();

        var sectionViews = sections
            .Select(s => (Section: s, Term: termById[s.TermId], Subject: subjectById[s.SubjectId]))
            .OrderByDescending(x => yearById[x.Term.SchoolYearId].StartsOn)
            .ThenBy(x => x.Term.StartsOn)
            .ThenBy(x => x.Subject.Code, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.Section.Name, StringComparer.OrdinalIgnoreCase)
            .Select(x => new SectionView(x.Section.Id, x.Term.Id, x.Term.Name, yearById[x.Term.SchoolYearId].Name, x.Term.Status,
                x.Subject.Id, x.Subject.Code, x.Subject.Name, x.Section.Name,
                teachers.Where(t => t.SectionId == x.Section.Id).Select(t => t.Person).OrderBy(p => p.DisplayName, StringComparer.OrdinalIgnoreCase).ToList(),
                studentCounts.GetValueOrDefault(x.Section.Id)))
            .ToList();

        return new AcademicStructureView(yearViews, subjectViews, sectionViews);
    }

    /// <summary>The students enrolled in a section, by name. Throws <see cref="KeyNotFoundException"/> for an unknown section.</summary>
    public async Task<IReadOnlyList<PersonView>> GetRosterAsync(Actor? actor, long sectionId)
    {
        await guard.RequireAsync(actor, Needed, "ViewRoster");

        using var db = factory.Create();
        if (!await db.Sections.AnyAsync(s => s.Id == sectionId)) throw new KeyNotFoundException($"No section {sectionId}.");
        var people = await (from e in db.Enrolments
                            join u in db.Users on e.StudentUserId equals u.Id
                            where e.SectionId == sectionId
                            select new PersonView(u.Id, u.Username, u.DisplayName, u.Status)).ToListAsync();
        return people.OrderBy(p => p.DisplayName, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Username, StringComparer.OrdinalIgnoreCase).ToList();
    }

    // ---- school years ----------------------------------------------------------------------------------------------

    public async Task<AcademicResult> CreateSchoolYearAsync(Actor? actor, string name, DateOnly startsOn, DateOnly endsOn)
    {
        await guard.RequireAsync(actor, Needed, "CreateSchoolYear");

        name = Clean(name);
        if (name.Length == 0) return AcademicResult.Refused(AcademicError.NameRequired);
        if (endsOn <= startsOn) return AcademicResult.Refused(AcademicError.InvalidDates);

        using var db = factory.Create();
        if (await db.SchoolYears.AnyAsync(y => y.Name == name)) return AcademicResult.Refused(AcademicError.DuplicateName);

        var year = new SchoolYear { Name = name, StartsOn = startsOn, EndsOn = endsOn };
        return await SaveNewAsync(db, actor!, () => db.SchoolYears.Add(year), () => year.Id, "SchoolYearCreated", "SchoolYear", name);
    }

    public async Task<AcademicResult> UpdateSchoolYearAsync(Actor? actor, long id, string name, DateOnly startsOn, DateOnly endsOn)
    {
        await guard.RequireAsync(actor, Needed, "UpdateSchoolYear");

        name = Clean(name);
        if (name.Length == 0) return AcademicResult.Refused(AcademicError.NameRequired);
        if (endsOn <= startsOn) return AcademicResult.Refused(AcademicError.InvalidDates);

        using var db = factory.Create();
        var year = await db.SchoolYears.SingleOrDefaultAsync(y => y.Id == id);
        if (year is null) return AcademicResult.Refused(AcademicError.NotFound);
        if (await db.SchoolYears.AnyAsync(y => y.Name == name && y.Id != id)) return AcademicResult.Refused(AcademicError.DuplicateName);
        var terms = await db.Terms.Where(t => t.SchoolYearId == id).ToListAsync();
        if (terms.Any(t => t.StartsOn < startsOn || t.EndsOn > endsOn)) return AcademicResult.Refused(AcademicError.TermOutsideSchoolYear);

        (year.Name, year.StartsOn, year.EndsOn) = (name, startsOn, endsOn);
        return await SaveAsync(db, actor!, "SchoolYearUpdated", "SchoolYear", id, name);
    }

    public async Task<AcademicResult> DeleteSchoolYearAsync(Actor? actor, long id)
    {
        await guard.RequireAsync(actor, Needed, "DeleteSchoolYear");

        using var db = factory.Create();
        var year = await db.SchoolYears.SingleOrDefaultAsync(y => y.Id == id);
        if (year is null) return AcademicResult.Refused(AcademicError.NotFound);
        if (await db.Terms.AnyAsync(t => t.SchoolYearId == id)) return AcademicResult.Refused(AcademicError.NotEmpty);

        db.SchoolYears.Remove(year);
        return await SaveAsync(db, actor!, "SchoolYearDeleted", "SchoolYear", id, year.Name);
    }

    // ---- terms -----------------------------------------------------------------------------------------------------

    public async Task<AcademicResult> CreateTermAsync(Actor? actor, long schoolYearId, string name, DateOnly startsOn, DateOnly endsOn)
    {
        await guard.RequireAsync(actor, Needed, "CreateTerm");

        name = Clean(name);
        if (name.Length == 0) return AcademicResult.Refused(AcademicError.NameRequired);
        if (endsOn <= startsOn) return AcademicResult.Refused(AcademicError.InvalidDates);

        using var db = factory.Create();
        var year = await db.SchoolYears.SingleOrDefaultAsync(y => y.Id == schoolYearId);
        if (year is null) return AcademicResult.Refused(AcademicError.NotFound);
        if (startsOn < year.StartsOn || endsOn > year.EndsOn) return AcademicResult.Refused(AcademicError.TermOutsideSchoolYear);
        if (await db.Terms.AnyAsync(t => t.SchoolYearId == schoolYearId && t.Name == name)) return AcademicResult.Refused(AcademicError.DuplicateName);

        var term = new Term { SchoolYearId = schoolYearId, Name = name, StartsOn = startsOn, EndsOn = endsOn };
        return await SaveNewAsync(db, actor!, () => db.Terms.Add(term), () => term.Id, "TermCreated", "Term", $"{year.Name} {name}");
    }

    public async Task<AcademicResult> UpdateTermAsync(Actor? actor, long id, string name, DateOnly startsOn, DateOnly endsOn)
    {
        await guard.RequireAsync(actor, Needed, "UpdateTerm");

        name = Clean(name);
        if (name.Length == 0) return AcademicResult.Refused(AcademicError.NameRequired);
        if (endsOn <= startsOn) return AcademicResult.Refused(AcademicError.InvalidDates);

        using var db = factory.Create();
        var term = await db.Terms.SingleOrDefaultAsync(t => t.Id == id);
        if (term is null) return AcademicResult.Refused(AcademicError.NotFound);
        var year = await db.SchoolYears.SingleAsync(y => y.Id == term.SchoolYearId);
        if (startsOn < year.StartsOn || endsOn > year.EndsOn) return AcademicResult.Refused(AcademicError.TermOutsideSchoolYear);
        if (await db.Terms.AnyAsync(t => t.SchoolYearId == term.SchoolYearId && t.Name == name && t.Id != id)) return AcademicResult.Refused(AcademicError.DuplicateName);

        (term.Name, term.StartsOn, term.EndsOn) = (name, startsOn, endsOn);
        return await SaveAsync(db, actor!, "TermUpdated", "Term", id, name);
    }

    /// <summary>Archive (read-only, kept) or make active again. Setting the status it already has is a no-op.</summary>
    public async Task<AcademicResult> SetTermStatusAsync(Actor? actor, long id, TermStatus status)
    {
        await guard.RequireAsync(actor, Needed, status == TermStatus.Archived ? "ArchiveTerm" : "ReactivateTerm");

        using var db = factory.Create();
        var term = await db.Terms.SingleOrDefaultAsync(t => t.Id == id);
        if (term is null) return AcademicResult.Refused(AcademicError.NotFound);
        if (term.Status == status) return AcademicResult.Ok(id);

        term.Status = status;
        return await SaveAsync(db, actor!, status == TermStatus.Archived ? "TermArchived" : "TermReactivated", "Term", id, term.Name);
    }

    public async Task<AcademicResult> DeleteTermAsync(Actor? actor, long id)
    {
        await guard.RequireAsync(actor, Needed, "DeleteTerm");

        using var db = factory.Create();
        var term = await db.Terms.SingleOrDefaultAsync(t => t.Id == id);
        if (term is null) return AcademicResult.Refused(AcademicError.NotFound);
        if (await db.Sections.AnyAsync(s => s.TermId == id)) return AcademicResult.Refused(AcademicError.NotEmpty);

        db.Terms.Remove(term);
        return await SaveAsync(db, actor!, "TermDeleted", "Term", id, term.Name);
    }

    // ---- subjects --------------------------------------------------------------------------------------------------

    public async Task<AcademicResult> CreateSubjectAsync(Actor? actor, string code, string name)
    {
        await guard.RequireAsync(actor, Needed, "CreateSubject");

        (code, name) = (Clean(code), Clean(name));
        if (code.Length == 0 || name.Length == 0) return AcademicResult.Refused(AcademicError.NameRequired);

        using var db = factory.Create();
        if (await db.Subjects.AnyAsync(s => s.Code == code)) return AcademicResult.Refused(AcademicError.DuplicateName);

        var subject = new Subject { Code = code, Name = name };
        return await SaveNewAsync(db, actor!, () => db.Subjects.Add(subject), () => subject.Id, "SubjectCreated", "Subject", code);
    }

    public async Task<AcademicResult> UpdateSubjectAsync(Actor? actor, long id, string code, string name)
    {
        await guard.RequireAsync(actor, Needed, "UpdateSubject");

        (code, name) = (Clean(code), Clean(name));
        if (code.Length == 0 || name.Length == 0) return AcademicResult.Refused(AcademicError.NameRequired);

        using var db = factory.Create();
        var subject = await db.Subjects.SingleOrDefaultAsync(s => s.Id == id);
        if (subject is null) return AcademicResult.Refused(AcademicError.NotFound);
        if (await db.Subjects.AnyAsync(s => s.Code == code && s.Id != id)) return AcademicResult.Refused(AcademicError.DuplicateName);

        (subject.Code, subject.Name) = (code, name);
        return await SaveAsync(db, actor!, "SubjectUpdated", "Subject", id, code);
    }

    public async Task<AcademicResult> DeleteSubjectAsync(Actor? actor, long id)
    {
        await guard.RequireAsync(actor, Needed, "DeleteSubject");

        using var db = factory.Create();
        var subject = await db.Subjects.SingleOrDefaultAsync(s => s.Id == id);
        if (subject is null) return AcademicResult.Refused(AcademicError.NotFound);
        if (await db.Sections.AnyAsync(s => s.SubjectId == id)) return AcademicResult.Refused(AcademicError.NotEmpty);

        db.Subjects.Remove(subject);
        return await SaveAsync(db, actor!, "SubjectDeleted", "Subject", id, subject.Code);
    }

    // ---- sections --------------------------------------------------------------------------------------------------

    public async Task<AcademicResult> CreateSectionAsync(Actor? actor, long termId, long subjectId, string name)
    {
        await guard.RequireAsync(actor, Needed, "CreateSection");

        name = Clean(name);
        if (name.Length == 0) return AcademicResult.Refused(AcademicError.NameRequired);

        using var db = factory.Create();
        var term = await db.Terms.SingleOrDefaultAsync(t => t.Id == termId);
        if (term is null || !await db.Subjects.AnyAsync(s => s.Id == subjectId)) return AcademicResult.Refused(AcademicError.NotFound);
        if (term.Status == TermStatus.Archived) return AcademicResult.Refused(AcademicError.TermArchived);
        if (await db.Sections.AnyAsync(s => s.TermId == termId && s.SubjectId == subjectId && s.Name == name)) return AcademicResult.Refused(AcademicError.DuplicateName);

        var section = new Section { TermId = termId, SubjectId = subjectId, Name = name };
        return await SaveNewAsync(db, actor!, () => db.Sections.Add(section), () => section.Id, "SectionCreated", "Section", name);
    }

    public async Task<AcademicResult> RenameSectionAsync(Actor? actor, long id, string name)
    {
        await guard.RequireAsync(actor, Needed, "RenameSection");

        name = Clean(name);
        if (name.Length == 0) return AcademicResult.Refused(AcademicError.NameRequired);

        using var db = factory.Create();
        var (section, refusal) = await WritableSectionAsync(db, id);
        if (section is null) return refusal!;
        if (await db.Sections.AnyAsync(s => s.TermId == section.TermId && s.SubjectId == section.SubjectId && s.Name == name && s.Id != id))
            return AcademicResult.Refused(AcademicError.DuplicateName);

        section.Name = name;
        return await SaveAsync(db, actor!, "SectionRenamed", "Section", id, name);
    }

    /// <summary>Deletes the section; the database removes its teacher and enrolment rows with it (CASCADE). The audit row says how many.</summary>
    public async Task<AcademicResult> DeleteSectionAsync(Actor? actor, long id)
    {
        await guard.RequireAsync(actor, Needed, "DeleteSection");

        using var db = factory.Create();
        var (section, refusal) = await WritableSectionAsync(db, id);
        if (section is null) return refusal!;
        // An assessment given to this class keeps it (the FK is RESTRICT, F-TCH-09): refuse here instead of failing at the database.
        if (await db.AssessmentSections.AnyAsync(w => w.SectionId == id)) return AcademicResult.Refused(AcademicError.NotEmpty);

        var students = await db.Enrolments.CountAsync(e => e.SectionId == id);
        var teachers = await db.SectionTeachers.CountAsync(t => t.SectionId == id);
        db.Sections.Remove(section);
        return await SaveAsync(db, actor!, "SectionDeleted", "Section", id, $"{section.Name}; {students} students, {teachers} teachers removed");
    }

    // ---- teachers and students -------------------------------------------------------------------------------------

    public async Task<AcademicResult> AssignTeacherAsync(Actor? actor, long sectionId, long userId)
    {
        await guard.RequireAsync(actor, Needed, "AssignTeacher");

        using var db = factory.Create();
        var (section, refusal) = await WritableSectionAsync(db, sectionId);
        if (section is null) return refusal!;
        if (!await IsActiveWithRoleAsync(db, userId, Role.Teacher)) return AcademicResult.Refused(AcademicError.NotAnActiveTeacher);
        if (await db.SectionTeachers.AnyAsync(t => t.SectionId == sectionId && t.TeacherUserId == userId)) return AcademicResult.Ok(sectionId);

        db.SectionTeachers.Add(new SectionTeacher { SectionId = sectionId, TeacherUserId = userId });
        return await SaveAsync(db, actor!, "TeacherAssigned", "Section", sectionId, $"user {userId}");
    }

    public async Task<AcademicResult> RemoveTeacherAsync(Actor? actor, long sectionId, long userId)
    {
        await guard.RequireAsync(actor, Needed, "RemoveTeacher");

        using var db = factory.Create();
        var (section, refusal) = await WritableSectionAsync(db, sectionId);
        if (section is null) return refusal!;
        var row = await db.SectionTeachers.SingleOrDefaultAsync(t => t.SectionId == sectionId && t.TeacherUserId == userId);
        if (row is null) return AcademicResult.Refused(AcademicError.NotFound);

        db.SectionTeachers.Remove(row);
        return await SaveAsync(db, actor!, "TeacherRemoved", "Section", sectionId, $"user {userId}");
    }

    public async Task<AcademicResult> EnrolAsync(Actor? actor, long sectionId, long userId)
    {
        await guard.RequireAsync(actor, Needed, "EnrolStudent");

        using var db = factory.Create();
        var (section, refusal) = await WritableSectionAsync(db, sectionId);
        if (section is null) return refusal!;
        if (!await IsActiveWithRoleAsync(db, userId, Role.Student)) return AcademicResult.Refused(AcademicError.NotAnActiveStudent);
        if (await db.Enrolments.AnyAsync(e => e.SectionId == sectionId && e.StudentUserId == userId)) return AcademicResult.Ok(sectionId);

        db.Enrolments.Add(new Enrolment { SectionId = sectionId, StudentUserId = userId, EnrolledUtc = clock.GetUtcNow().UtcDateTime });
        return await SaveAsync(db, actor!, "StudentEnrolled", "Section", sectionId, $"user {userId}");
    }

    public async Task<AcademicResult> UnenrolAsync(Actor? actor, long sectionId, long userId)
    {
        await guard.RequireAsync(actor, Needed, "UnenrolStudent");

        using var db = factory.Create();
        var (section, refusal) = await WritableSectionAsync(db, sectionId);
        if (section is null) return refusal!;
        var row = await db.Enrolments.SingleOrDefaultAsync(e => e.SectionId == sectionId && e.StudentUserId == userId);
        if (row is null) return AcademicResult.Refused(AcademicError.NotFound);

        db.Enrolments.Remove(row);
        return await SaveAsync(db, actor!, "StudentUnenrolled", "Section", sectionId, $"user {userId}");
    }

    // ---- helpers ---------------------------------------------------------------------------------------------------

    private static string Clean(string? text) => text?.Trim() ?? "";

    /// <summary>The section, if it exists and its term is active; otherwise the refusal to return.</summary>
    private static async Task<(Section? Section, AcademicResult? Refusal)> WritableSectionAsync(IAppDbContext db, long sectionId)
    {
        var section = await db.Sections.SingleOrDefaultAsync(s => s.Id == sectionId);
        if (section is null) return (null, AcademicResult.Refused(AcademicError.NotFound));
        var status = await db.Terms.Where(t => t.Id == section.TermId).Select(t => t.Status).SingleAsync();
        return status == TermStatus.Archived ? (null, AcademicResult.Refused(AcademicError.TermArchived)) : (section, null);
    }

    private static Task<bool> IsActiveWithRoleAsync(IAppDbContext db, long userId, Role role) =>
        db.Users.AnyAsync(u => u.Id == userId && u.Status == UserStatus.Active && u.Roles.Any(r => r.Role == role));

    /// <summary>Adds a new row and its audit row in one transaction (the audit row needs the new id).</summary>
    private async Task<AcademicResult> SaveNewAsync(IAppDbContext db, Actor actor, Action add, Func<long> id, string action, string targetType, string details)
    {
        using var transaction = await db.Database.BeginTransactionAsync();
        add();
        await db.SaveChangesAsync();
        db.AuditEvents.Add(Audit(actor, action, targetType, id(), details));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return AcademicResult.Ok(id());
    }

    /// <summary>Saves the pending change and its audit row with one SaveChanges (one transaction).</summary>
    private async Task<AcademicResult> SaveAsync(IAppDbContext db, Actor actor, string action, string targetType, long id, string details)
    {
        db.AuditEvents.Add(Audit(actor, action, targetType, id, details));
        await db.SaveChangesAsync();
        return AcademicResult.Ok(id);
    }

    private AuditEvent Audit(Actor actor, string action, string targetType, long targetId, string details) => new()
    {
        OccurredUtc = clock.GetUtcNow().UtcDateTime,
        ActorUserId = actor.UserId,
        Action = action,
        TargetType = targetType,
        TargetId = targetId.ToString(CultureInfo.InvariantCulture),
        Outcome = AuditOutcome.Succeeded,
        Details = details,
    };
}
