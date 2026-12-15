# AdAstra.Domain

Core concepts and rules with no I/O: entities (accounts, academic structure, later assessments and attempts), assessment settings, attempt states, scoring policy, test-case visibility. Most test-first unit tests target this project.

**Layer rule (P04-05, MASTER-PLAN §8):** references no other project and no package (no EF Core, no SQLite, no UI). Checked by `tests/AdAstra.UnitTests/SolutionWiringTests.cs`. Table mapping for these classes lives in `AdAstra.Infrastructure/Database/AdAstraDbContext.cs`.

- `SystemRecords.cs` — `SchemaInfo`, `AppEvent` (moved from Infrastructure in s38).
- `Accounts.cs` — `User`, `UserRole`, `AuditEvent`, `SystemSetting` and the enums `Role`, `UserStatus`, `AuditOutcome` (P04-01, s39; tables in migration `Accounts`).
- `AcademicStructure.cs` — `SchoolYear`, `Term` (+ `TermStatus`), `Subject`, `Section`, `SectionTeacher`, `Enrolment` (F-ADM-04, s52; tables in migration `AcademicStructure`; keys and delete rules in DATABASE.md §2.1).
- `Assessments.cs` — `Question`, `TestCase`, `Assessment`, `AssessmentQuestion`, `AssessmentTestCase`, `AssessmentSection`, `Accommodation` and their enums (P05-01, s65; migrations `Assessments`, `AssessmentRunLimit`).
- `Network.cs` — `LabPc`, `ClientSession`, `Attempt` (+ `AttemptStatus`), `Draft`, `Submission` (+ `SubmissionStatus`), `SubmissionResult` (P6 plan step 3, s91; migration `ClassroomNetwork`; rules in DATABASE.md §2.3).
