# tests/AdAstra.IntegrationTests/Academic

Academic structure (F-ADM-04, P04-F03 / P04-UI-05) against a real SQLite file. Each test class makes its own database in a temp folder. Placeholder names only.

- `AcademicTestBed.cs` — shared set-up: a database made by the normal start-up path, the service, helpers to add accounts and a basic year/term/subject/section.
- `AcademicStructureAcceptanceTests.cs` — the F-ADM-04 acceptance test, written first: an administrator builds a term, assigns a teacher, enrols students, and it survives a restart; teachers, students and nobody are refused every change.
- `AcademicSchemaTests.cs` — rules the database itself enforces (unique names regardless of case, date CHECKs, status CHECK, RESTRICT and the section cascade), writing rows directly.
- `AcademicStructureServiceTests.cs` — rules only the service can enforce (DATABASE.md §2.1 "keys and delete rules"): dates inside the school year, duplicates, deletes of used items, archived terms read-only, only active teachers/students, no-op repeats, audit rows.
