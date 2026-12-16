# DATABASE — Ad Astra data model

> P04-OPEN-06 (s37). Written **before** the first Phase 4 migration, as MASTER-PLAN §11 asks. Phase 4 tables
> are designed in detail; Phase 5–7 entities are **concepts** (names, keys, relationships). Their columns
> are decided in their own phase. P04-CLOSE-04 brings this file up to date with what was really built.

## 1. Ground rules
- **One database, on the host** (D-008): `%LOCALAPPDATA%\AdAstra\adastra.db` (`AppPaths.DatabaseFile`), SQLite, EF Core 10, WAL mode, foreign keys on (D-027).
- **Every change goes through a migration** (`dotnet ef migrations add`). Each new migration is tested on a database made by the previous migration that already holds data, not only on an empty file.
- **Screens never touch the database.** Application services do, through one short-lived context per operation (plan decision 2). EF sends every value as a parameter.
- **Times are UTC** and come from `TimeProvider` (D-030). Columns end in `Utc`.
- **Ids** are `long` (SQLite INTEGER PRIMARY KEY), except where a natural key is clearer (`SchemaInfo.Key`, `SystemSettings.Key`).
- **Nothing a student or teacher made is hard-deleted by normal use.** People are *deactivated*, terms are *archived or deleted on purpose* (D-016, with a backup first, F-ADM-17).
- **No passwords, hashes, reset values or hidden test data in `AuditEvents`, `AppEvents` or the log files.**

## 2. Entity-relationship diagram

### 2.1 Phase 4 (built this phase)

```mermaid
erDiagram
    Users ||--o{ UserRoles : "has"
    Users ||--o{ AuditEvents : "acted (nullable)"
    Users ||--o{ SectionTeachers : "teaches"
    Users ||--o{ Enrolments : "is enrolled"
    SchoolYears ||--o{ Terms : "contains"
    Terms ||--o{ Sections : "runs"
    Subjects ||--o{ Sections : "is taught as"
    Sections ||--o{ SectionTeachers : "has"
    Sections ||--o{ Enrolments : "has"

    Users {
        long Id PK
        string Username UK "case-insensitive (NOCASE); students: student number"
        string DisplayName
        string PasswordHash "PBKDF2-SHA256$iter$salt$hash (D-037)"
        bool MustChangePassword "true after create or reset"
        string Status "Active | Deactivated"
        int FailedSignIns
        datetime LockedUntilUtc "null = not locked"
        datetime CreatedUtc
        datetime LastSignInUtc
        string ThemeId "null = default theme (P04-09, F-PLT-05)"
    }
    UserRoles {
        long UserId PK,FK
        string Role PK "Student | Teacher | Administrator"
    }
    AuditEvents {
        long Id PK
        datetime OccurredUtc
        long ActorUserId FK "null = the system or nobody signed in"
        string Action "SignIn, SignInFailed, AccountCreated, PasswordReset, Refused, ..."
        string TargetType
        string TargetId
        string Outcome "Succeeded | Refused | Failed"
        string Details "short, never a secret"
    }
    SchoolYears {
        long Id PK
        string Name UK "2026-2027"
        date StartsOn
        date EndsOn
    }
    Terms {
        long Id PK
        long SchoolYearId FK
        string Name "1st Semester"
        date StartsOn
        date EndsOn
        string Status "Active | Archived"
    }
    Subjects {
        long Id PK
        string Code UK "CS101"
        string Name
    }
    Sections {
        long Id PK
        long TermId FK
        long SubjectId FK
        string Name "BSCS 1-A; unique per term + subject"
    }
    SectionTeachers {
        long SectionId PK,FK
        long TeacherUserId PK,FK
    }
    Enrolments {
        long SectionId PK,FK
        long StudentUserId PK,FK
        datetime EnrolledUtc
    }
    SystemSettings {
        string Key PK "SchoolName, MinPasswordLength, LockoutThreshold, BackupTime, ..."
        string Value "typed by the service that owns the key"
    }
    SchemaInfo {
        string Key PK "exists since Initial"
        string Value
    }
    AppEvents {
        long Id PK "exists since Initial; app-level events"
    }
```

