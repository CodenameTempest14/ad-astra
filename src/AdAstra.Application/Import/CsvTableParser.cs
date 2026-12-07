using System.Text;

namespace AdAstra.Application.Import;

/// <summary>
/// F-ADM-03, D-039: our own small CSV reader. Handles what Excel and school spreadsheets really produce: comma, semicolon (regional settings) or
/// tab as the separator (found from the text), quoted cells with doubled quotes and line breaks inside, a byte order mark, Windows / Unix / old
/// Mac line ends, blank lines, and an unclosed quote (the rest of the text becomes that cell: no exception for a messy file).
/// </summary>
public static class CsvTableParser
{
    private static readonly char[] Candidates = [',', ';', '\t'];

    public static RawTable Parse(string? text)
    {
        text ??= "";
        if (text.Length > 0 && text[0] == '\uFEFF') text = text[1..];
        var separator = DetectSeparator(text);

        var rows = new List<IReadOnlyList<string>>();
        var lines = new List<int>();
        var cells = new List<string>();
        var cell = new StringBuilder();
        var inQuotes = false;
        var line = 1;          // the physical line the parser is on
        var rowStartLine = 1;  // the line the current row began on

        void EndCell() { cells.Add(cell.ToString().Trim()); cell.Clear(); }
        void EndRow()
        {
            EndCell();
            if (cells.Any(c => c.Length > 0))
            {
                rows.Add(cells.ToList());
                lines.Add(rowStartLine);
            }
            cells.Clear();
        }

        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                    else inQuotes = false;
                }
                else
                {
                    if (ch == '\r' && i + 1 < text.Length && text[i + 1] == '\n') { i++; ch = '\n'; }
                    if (ch == '\r' || ch == '\n') { line++; ch = '\n'; }
                    cell.Append(ch);
                }
            }
            else if (ch == '"') inQuotes = true;
            else if (ch == separator) EndCell();
            else if (ch == '\r' || ch == '\n')
            {
                if (ch == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                EndRow();
                line++;
                rowStartLine = line;
            }
            else cell.Append(ch);
        }
        EndRow();   // the last row, when the text does not end with a line end

        return new RawTable(rows, lines, separator);
    }

    /// <summary>The candidate that appears most (outside quotes) in the first lines; a comma when none appears.</summary>
    private static char DetectSeparator(string text)
    {
        var counts = new int[Candidates.Length];
        var inQuotes = false;
        var linesSeen = 0;
        foreach (var ch in text)
        {
            if (ch == '"') { inQuotes = !inQuotes; continue; }
            if (inQuotes) continue;
            if (ch == '\n') { if (++linesSeen >= 10) break; continue; }
            var at = Array.IndexOf(Candidates, ch);
            if (at >= 0) counts[at]++;
        }
        var best = 0;
        for (var i = 1; i < counts.Length; i++) if (counts[i] > counts[best]) best = i;
        return counts[best] == 0 ? ',' : Candidates[best];
    }
}
