# Target: teacher-dashboard

Page template `teacher-dashboard` (P05-UI-02, F-TCH-01), the landing page `/` for teachers and administrators, drawn from the Approved
Tabler dashboard (a welcome card with two small figures, KPI cards beside it, table cards below) inside the teacher shell (sidebar row
**Dashboard** active). The `*.png` files are made by `npm run capture-targets -- teacher-dashboard`; `last-pass.json` records the latest
`npm run pass`. The HTML files were taken from the rendered specimen (`Pages/Specimens/TeacherDashboardDefault.razor`, dumped from the real
app in visual-test mode, logo path fixed, `_bl_` attributes and Blazor comments removed), then looked at against the template; edit the HTML.

| State | Shows |
|---|---|
| `default` | three classes (93 students), 2 drafts and 4 published, two windows open now (one with a closing time, one without) and one upcoming |
| `empty` | a new teacher: no assessments, no classes, both tables as empty states |
| `student` | a student-only account (s87): the neutral placeholder card instead of the dashboard (code review #1, owner approved) |

Approved by the agent under auto-pilot (s72; `student` s87); the owner reviews (see `approved.json`).

## What differs from the template (decisions, s72)

- **No charts, no illustration, no "New view / Create report" buttons** (the manifest says "fewer charts"; nothing on this page needs one).
- The KPI cards are **My classes** and **To review**. *To review* says "None yet" without a number: there are no submissions before the
  student workspace (P07), which will wire a real count.
- The two tables are the data-table template's markup with `table-layout: fixed` and rem columns (s56 lesson), not the `DataTable`
  component (which has percentage-free but automatic column widths).
- Times are shown in the PC's time zone; the specimen uses UTC so the pass is the same on every PC.
- Fixed widths: 33 rem welcome card, 16 rem KPI cards, 43 rem and 23 rem table cards (67 rem in all, with 1 rem gaps).