**Built so far (s39, migration `Accounts`):** `Users`, `UserRoles`, `AuditEvents`, `SystemSettings`. The academic-structure tables came with F-ADM-04 in their own migration. **No `BackupRecords` table (decided s59, P04-F04):** the backup folder is the history. A table inside the database would be rolled back by every restore and would then disagree with the files that are really there (backups made after the restored one would vanish from it while their files stay); files copied in or deleted by hand would also be missed. The file name carries what the table would have held: the UTC time, the kind (`adastra-<stamp>.db` manual, `-scheduled` daily, `-before-restore` safety copy), and the size comes from the file. Who made a backup is in `AuditEvents` (`BackupCreated`, no actor = scheduled). Each copy is checked with `integrity_check` before it gets its name, so a listed file passed the check when it was made. `NOCASE` folds only the ASCII letters A–Z: `ÑINO` and `ñino` count as different usernames. That is acceptable for usernames and student numbers, which use ASCII, and the account service refuses any other username character (owner, s39: only A–Z/a–z, digits and `.` `_` `-`).

Rules the database itself enforces: the primary and unique keys above; foreign keys (no cascade delete from `Users`, which are deactivated instead); `CHECK` constraints on the `Status`, `Role`, `Kind` and `Outcome` values. Rules only the services can enforce (because they span rows): a user's role combination is Student alone, Teacher, or Teacher + Administrator (D-007); the last active administrator can't be deactivated or lose the role; only Students are enrolled, and only Teachers are assigned to sections.

#### Academic structure: keys and delete rules (F-ADM-04, written s52 before the migration)
| Table | Keys and checks (database) | Delete |
|---|---|---|
| `SchoolYears` | `Name` unique, NOCASE, ≤ 50; CHECK `StartsOn < EndsOn` (ISO `yyyy-MM-dd` text compares in date order) | only while it has no terms (FK from `Terms` is RESTRICT) |
| `Terms` | FK `SchoolYearId`; (`SchoolYearId`, `Name` NOCASE) unique; CHECK `StartsOn < EndsOn`; CHECK `Status IN ('Active','Archived')` | only while it has no sections (RESTRICT). A term with sections is **archived** instead. Deleting a whole term with its contents is D-016 / F-ADM-17 work, not P4. |
| `Subjects` | `Code` unique, NOCASE, ≤ 20; `Name` ≤ 200 | only while no section uses it (RESTRICT) |
| `Sections` | FK `TermId`, FK `SubjectId`; (`TermId`, `SubjectId`, `Name` NOCASE) unique | allowed while its term is active; its `SectionTeachers` and `Enrolments` rows go with it (CASCADE from `Sections` only; the audit row records how many). From P5 on, a section that received an assessment is refused (the P5 FK will be RESTRICT). |
| `SectionTeachers` | PK (`SectionId`, `TeacherUserId`); FK to `Users` RESTRICT | removing a teacher from a section deletes the row |
| `Enrolments` | PK (`SectionId`, `StudentUserId`); FK to `Users` RESTRICT; `EnrolledUtc` | un-enrolling deletes the row (P7 attempts keep their own student and assessment keys) |

Service rules (span rows, so not in the database): a term's dates lie inside its school year, and a school year's dates can't change so that a term falls outside; an **archived** term is read-only (no new sections; no rename, delete, assign or enrol in its sections) until it is made active again; only an **active Teacher** is assigned and only an **active Student** is enrolled (a deactivated person keeps the rows they already have); assigning or enrolling someone already there is a no-op, not an error. Every change needs `ManageAcademicStructure` and writes one `AuditEvents` row (`TargetType` = the table's singular name). Names and codes are trimmed; empty is refused.

#### Integrity, checked as a whole (P04-22, s60)
`DatabaseIntegrityAcceptanceTests` (`tests/AdAstra.IntegrationTests/Acceptance/`) pins the rules above in the real file:
- **The 9 foreign keys and their delete rules:** CASCADE only from `Sections` to its `SectionTeachers` and `Enrolments`; everything else RESTRICT.
- **The 5 unique indexes and the 6 named CHECKs.**
- **`PRAGMA foreign_keys` = 1** on the app's connections.

After every kind of P4 write (deletes, the cascade, an import, a restore), `integrity_check` is ok and `foreign_key_check` is empty on the live file and on every backup. A write of several rows that fails part-way (an import, a new section with its audit row, a section delete with its cascade) leaves nothing behind. The tests plant the failure with a test-only trigger.

### 2.2 Later phases (concepts only)

