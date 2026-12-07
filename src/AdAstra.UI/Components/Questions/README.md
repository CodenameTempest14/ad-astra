# Questions

Components of the question editor (`teacher-question-editor`, P05-UI-05). They show what they are given and raise events: the real
page (`Pages/QuestionEditor.razor`) feeds them from `QuestionEditorViewModel`, the UI-GATE specimen
(`Pages/Specimens/TeacherQuestionEditorDefault.razor`) from fixed made-up data. Words come from `QuestionEditorText`; the services
decide what is valid and what a reader may see.

- `QuestionEditorActions.razor` — the page-header actions: Back to question bank, Discard changes, Save question (Back only when read-only).
- `QuestionEditorView.razor` — one 66 rem card with four tabs (Details, Statement, Code, Test cases): the details form; the statement
  in Markdown with Write / Preview and a character count; the language and Starter code / Reference solution in Monaco (P05-06);
  the test table with Fill expected outputs, Check solution, Add test case and the last check's result.
- `TestCaseDialog.razor` — add / edit / delete one test: input, expected output, weight, visibility and the comparison panel
  (`comparison-policy-panel`: one radio per rule, tolerances for numeric tolerance). The service stores the rule per test, so the
  panel lives here.
