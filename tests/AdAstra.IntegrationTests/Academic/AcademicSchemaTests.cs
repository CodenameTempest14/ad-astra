using AdAstra.Domain;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static AdAstra.IntegrationTests.Academic.AcademicTestBed;

namespace AdAstra.IntegrationTests.Academic;

/// <summary>
/// The academic tables (DATABASE.md §2.1, "keys and delete rules", s52) on a real SQLite file. Each test proves a
/// rule the DATABASE itself enforces (unique key, CHECK, foreign key, cascade), writing rows directly and bypassing
/// the service, so a service bug or a hand-edited row can't break it.
/// </summary>
[Trait("Category", "Integration")]
public sealed class AcademicSchemaTests : IDisposable
{
    private readonly AcademicTestBed _bed = new();

    public void Dispose() => _bed.Dispose();

    private T Add<T>(T entity) where T : class
    {
        using var db = (DbContext)_bed.Factory.Create();
        db.Add(entity);
        db.SaveChanges();
        return entity;
    }

    private void AddFails<T>(T entity) where T : class
    {
        using var db = (DbContext)_bed.Factory.Create();
        db.Add(entity);
        Assert.Throws<DbUpdateException>(() => db.SaveChanges());
    }

    private (SchoolYear Year, Term Term, Subject Subject, Section Section) Basic()
    {
        var year = Add(new SchoolYear { Name = "2026-2027", StartsOn = D(2026, 8, 1), EndsOn = D(2027, 5, 31) });
        var term = Add(new Term { SchoolYearId = year.Id, Name = "1st Semester", StartsOn = D(2026, 8, 1), EndsOn = D(2026, 12, 20) });
        var subject = Add(new Subject { Code = "CS101", Name = "Introduction to Programming" });
        var section = Add(new Section { TermId = term.Id, SubjectId = subject.Id, Name = "BSCS 1-A" });
        return (year, term, subject, section);
    }

    [Fact]
    public void A_whole_structure_reads_back_in_a_new_context_with_dates_and_status_intact()
    {
        var b = Basic();
        var student = _bed.AddUser("2026-0001", UserStatus.Active, Role.Student);
        var teacher = _bed.AddUser("t.reyes", UserStatus.Active, Role.Teacher);
        Add(new Enrolment { SectionId = b.Section.Id, StudentUserId = student, EnrolledUtc = T0.UtcDateTime });
        Add(new SectionTeacher { SectionId = b.Section.Id, TeacherUserId = teacher });

        using var db = _bed.Factory.Create();
        var term = db.Terms.Single();
        Assert.Equal((D(2026, 8, 1), D(2026, 12, 20), TermStatus.Active), (term.StartsOn, term.EndsOn, term.Status));
        var enrolment = db.Enrolments.Single();
        Assert.Equal(DateTimeKind.Utc, enrolment.EnrolledUtc.Kind);
        Assert.Equal(T0.UtcDateTime, enrolment.EnrolledUtc);
        Assert.Equal(teacher, db.SectionTeachers.Single().TeacherUserId);
    }

    [Fact]
    public void School_year_names_and_subject_codes_are_unique_whatever_the_letter_case()
    {
        Basic();
        AddFails(new SchoolYear { Name = "2026-2027", StartsOn = D(2026, 8, 1), EndsOn = D(2027, 5, 31) });
        AddFails(new Subject { Code = "cs101", Name = "Copy" });
    }

    [Fact]
    public void A_term_name_is_unique_inside_its_school_year_but_may_repeat_in_another()
    {
        var b = Basic();
        AddFails(new Term { SchoolYearId = b.Year.Id, Name = "1ST SEMESTER", StartsOn = D(2027, 1, 5), EndsOn = D(2027, 5, 20) });

        var next = Add(new SchoolYear { Name = "2027-2028", StartsOn = D(2027, 8, 1), EndsOn = D(2028, 5, 31) });
        Add(new Term { SchoolYearId = next.Id, Name = "1st Semester", StartsOn = D(2027, 8, 1), EndsOn = D(2027, 12, 20) });
    }

    [Fact]
    public void A_section_name_is_unique_per_term_and_subject_only()
    {
        var b = Basic();
        AddFails(new Section { TermId = b.Term.Id, SubjectId = b.Subject.Id, Name = "bscs 1-a" });

        var other = Add(new Subject { Code = "CS102", Name = "Data Structures" });
        Add(new Section { TermId = b.Term.Id, SubjectId = other.Id, Name = "BSCS 1-A" });   // same name, other subject
    }

