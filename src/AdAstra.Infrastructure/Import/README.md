# src/AdAstra.Infrastructure/Import

The file side of the class-list import (F-ADM-03, P04-F02, D-039). The rules live in `src/AdAstra.Application/Import`.

- `ClassListFileReader.cs` — `IClassListFileReader`: `.csv` / `.txt` (BOM, strict UTF-8, Windows-1252 fallback) through `CsvTableParser`; `.xlsx`
  first sheet tab through ClosedXML (whole numbers as digits, stored formula values, dates as yyyy-MM-dd, Excel row numbers); `.xls` and other
  types refused; at most 5 MB read, and an `.xlsx` that would unpack to more than 50 MB is refused before it is opened. Never throws for a bad file.