```mermaid
erDiagram
    Users ||--o{ Questions : "owns (teacher)"
    Questions ||--o{ TestCases : "has"
    Users ||--o{ Assessments : "owns (teacher)"
    Assessments ||--o{ AssessmentQuestions : "includes"
    Questions ||--o{ AssessmentQuestions : "used in"
    Assessments ||--o{ AssessmentSections : "assigned to"
    Sections ||--o{ AssessmentSections : "receives"
    Assessments ||--o{ Accommodations : "allows"
    Users ||--o{ Accommodations : "for student"
    Assessments ||--o{ Attempts : "taken as"
    Users ||--o{ Attempts : "student"
    Attempts ||--o{ Submissions : "contains"
    AssessmentQuestions ||--o{ Submissions : "answers"
    Submissions ||--o{ SubmissionResults : "graded by"
    AssessmentTestCases ||--o{ SubmissionResults : "checked"
```
(The P4 concept names `AssessmentAttempts` and `TestResults` were built in s91 as `Attempts` and `SubmissionResults`; results point at the **frozen** tests, D-044, not the bank's `TestCases`. Details in §2.3.)

| Entity | Phase | Purpose (MASTER-PLAN §11) | Notes for its phase |
|---|---|---|---|
| Questions | P5 | statement (markdown), starter code, language, owner, shared flag | F-TCH-03 question bank |
| TestCases | P5 | input, expected output, **hidden** flag, comparison policy (`OutputComparer`), weight (D-012) | hidden rows never leave the host (D-008, §9.4) |
| Assessments | P5 | title, instructions, mode (Practice / Assignment / Exam), status (Draft / Published / Closed), owner | F-TCH-08 |
| AssessmentQuestions | P5 | order and points of a question inside an assessment | **decided D-044, schema built s65:** publish freezes a copy: `Frozen*` columns on `AssessmentQuestions` and the tests in `AssessmentTestCases` (filled by P05-04, s68: one transaction, Draft re-checked inside it); a bank question used by an assessment cannot be deleted (RESTRICT). **Decimal columns** (`PenaltyPercent`, `Points`, `Weight`) are stored as TEXT by EF Core, so their CHECKs compare `CAST(… AS REAL)` (s68 finding: a plain `<= 100` compared text and refused 5 %) |
| AssessmentSections | P5 | which classes get it, open/close window, time limit (F-TCH-09) | **written by `AssessmentService.SetScheduleAsync` (s79):** the whole list replaced in one transaction; own sections only; a class in an archived term, or one already given that the administrator has since moved to another teacher (s87), kept but not added or changed ("unchanged" = to the minute, and a kept row keeps its exact stored times, s87); editable while Draft or Published, not Closed. A section with a row cannot be deleted (RESTRICT; `DeleteSectionAsync` answers NotEmpty) |
| Accommodations | P5 | per-student extra time or own window (F-TCH-10) | |
| Attempts | **P6 schema (s91)**, P7 rules | student, assessment, `StartedUtc`, `DeadlineUtc` (persisted, §10 reliability), status | see §2.3; final score left for P7 (a nullable column is a cheap `ADD COLUMN`) |
| Submissions | **P6 schema (s91)**, P7 rules | source code, time, attempt, question, grading status, score | see §2.3: duplicate submit = same idempotency key in the same attempt, one row |
| SubmissionResults | **P6 schema (s91)** | per-test outcome (`ExecutionOutcome`) and verdict (`TestVerdict`) | `InternalError` → `NotGraded`: the app's fault, not scored as a fail (P03-14) |

### 2.3 Phase 6: classroom network (built s91, migration `ClassroomNetwork`)

Minimal persistence for the host (D-047, D-048; plan Q-A): P6 writes these rows, P7 builds the attempt rules on them. Every time comes from the **host's** `TimeProvider`; a lab PC's clock is never stored. The rules that two racing requests could break are enforced by the database (unique index or CHECK), not only by a service. Proven by `NetworkMigrationTests` and 32 mutations of the migration.

| Table | Columns | Database rules |
|---|---|---|
| `LabPcs` | `Name` (64, NOCASE), `RegisteredUtc`, `LastSeenUtc?`, `IsBlocked` | `Name` unique, letter case ignored |
| `ClientSessions` | `UserId`, `LabPcId`, `TokenHash` (SHA-256 hex), `CreatedUtc`, `LastUsedUtc`, `ExpiresUtc`, `EndedUtc?` | `TokenHash` unique and exactly 64 characters; `ExpiresUtc > CreatedUtc`. The token itself is never stored. |
| `Attempts` | `AssessmentId`, `StudentUserId`, `StartedUtc`, `DeadlineUtc?`, `Status` (`InProgress` / `Finished` / `TimedOut`), `FinishedUtc?`, `DraftKey` (BLOB, 32 random bytes made at start; s103, migration `AttemptDraftKey`: plain `ADD COLUMN`, earlier rows filled with `randomblob(32)`; sent only to the attempt's student, D-048) | **one attempt per student and assessment** (unique pair: two racing starts make one row, the second resumes it); `DeadlineUtc > StartedUtc`; `FinishedUtc` set exactly when the status leaves `InProgress`, and not before the start |
| `Drafts` | key (`AttemptId`, `AssessmentQuestionId`), `Code`, `SavedUtc` | one draft per question per attempt (overwritten) |
| `Submissions` | `AttemptId`, `AssessmentQuestionId`, `Number`, `Code`, `IdempotencyKey`, `ReceivedUtc`, `Status` (`Queued` / `Grading` / `Graded`), `GradedUtc?`, `Score?` | **(`AttemptId`, `IdempotencyKey`) unique**: a re-sent submission finds the first; the key is scoped to the attempt, so another student's key neither collides nor tells anything. (`AttemptId`, `AssessmentQuestionId`, `Number`) unique, `Number >= 1`. `GradedUtc` and `Score` set exactly when `Graded`; `Score >= 0` compared as a number. Index on `Status` for the grading worker. |
| `SubmissionResults` | `SubmissionId`, `AssessmentTestCaseId`, `Outcome`, `Verdict` | one result per submission and frozen test; `Outcome` and `Verdict` fenced by CHECKs built from the engine's enums |

**Delete rules.** An attempt's drafts and submissions, and a submission's results, go with it (CASCADE). Attempts are removed only by a deliberate term delete (D-016, F-ADM-17). Everything the new rows point at is RESTRICT, so student work blocks the delete of its assessment, frozen question, frozen test or student, and a session blocks the delete of its lab PC and student.

**Left for later on purpose** (each is a nullable `ADD COLUMN` or a new index, cheap in SQLite): an attempt's final score (P7), program output per result (teacher review), `LastSeenUtc` writes and lab-PC registration rules (security core, plan step 4), the code size limit (a service rule, with the API). **Expensive to change later:** the status word lists and the time CHECKs (changing a CHECK rebuilds the table).

## 3. Workflow walkthroughs
Each walk names the rows written and the rule that protects them. **(P4)** = built this phase.

1. **First start (P4, D-038).** `DatabaseInitializer` migrates. `Users` is empty → the login page shows "Create the administrator account". One transaction inserts `Users` (Teacher + Administrator in `UserRoles`) and `AuditEvents(AccountCreated)`. From then on the first-run state can't be reached, because the service refuses it when any user exists.
2. **Sign in (P4).** Look up `Users` by username (NOCASE). Not found, deactivated, locked or wrong password → the same generic message (OWASP; D-042: a locked account too, plus an "ask your teacher" hint after repeated failures). A wrong password adds 1 to `FailedSignIns`; reaching the threshold sets `LockedUntilUtc`. Success sets `FailedSignIns = 0` and `LastSignInUtc`, redoes a weaker hash (D-037), writes `AuditEvents(SignIn)`, and puts the `Actor` into `ICurrentSession`. `MustChangePassword` → the change-password dialog comes first.
3. **Admin resets a password (P4, P04-23 trace).** `Guard.Require(actor, ManageAccounts)` → new hash, `MustChangePassword = true`, `FailedSignIns = 0`, `LockedUntilUtc = null`, plus `AuditEvents(PasswordReset, target = user id)` in one `SaveChanges`. The new password appears only in the dialog, never in a row or a log.
4. **Import a class list (P4, F-ADM-03).** Read the file (CSV parser / ClosedXML) → a **preview** with an error per row; nothing is saved. On confirm, one transaction creates the missing `Users` (Student) and the `Enrolments` for the chosen section, plus one `AuditEvents(Imported, n rows)`. Any failure rolls everything back.
   *Decided s54 (owner):* **columns** = student number (becomes the username) + name, or last name + first name (other columns ignored; the header row is found in the first 10 rows; the section is chosen on screen, not in the file). **Rows:** an empty number or name, a number that is not a valid username, a repeat of an earlier row (letter case ignored), or an existing account that is not an active Student (teacher, administrator, deactivated) is an **error row**: shown in red, **skipped**, never touched. An existing active Student is only enrolled (no new account, no password change, name not overwritten); already enrolled = no change. **Confirm** re-reads the same rows against the database inside the one transaction (the preview may be minutes old), skips error rows, creates the new `Users` (Student, `MustChangePassword`, temporary password hashed like every other), enrols new and existing students, and writes **one** `AuditEvents(Imported, target Section, "n created, m enrolled, k skipped")`. The temporary passwords are returned **once** to the screen for a one-time list (print on request) and are never stored, audited or logged. A closed (archived) term refuses the import. Limits: 2000 data rows, 5 MB; `.xlsx` and `.csv` only (`.xls` is refused with "save it as .xlsx or .csv").
5. **Backup and restore (P4, F-ADM-10).** Backup: `BackupDatabase` to a `.partial` file → `integrity_check` on the copy → renamed to `adastra-<UTC stamp>.db` → `AuditEvents(BackupCreated)`. **Daily (s59):** while the app is open a backup is made a day after the last one (manual or scheduled; a safety copy does not count), named `-scheduled`, audited without an actor; if the last one is a day old or more (or there is none) it runs at start; a failure is retried after an hour. One lock keeps a backup and a restore apart. Restore: check the file (integrity, migration history, not newer than this app) → safety copy `-before-restore` of the current database → release all connections → swap the file → migrate → sign out → `AuditEvents(BackupRestored)` in the restored database. The history is the folder (no `BackupRecords` table, see above).
6. **Create a question (P5).** Teacher → `Questions` + `TestCases`. The reference-solution check (F-TCH-05) runs the engine; nothing is saved as "ready" until every test passes.
7. **Publish an assessment (P5).** Draft → Published; `AssessmentSections` rows (window, time limit) are set before or after publishing (s79), not by the publish itself. Freezes question copies here (D-044, see 2.2).
8. **Start an attempt (P7).** Student in an enrolled section, inside the window → `Attempts` with `StartedUtc` and `DeadlineUtc` (+ accommodation) stored at once. The timer reads these, not a UI countdown (§10). **Built in s95 (P6, `AttemptService.StartAsync`, `POST /api/attempts`):** the window is the student's own (`StudentWindows`, the same rule as "my assessments"); `StartedUtc` = the host's clock; `DeadlineUtc` = the earlier of start + own limit and own closing time (NULL if neither); both written once with one `StartAttempt` audit row in one transaction. A second start resumes the row as stored (a later schedule or accommodation change does not move it); a resume at or after the deadline, of a finished attempt or of a Closed assessment is refused. Two racing starts: the unique pair refuses the second insert, which then reads the first row. **Drafts, s96 (`AttemptService.SaveDraftAsync`, `PUT /api/drafts`):** one `Drafts` row per (attempt, frozen question), overwritten with `SavedUtc` = the host's clock; only into the student's own running attempt (stored deadline); an `UPDATE` first, an insert if there was no row, and an `UPDATE` again if a parallel save inserted it first. No audit row per save.
9. **Submit code (P7).** `Submissions` row first (status Queued), then the run through the single `ConcurrencyLimitedExecutor` (D-036), then `SubmissionResults`. A duplicate submit (same key, same attempt) reuses the row. If the app closes mid-run, the row stays Queued and is re-run on start (P8 recovery). **Receiving built in s97 (P6, `AttemptService.SubmitAsync`, `POST /api/submissions`; grading is P06-10):** only into the student's own attempt; a key already in `(AttemptId, IdempotencyKey)` returns that row's receipt before any other check (same question and code, else refused); otherwise only while running; `Number` = the attempt's rows for that question + 1, checked against the frozen `MaxSubmissions`; the row (Queued, `ReceivedUtc` = the host's clock) and its `Submit` audit row in one transaction. An insert refused by either unique index reads again (at most 10 rounds): the winner's receipt, the next number or the limit.
10. **Calculate a score (P7).** `ScoreCalculator` (D-012) over `SubmissionResults` → attempt final score. Timer expiry auto-submits the saved code (D-013).
11. **Reopen a previous result (P7/P8).** Read the attempt with its submissions and results. Hidden test inputs and expected outputs are never sent to the student; only the summary that F-TCH-13 allows.

## 4. Deletion and retention
- **Users:** deactivated, never deleted (their attempts and audit rows keep pointing at them).
- **Terms:** archived; deleting a term (D-016) is an administrator action that needs a verified recent backup or an explicit skip (F-ADM-17, later). It removes that term's sections, enrolments and (later) attempts in one transaction.
- **Audit events:** kept; the retention rule comes with F-ADM-12/13.
- **Backups:** files in `DataFolder\backups\`; how many to keep is a System Setting (default: keep the last 14 scheduled backups and every manual one). **Built instead (s59, owner: "the most optimized alternative"):** grandfather-father-son as restic applies it (`BackupRetention`): keep the newest scheduled backup of each of the last 7 days, 4 ISO weeks and 12 months that have one. That is at most 23 files covering about a year, and weeks with the app closed never empty the history. Only `-scheduled` files are deleted, only right after a scheduled backup succeeded, with one `AuditEvents(BackupsPruned, "deleted n old scheduled backups")`. Manual backups and safety copies are never deleted. The counts are constants for now; making them a System Setting belongs to the deferred P04-F05b.
