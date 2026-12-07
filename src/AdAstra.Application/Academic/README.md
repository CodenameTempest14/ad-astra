# src/AdAstra.Application/Academic

Academic structure (Phase 4, F-ADM-04 / P04-F03): school years, terms, subjects, sections, teacher assignment and enrolment.

- `AcademicStructureService.cs` — every method needs `Permission.ManageAcademicStructure`; holds the rules that span rows (term inside its school year, archived term read-only, only active teachers/students, used items not deleted, repeats are no-ops) and writes one audit row per change. Keys and delete rules: `documentation/DATABASE.md` §2.1.
- `AcademicResults.cs` — `AcademicError`, `AcademicResult`, and the read models (`AcademicStructureView`, `SchoolYearView`, `TermView`, `SubjectView`, `SectionView`, `PersonView`) the screen shows.
- `MyClassesService.cs` — F-TCH-02 / P04-F06 (service only until P5, D-040): a teacher's own sections and their rosters. Needs `Permission.ViewOwnClasses`; a roster of a section the actor is not assigned to (or that does not exist) is refused and audited. Read-only.
