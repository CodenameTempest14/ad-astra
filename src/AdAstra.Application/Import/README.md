# src/AdAstra.Application/Import

Class-list import (F-ADM-03, P04-F02, P04-UI-06). Rules in DATABASE.md §3.4 item 4 ("Decided s54"). No file or database access in the parsing half.

- `RawTable.cs` — a table of text cells plus the file line each row started on.
- `CsvTableParser.cs` — CSV text to a `RawTable` (BOM, `,` `;` tab auto-detected, quotes, line breaks inside quotes).
- `ClassListInterpreter.cs` — finds the header in the first 10 rows and the student-number / name columns; at most 2000 rows; a `UserFacingProblem` when it can't.
- `ImportResults.cs` — preview, row outcomes and errors, import result (issued accounts are returned once).
- `ClassListImportService.cs` — `PreviewAsync` (saves nothing) and `ConfirmAsync` (one transaction, error rows skipped, one audit row).

- `IClassListFileReader.cs` — the reader contract and the 5 MB limit; the reader itself is `src/AdAstra.Infrastructure/Import` (ClosedXML).

- `ClassImportViewModel.cs` — the state of the import screen (`admin-class-import`, P04-UI-06): the three steps, the sections of active terms, the file's problem in words, refusals in words, and forgetting the one-time passwords on Done. Tested in `tests/AdAstra.IntegrationTests/Import/ClassImportViewModelTests.cs`.
