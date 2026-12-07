# tests/AdAstra.UnitTests/Assessments

Fast tests for assessment-builder code that needs no database (Phase 5).

- `StatementRendererTests.cs` — a teacher's Markdown statement never becomes active HTML: no raw tags, no unsafe link targets, no images, no attribute braces; ordinary Markdown still works.
