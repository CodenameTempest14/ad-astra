# Dashboard

The teacher dashboard (F-TCH-01, P05-F01): one read-only snapshot of a teacher's own data for the landing page `/`.

- `TeacherDashboardService.GetAsync` checks `ViewOwnClasses` and `ManageAssessments` (refusals audited by the Guard), then reads:
  - the actor's sections in **active** terms (through `MyClassesService`, so the "own sections only" rule lives in one place) and their student total;
  - how many of the actor's assessments are drafts and how many are published;
  - the section windows (`AssessmentSections`) of the actor's **published** assessments that are open now (*Running*) or open later (*Upcoming*). Ended windows, Closed assessments and windows of classes in an archived term (s87, code review #2) are left out.
- `TeacherDashboardViewModel` turns a refusal into the notice, or, for a student-only account (who lands on `/` until P07), into the neutral
  placeholder (`IsStudent`, s87).
- `TeacherDashboardResults.cs` holds the records the page shows.
- Nothing is written except a Guard refusal. Submissions needing review arrive with P07 (there is no submissions table before it).
