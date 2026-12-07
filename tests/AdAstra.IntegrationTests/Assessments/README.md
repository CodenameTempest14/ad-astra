# tests/AdAstra.IntegrationTests/Assessments

Assessment-builder services against a real SQLite file (Phase 5). Placeholder text only.

- `QuestionServiceTests.cs` — P05-02 question bank: the acceptance test (save, reopen after a restart, private until shared), permissions, validation messages, tidy-up of title and tags, edit and audit, "ready" cleared on a solution change, list filters, clone with tests, delete rules.
- `TestCaseServiceTests.cs` — P05-03 test cases: acceptance 21 (a student view never carries a hidden test), owner-only writes, limits, "ready" cleared, audit without content.
- `ReferenceSolutionServiceTests.cs` — P05-F04/F05 on a scripted engine (`ScriptedExecutor`): the acceptance test (a broken test case blocks publishing until fixed), each test's own comparison rule, a build failure reported once, a failing re-check takes "ready" away, an application error decides nothing, an edit during the runs is never marked ready, owner only, cancel, the parallel limit, and the generator (empty-only vs overwrite, all or nothing, length cap, changed meanwhile).
- `ReferenceSolutionPythonTests.cs` — the same service on the real engine with Python, behind a `ConcurrencyLimitedExecutor`: generate, check, a wrong solution caught, run folders cleaned up.
- `AssessmentServiceTests.cs` — P05-04 draft to published: the D-044 test (bank edits after publish never reach the assessment), every field copied, a publish that fails part-way leaves the draft untouched (planted trigger), publish messages, no change after publish, ownership, points and settings validation, audit, the student filter on frozen tests.
