# Pages

Routable screens (`@page`). `SectionPage.razor` is the placeholder behind the five sidebar routes (Dashboard, Assessments, Question bank, Gradebook, Clarifications) until each real page exists. `VisualSpecimen.razor` is the visual-test-only route `/visual/{id}/{state}` that `npm run pass` screenshots (UI-GATE); `DevEditor.razor` is a visual-test-only page that app-smoke uses to check Monaco; `DevComponents.razor` (`/dev/components`, s11) is a visual-test-only page with buttons for toasts, the modal, plus a spinner, skeleton and alert, so app-smoke can check them. `Toolchains.razor` (`/toolchains`, s12) lists the five languages found on this PC; it has no sidebar row (`NavCatalog.FindPage` gives it a breadcrumb). Product pages arrive in later phases, one per approved template.
 `Login.razor` (`/login`, no shell) is the sign-in page (P04-UI-02); it only binds `LoginViewModel` to `LoginPanel`.

`FirstRun.razor` (`/first-run`, no shell) creates the first administrator when the database holds no account (P04-UI-02b, D-038); it only binds `FirstRunViewModel` to `FirstRunPanel`. `Specimens/SharedLoginFirstRun.razor` is its UI-GATE specimen. The start-up gate that sends people here, to `/login` or home is `../SessionGate.razor` (P04-UI-02c).

`BackupRestore.razor` (`/backup`, administrators; P04-UI-04) makes a backup and restores one; it only binds `BackupRestoreViewModel` to `BackupListTable` and `RestoreConfirmDialog` (`../Components/Backup/`). `Specimens/TeacherBackupRestoreDefault.razor` is its UI-GATE specimen (7 states).

`AcademicStructure.razor` (`/academic`, administrators; P04-UI-05) shows school years and terms, subjects, and sections with their teachers and students in three tabs; it only binds `AcademicStructureViewModel` to the components in `../Components/Academic/`. `Specimens/AdminAcademicStructureDefault.razor` is its UI-GATE specimen (10 states).

`ClassImport.razor` (`/import`, administrators; P04-UI-06) imports a class list (.csv / .txt / .xlsx) into a section in three steps; reached from the Sections tab of `/academic` (no sidebar row; `NavCatalog` lists it as a hidden page for the breadcrumb). It binds `ClassImportViewModel` to `../Components/Import/ClassImportWizard.razor`; `Specimens/AdminClassImportDefault.razor` is its UI-GATE specimen (4 states).
