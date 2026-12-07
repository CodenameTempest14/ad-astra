# Dashboard components

- `TeacherDashboardView.razor` — template `teacher-dashboard` (P05-UI-02, F-TCH-01). Shows a `TeacherDashboard` snapshot: a welcome card
  (greeting, assessment counts, *Open now* / *Upcoming* figures), the *My classes* and *To review* cards, then the *Open and upcoming*
  and *My classes* tables, each with an empty state. Fixed rem widths and one-string sentences (s56/s57 lessons). The words come from
  `AdAstra.Application.Dashboard.DashboardText` (unit-tested). Used by `Pages/TeacherDashboard.razor` (real data) and the
  `teacher-dashboard` specimen (fixed data).
- *To review* says "None yet": there are no submissions before the student workspace (P07), which will wire a real count here.
