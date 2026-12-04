# tests/AdAstra.UnitTests/Import

Fast tests of the pure parsing half of the class-list import (P04-F02).

- `CsvTableParserTests.cs` — separators, quotes, line breaks in cells, BOM, blank rows, line numbers.
- `ClassListInterpreterTests.cs` — header search, column names, name columns, 2000-row limit, file line numbers.
