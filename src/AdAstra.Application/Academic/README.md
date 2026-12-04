# src/AdAstra.Application/Academic

Academic structure (Phase 4, F-ADM-04 / P04-F03): school years, terms, subjects, sections, teacher assignment and enrolment.

- `AcademicStructureService.cs` — every method needs `Permission.ManageAcademicStructure`; holds the rules that span rows (term inside its school year, archived term read-only, only active teachers/students, used items not deleted, repeats are no-ops) and writes one audit row per change. Keys and delete rules: `documentation/DATABASE.md` §2.1.
- `AcademicResults.cs` — `AcademicError`, `AcademicResult`, and the read models (`AcademicStructureView`, `SchoolYearView`, `TermView`, `SubjectView`, `SectionView`, `PersonView`) the screen shows.
