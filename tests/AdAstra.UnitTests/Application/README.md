# tests/AdAstra.UnitTests/Application

Unit tests for `AdAstra.Application` (for example visual-test mode and its frozen clock).
- `AccountRulesTests.cs` — P04-03 password policy (D-041) and username rule.
- `RolePermissionTests.cs` — P04-03a/04 D-007 role combinations and the role → permission table (pure, no database).
- `StartupGateTests.cs` — P04-UI-02c: every branch of the start-up gate rule (first run, signed out, signed in, open pages, path clean-up).
- `DashboardTextTests.cs` — P05-UI-02: the teacher dashboard's words (one string per sentence, counts, local times from UTC).
- `CurrentSessionTests.cs` — P04-UI-02c: the session keeps/clears the signed-in user, announces both, and the role label is the highest role.
- `AssessmentEditorTextTests.cs` — P05-UI-04: the assessment editor's words (modes and feedback release with their one-sentence hints, the question summary and options, the publish checks, the settings line, the published note in local time, the refusal reasons).
- `AssessmentPreviewTextTests.cs` — P05-UI-06: the preview's words (the banner, the editor's "save first" hint, the empty state, "Question N of M", points with "pt" / "pts" in the invariant culture, visible test numbers, the hidden count, and test samples: line ends, empty input or output, at most three input lines, the first output line, lines cut at 28 characters).
- `QuestionBankTextTests.cs` — P05-UI-07: the question bank's words (counts in the invariant culture, scope names, the owner line, "Language · Difficulty", test counts, +N tags, the clone and delete notes, refusal reasons).
- `QuestionEditorTextTests.cs` — P05-UI-05: the question editor's words (difficulty, scoring and comparison names with their hints, the character counter and weights in the invariant culture, test summary and total weight, table cells with ↵ and a cut, readiness badge, test dialog titles and messages, the shared notice, refusals, the generator's sentence and one sentence per failed run).
