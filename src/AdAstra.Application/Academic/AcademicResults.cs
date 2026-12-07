using AdAstra.Domain;

namespace AdAstra.Application.Academic;

/// <summary>Why the academic-structure service refused a change. A refusal changes nothing and writes no audit row.</summary>
public enum AcademicError
{
    /// <summary>A name or code is empty after trimming.</summary>
    NameRequired,

    /// <summary>The end date is not after the start date.</summary>
    InvalidDates,

    /// <summary>The same name or code already exists where it must be unique (letter case ignored).</summary>
    DuplicateName,

    /// <summary>The school year, term, subject, section, enrolment or assignment does not exist.</summary>
    NotFound,

    /// <summary>The item is still used (a year with terms, a term with sections, a subject with sections, a section an assessment is given to).</summary>
    NotEmpty,

    /// <summary>A term's dates would fall outside its school year.</summary>
    TermOutsideSchoolYear,

    /// <summary>The section's term is archived, so it is read-only until made active again.</summary>
    TermArchived,

    /// <summary>Only an active account holding the Teacher role is assigned to a section.</summary>
    NotAnActiveTeacher,

    /// <summary>Only an active account holding the Student role is enrolled.</summary>
    NotAnActiveStudent,
}

/// <summary>How a change ended. <see cref="Id"/> is the new or changed row's id when it succeeded.</summary>
public sealed record AcademicResult(AcademicError? Error, long? Id)
{
    public static AcademicResult Ok(long? id = null) => new(null, id);

    public static AcademicResult Refused(AcademicError error) => new(error, null);

    public bool Succeeded => Error is null;
}

/// <summary>Everything the academic-structure screen shows, read in one go.</summary>
public sealed record AcademicStructureView(
    IReadOnlyList<SchoolYearView> SchoolYears,
    IReadOnlyList<SubjectView> Subjects,
    IReadOnlyList<SectionView> Sections);

/// <summary>A school year with its terms (terms by start date).</summary>
public sealed record SchoolYearView(long Id, string Name, DateOnly StartsOn, DateOnly EndsOn, IReadOnlyList<TermView> Terms);

public sealed record TermView(long Id, long SchoolYearId, string Name, DateOnly StartsOn, DateOnly EndsOn, TermStatus Status, int SectionCount);

public sealed record SubjectView(long Id, string Code, string Name, int SectionCount);

/// <summary>A section with its term and subject spelled out, its teachers and how many students it has.</summary>
public sealed record SectionView(
    long Id,
    long TermId,
    string TermName,
    string SchoolYearName,
    TermStatus TermStatus,
    long SubjectId,
    string SubjectCode,
    string SubjectName,
    string Name,
    IReadOnlyList<PersonView> Teachers,
    int StudentCount);

/// <summary>A teacher or student as a roster shows them. A deactivated person keeps their rows and is shown as such.</summary>
public sealed record PersonView(long UserId, string Username, string DisplayName, UserStatus Status);
