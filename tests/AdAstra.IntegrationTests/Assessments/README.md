# tests/AdAstra.IntegrationTests/Assessments

Assessment-builder services against a real SQLite file (Phase 5). Placeholder text only.

- `QuestionServiceTests.cs` — P05-02 question bank: the acceptance test (save, reopen after a restart, private until shared), permissions, validation messages, tidy-up of title and tags, edit and audit, "ready" cleared on a solution change, list filters, clone with tests, delete rules.
- `TestCaseServiceTests.cs` — P05-03 test cases: acceptance 21 (a student view never carries a hidden test), owner-only writes, limits, "ready" cleared, audit without content.
- `AssessmentServiceTests.cs` — P05-04 draft to published: the D-044 test (bank edits after publish never reach the assessment), every field copied, a publish that fails part-way leaves the draft untouched (planted trigger), publish messages, no change after publish, ownership, points and settings validation, audit, the student filter on frozen tests.
