namespace AdAstra.Application.Import;

/// <summary>
/// The cells of a file as text, before anything is understood: one list of cells per non-blank row, and the line number of each row in
/// the file (blank lines are skipped, but a row keeps the number it has in the person's file so an error can say "row 7").
/// </summary>
public sealed record RawTable(IReadOnlyList<IReadOnlyList<string>> Rows, IReadOnlyList<int> LineNumbers, char Separator = ',');
