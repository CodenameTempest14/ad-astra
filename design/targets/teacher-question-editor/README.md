# Target: teacher-question-editor

Page template `teacher-question-editor` (P05-UI-05), writing a question on `/question-bank/new` and `/question-bank/{id}`, drawn from the
Approved Tabler form page (one card holding a form) and the authored `problem-statement-editor`, `starter-code-editor`, `test-case-table`
and `comparison-policy-panel` wireframes, inside the teacher shell (sidebar row **Question bank** active).
The `*.png` files are made by `npm run capture-targets -- teacher-question-editor`; `last-pass.json` records the latest `npm run pass`.
The HTML files were written by `node scripts/dump-specimen.mjs teacher-question-editor <states>` (s75) from the rendered specimen
(`Pages/Specimens/TeacherQuestionEditorDefault.razor`), then looked at against the templates; edit the HTML.

| State | Shows |
|---|---|
| `new` | an empty new question: Details tab (title, tags, share switch, difficulty, scoring), "No tests" badge |
| `default` | a saved question's Details: filled fields, shared, Medium, partial credit, "Not checked" badge, "Test cases 4" tab |
| `invalid` | a new question saved with no title: the page message, the title message, the Details tab marked |
| `statement` | the Statement tab, Write: the Markdown in a monospace box, the character count, the Markdown hint |
| `preview` | the Statement tab, Preview: the same statement as students see it (StatementRenderer's safe HTML) |
| `code` | the Code tab: Language, Starter code / Reference solution ("Teacher only"), the starter code in Monaco (P05-06) |
| `tests` | the Test cases tab after a check that failed test 3: the three actions, the result with the failed test, four tests (two hidden), counts and total weight |
| `test-dialog` | the dialog editing test 3: input, expected output, weight, visibility, the comparison panel with numeric tolerance and its two tolerances |

Approved by the agent under auto-pilot (s75); the owner reviews (see `approved.json`).

## What differs from the templates (decisions, s75)

- **One wide card with four tabs** (Details, Statement, Code, Test cases; `AppTabs`, s71) instead of one long form: each part fits the
  1366x768 window the pass compares (s74 lesson). After a refused save the first tab with a message opens and carries an alert icon.
- **The save bar is in the page header** (Back, Discard changes, Save question), as in the assessment editor (s74).
- **Statement:** Write / Preview as a segmented control; no formatting toolbar (B / I / code / list / H): Markdown is typed. The preview
  is the service's own rendering, so what the teacher sees is what students will see.
- **Code:** one Monaco editor that shows either the starter code or the reference solution (the wireframe's two tabs); no
  "Reset to blank" and no separate "Save code": everything is saved with Save question.
- **Comparison per test.** The service stores the comparison rule per test, so the comparison panel sits in the test dialog, and the
  table shows each test's rule. No "case sensitive" switch: the engine has no such rule.
- **Visibility badges** use the theme's primary / secondary tints (semantic colours only, D-020), not the wireframe's purple.
- **Monaco in a static target.** The pass changes the page theme by attribute only, so Monaco keeps the colours it started with in the
  app and in the target alike; that Monaco follows the chosen theme is checked by app-smoke on `/dev/editor`.
- Fixed rem widths (66 rem card; table-layout fixed), every sentence one string (s56/s57 lessons).
