# Dashboard tests

`TeacherDashboardServiceTests` (P05-F01, F-TCH-01) runs `TeacherDashboardService` against a real SQLite file made by the normal
start-up path (`AcademicTestBed`). The first test is the acceptance test: only the teacher's own active-term classes and own
assessments, the right counts, and only the windows open now or later. Windows are written straight into `AssessmentSections`
(no service sets them before F07 scheduling). Placeholder names only.
