# Target: teacher-question-bank

Page template `teacher-question-bank` (P05-UI-07, F-TCH-03), the teacher's question bank on `/question-bank`, drawn from the
Approved Tabler search-results page (`design/templates/pages/teacher-question-bank/approved/`: a filter column on the left, result
cards on the right), inside the teacher shell (sidebar row **Question bank** active).
The `*.png` files are made by `npm run capture-targets -- teacher-question-bank`; `last-pass.json` records the latest `npm run pass`.
The HTML files were written by `node scripts/dump-specimen.mjs teacher-question-bank <states>` (s77) from the rendered specimen
(`Pages/Specimens/TeacherQuestionBankDefault.razor`), then looked at against the template; edit the HTML.

| State | Shows |
|---|---|
| `default` | seven questions (four own, three shared by other teachers), "All questions" chosen: each card with title, language and difficulty, up to three tags (+N), Ready / Not checked / No tests, the test count, whose it is, Open, Clone and (own only) Delete |
| `empty` | a new teacher with nothing of their own and nothing shared: no filter column, the empty state with New question |
| `filtered` | "My questions", Easy and the tag "loops" ticked: three cards, "3 of 4 questions" and Clear filters |
| `delete` | the delete dialog over the bank, naming the question with its language, difficulty and test count |

Approved by the agent under auto-pilot (s77); the owner reviews (see `approved.json`).

## What differs from the template (decisions, s77)

- **Words instead of photos.** A question has no picture: the card shows its title, "Language · Difficulty", tags, readiness, owner and
  actions (Open, Clone, Delete on your own) where the template has an image and an author line.
- **"Show" replaces "Category"**: All questions / My questions / Shared with me, with counts, as the template's category list.
- **Difficulty** is the template's radio group ("Rating"); **Language** is a select (five toolchains as radios would push the tags
  below the window); **Tags** are the template's check boxes (the eight most used; a question must carry every ticked tag).
- **The count line** ("7 questions", "3 of 4 questions") sits above the cards with Clear filters, where the template has "About N results";
  the page header (Teaching / Question bank, New question) replaces the template's "Search results" title.
- **Fixed widths:** 15 rem filter column, 1.5 rem gap, three 16 rem x 12.5 rem cards with 0.75 rem gaps (66 rem in all, as the question
  editor and the preview).
