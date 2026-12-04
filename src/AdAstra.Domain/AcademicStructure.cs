namespace AdAstra.Domain;

// F-ADM-04 (P04-F03): the academic structure tables (documentation/DATABASE.md §2.1, "keys and delete rules", s52).
// Plain classes: keys, lengths, CHECKs, collation and delete behaviour are mapped in AdAstraDbContext; the rules that
// span rows (term inside its year, archived term read-only, only active teachers/students) live in the service.

/// <summary>Whether a term can still change. An archived term is kept, read-only (DATABASE.md §4).</summary>
public enum TermStatus
{
    Active,
    Archived,
}

/// <summary>A school year such as 2026-2027. Deleted only while it holds no terms.</summary>
public sealed class SchoolYear
{
    public long Id { get; set; }

    /// <summary>Unique regardless of letter case.</summary>
    public required string Name { get; set; }

    public DateOnly StartsOn { get; set; }
    public DateOnly EndsOn { get; set; }
}

/// <summary>A term inside a school year (1st Semester). Its dates lie inside the year (service rule).</summary>
public sealed class Term
{
    public long Id { get; set; }
    public long SchoolYearId { get; set; }

    /// <summary>Unique inside its school year regardless of letter case.</summary>
    public required string Name { get; set; }

    public DateOnly StartsOn { get; set; }
    public DateOnly EndsOn { get; set; }
    public TermStatus Status { get; set; } = TermStatus.Active;
}

/// <summary>A subject (CS101 Introduction to Programming). Deleted only while no section uses it.</summary>
public sealed class Subject
{
    public long Id { get; set; }

    /// <summary>Unique regardless of letter case.</summary>
    public required string Code { get; set; }

    public required string Name { get; set; }
}

/// <summary>A class: one subject taught in one term under a name (BSCS 1-A), unique per term and subject.</summary>
public sealed class Section
{
    public long Id { get; set; }
    public long TermId { get; set; }
    public long SubjectId { get; set; }
    public required string Name { get; set; }
}

/// <summary>A teacher assigned to a section. Goes with the section when it is deleted; never deletes the person.</summary>
public sealed class SectionTeacher
{
    public long SectionId { get; set; }
    public long TeacherUserId { get; set; }
}

/// <summary>A student enrolled in a section. Goes with the section when it is deleted; never deletes the person.</summary>
public sealed class Enrolment
{
    public long SectionId { get; set; }
    public long StudentUserId { get; set; }
    public DateTime EnrolledUtc { get; set; }
}
