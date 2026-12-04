using System.Text;

namespace AdAstra.Application.Import;

/// <summary>One student line of the file: where it is, the student number (the username) and the name as it will be shown.</summary>
public sealed record ClassListRow(int Line, string StudentNumber, string DisplayName);

/// <summary>The students found in a file, or a <see cref="Problem"/> in what / why / fix words when the file can't be used at all.</summary>
public sealed record ClassListParseResult(IReadOnlyList<ClassListRow> Rows, UserFacingProblem? Problem);

/// <summary>
/// F-ADM-03: from a table of cells to student rows. The header row is the first of the first 10 rows that has a student number column and a name
/// (or a last name and a first name); title rows above it are skipped. Other columns are ignored. Header names are matched ignoring case,
/// spaces and punctuation. Whether a row is good (a valid username, not a repeat, not an existing teacher...) is decided later by the import
/// service against the database; this class only reads.
/// </summary>
public static class ClassListInterpreter
{
    public const int MaxRows = 2000;
    private const int HeaderSearchRows = 10;

    private static readonly HashSet<string> NumberNames = ["studentnumber", "studentno", "studentnum", "studentid", "idnumber", "idno", "id", "number", "no"];
    private static readonly HashSet<string> FullNameNames = ["name", "fullname", "studentname"];
    private static readonly HashSet<string> LastNames = ["lastname", "surname", "familyname"];
    private static readonly HashSet<string> FirstNames = ["firstname", "givenname", "forename"];

    private static readonly UserFacingProblem NoColumns = new(
        "The file has no student list.",
        "Ad Astra could not find a row with a student number column and a name column in the first rows.",
        "Add a 'Student number' column and a 'Name' column (or 'Last name' and 'First name') in the first row, then choose the file again.");

    public static ClassListParseResult Interpret(RawTable table)
    {
        for (var h = 0; h < Math.Min(table.Rows.Count, HeaderSearchRows); h++)
        {
            var header = table.Rows[h].Select(Normalise).ToList();
            var number = header.FindIndex(NumberNames.Contains);
            var name = header.FindIndex(FullNameNames.Contains);
            var last = header.FindIndex(LastNames.Contains);
            var first = header.FindIndex(FirstNames.Contains);
            if (number < 0 || (name < 0 && (last < 0 || first < 0))) continue;

            var rows = new List<ClassListRow>();
            for (var r = h + 1; r < table.Rows.Count; r++)
            {
                var cells = table.Rows[r];
                if (cells.All(c => string.IsNullOrWhiteSpace(c))) continue;
                var displayName = name >= 0 ? Collapse(Cell(cells, name)) : Collapse(Cell(cells, first) + " " + Cell(cells, last));
                rows.Add(new ClassListRow(table.LineNumbers[r], Cell(cells, number).Trim(), displayName));
            }

            if (rows.Count > MaxRows)
                return new ClassListParseResult([], new UserFacingProblem(
                    "The file has too many students.",
                    $"It has {rows.Count} rows; one import takes at most {MaxRows}.",
                    "Split the list into smaller files (one per section is a good size) and import them one by one."));
            return new ClassListParseResult(rows, null);
        }

        return new ClassListParseResult([], NoColumns);
    }

    private static string Cell(IReadOnlyList<string> cells, int index) => index >= 0 && index < cells.Count ? cells[index] : "";

    /// <summary>Lower case letters and digits only: "Student No." and "student_number:" compare as "studentno" / "studentnumber".</summary>
    private static string Normalise(string header)
    {
        var sb = new StringBuilder();
        foreach (var ch in header) if (char.IsLetterOrDigit(ch)) sb.Append(char.ToLowerInvariant(ch));
        return sb.ToString();
    }

    private static string Collapse(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