    [Fact]
    public void Dates_must_start_before_they_end()
    {
        var b = Basic();
        AddFails(new SchoolYear { Name = "Backwards", StartsOn = D(2027, 5, 31), EndsOn = D(2026, 8, 1) });
        AddFails(new SchoolYear { Name = "One day", StartsOn = D(2026, 8, 1), EndsOn = D(2026, 8, 1) });
        AddFails(new Term { SchoolYearId = b.Year.Id, Name = "Backwards", StartsOn = D(2026, 12, 20), EndsOn = D(2026, 8, 1) });
    }

    [Fact]
    public void The_term_status_column_accepts_only_known_words()
    {
        var b = Basic();
        using var db = (DbContext)_bed.Factory.Create();
        Assert.Throws<Microsoft.Data.Sqlite.SqliteException>(() =>
            db.Database.ExecuteSql($"UPDATE Terms SET Status = 'Closed' WHERE Id = {b.Term.Id}"));
    }

    [Fact]
    public void A_term_with_sections_and_a_subject_in_use_cannot_be_deleted_by_the_database()
    {
        var b = Basic();
        using (var db = (DbContext)_bed.Factory.Create())
        {
            db.Remove(db.Set<Term>().Single());
            Assert.Throws<DbUpdateException>(() => db.SaveChanges());
        }
        using (var db = (DbContext)_bed.Factory.Create())
        {
            db.Remove(db.Set<Subject>().Single());
            Assert.Throws<DbUpdateException>(() => db.SaveChanges());
        }
        using (var db = (DbContext)_bed.Factory.Create())
        {
            db.Remove(db.Set<SchoolYear>().Single());
            Assert.Throws<DbUpdateException>(() => db.SaveChanges());
        }
        Assert.Equal(1, _bed.Count(db => db.Sections));
    }

    [Fact]
    public void Deleting_a_section_removes_its_teacher_and_enrolment_rows_but_never_the_people()
    {
        var b = Basic();
        var student = _bed.AddUser("2026-0001", UserStatus.Active, Role.Student);
        var teacher = _bed.AddUser("t.reyes", UserStatus.Active, Role.Teacher);
        Add(new Enrolment { SectionId = b.Section.Id, StudentUserId = student, EnrolledUtc = T0.UtcDateTime });
        Add(new SectionTeacher { SectionId = b.Section.Id, TeacherUserId = teacher });

        // Raw SQL delete: the database's own cascade does it, not EF's change tracker.
        using (var db = (DbContext)_bed.Factory.Create())
            db.Database.ExecuteSql($"DELETE FROM Sections WHERE Id = {b.Section.Id}");

        Assert.Equal(0, _bed.Count(db => db.Enrolments));
        Assert.Equal(0, _bed.Count(db => db.SectionTeachers));
        Assert.Equal(2, _bed.Count(db => db.Users.Where(u => u.Id == student || u.Id == teacher)));
    }

    [Fact]
    public void A_person_who_is_enrolled_or_assigned_cannot_be_deleted_by_the_database()
    {
        var b = Basic();
        var student = _bed.AddUser("2026-0001", UserStatus.Active, Role.Student);
        Add(new Enrolment { SectionId = b.Section.Id, StudentUserId = student, EnrolledUtc = T0.UtcDateTime });

        using var db = (DbContext)_bed.Factory.Create();
        Assert.Throws<Microsoft.Data.Sqlite.SqliteException>(() =>
            db.Database.ExecuteSql($"DELETE FROM Users WHERE Id = {student}"));
    }

    [Fact]
    public void An_enrolment_or_assignment_must_point_at_a_real_section_and_person()
    {
        var b = Basic();
        AddFails(new Enrolment { SectionId = b.Section.Id, StudentUserId = 999_999, EnrolledUtc = T0.UtcDateTime });
        AddFails(new SectionTeacher { SectionId = 999_999, TeacherUserId = _bed.AddUser("t.cruz", UserStatus.Active, Role.Teacher) });
    }

    [Fact]
    public void The_same_student_cannot_be_enrolled_twice_in_one_section()
    {
        var b = Basic();
        var student = _bed.AddUser("2026-0001", UserStatus.Active, Role.Student);
        Add(new Enrolment { SectionId = b.Section.Id, StudentUserId = student, EnrolledUtc = T0.UtcDateTime });
        AddFails(new Enrolment { SectionId = b.Section.Id, StudentUserId = student, EnrolledUtc = T0.UtcDateTime });
    }
}
