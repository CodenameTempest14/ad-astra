using System.Globalization;
using System.IO.Compression;
using System.Text;
using AdAstra.Application;
using AdAstra.Application.Import;
using ClosedXML.Excel;

namespace AdAstra.Infrastructure.Import;

/// <summary>
/// F-ADM-03, D-039: reads a chosen class-list file into text cells. The file's name decides the format:
/// <list type="bullet">
/// <item>.csv / .txt: decoded (UTF-8 or UTF-16 with a byte order mark; else strict UTF-8; else Windows-1252, what older Excel saves) and handed
/// to <see cref="CsvTableParser"/>.</item>
/// <item>.xlsx: the first sheet tab via ClosedXML. Whole numbers become plain digits ("2026000123", never "2.03E+09"), a formula gives the value
/// stored in the file (nothing is recalculated), dates become yyyy-MM-dd. Each row keeps its Excel row number.</item>
/// <item>.xls and everything else: refused with how to save it instead.</item>
/// </list>
/// At most <see cref="ClassListFileLimits.MaxBytes"/> are read, and an .xlsx whose parts would unpack to more than
/// <see cref="MaxUnpackedBytes"/> is refused before ClosedXML opens it. A bad file is a problem, never an exception.
/// </summary>
public sealed class ClassListFileReader : IClassListFileReader
{
    /// <summary>50 MB unpacked: a 2000-row sheet is well under 1 MB of XML; this stops a small zip that inflates to fill the memory.</summary>
    public const long MaxUnpackedBytes = 50L * 1024 * 1024;

    private const string Formats = "Save the list as an Excel workbook (.xlsx) or as CSV (.csv), then choose that file.";

    private static readonly UserFacingProblem OldExcel = new(
        "This is an old Excel file (.xls).",
        "Ad Astra reads the newer Excel format (.xlsx) and CSV files, not .xls.",
        "Open it in Excel, choose File > Save As, pick \"Excel Workbook (*.xlsx)\" or \"CSV UTF-8\", then choose the new file.");

    private static readonly UserFacingProblem WrongType = new(
        "This kind of file can't be imported.",
        "A class list must be an Excel workbook (.xlsx) or a CSV file (.csv or .txt).",
        Formats);

    private static readonly UserFacingProblem TooBig = new(
        "The file is too big.",
        $"A class-list file can be at most {ClassListFileLimits.MaxBytes / (1024 * 1024)} MB.",
        "Remove extra sheets, pictures and columns, or split the list into one file per section.");

    private static readonly UserFacingProblem TooBigUnpacked = new(
        "The workbook is too large to open.",
        $"Its contents would take more than {MaxUnpackedBytes / (1024 * 1024)} MB once unpacked; a class list needs far less.",
        "Copy only the class list into a new workbook (.xlsx) or save it as CSV (.csv), then choose that file.");

    private static readonly UserFacingProblem CannotOpen = new(
        "The workbook could not be opened.",
        "The file is named .xlsx but is not a readable Excel workbook. It may be damaged, protected with a password, or a different kind of file renamed.",
        "Open it in Excel and save it again as an Excel workbook (.xlsx) without a password, or as CSV (.csv), then choose the new file.");

    private static readonly Encoding StrictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public async Task<ClassListFileResult> ReadAsync(string fileName, Stream content, CancellationToken cancellationToken = default)
    {
        var extension = Path.GetExtension(fileName ?? "").ToLowerInvariant();
        if (extension == ".xls") return Refuse(OldExcel);
        if (extension is not (".csv" or ".txt" or ".xlsx")) return Refuse(WrongType);

        var bytes = await ReadAtMostAsync(content, ClassListFileLimits.MaxBytes, cancellationToken);
        if (bytes is null) return Refuse(TooBig);

        return extension == ".xlsx" ? ReadWorkbook(bytes) : new ClassListFileResult(CsvTableParser.Parse(Decode(bytes)), null);
    }

    private static ClassListFileResult Refuse(UserFacingProblem problem) => new(null, problem);

    /// <summary>The whole stream, or null when it holds more than <paramref name="limit"/> bytes. Works for streams without a Length.</summary>
    private static async Task<byte[]?> ReadAtMostAsync(Stream content, long limit, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await content.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > limit) return null;
            buffer.Write(chunk, 0, read);
        }
        return buffer.ToArray();
    }

    // ---------- CSV ----------

    private static string Decode(byte[] bytes)
    {
        if (StartsWith(bytes, 0xEF, 0xBB, 0xBF)) return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        if (StartsWith(bytes, 0xFF, 0xFE)) return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);           // Excel "Unicode Text"
        if (StartsWith(bytes, 0xFE, 0xFF)) return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        try
        {
            return StrictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            // Not valid UTF-8: older Excel "CSV (Comma delimited)" on a Windows PC in the region this app is built for.
            return CodePagesEncodingProvider.Instance.GetEncoding(1252)!.GetString(bytes);
        }
    }

    private static bool StartsWith(byte[] bytes, params byte[] prefix) => bytes.Length >= prefix.Length && bytes.AsSpan(0, prefix.Length).SequenceEqual(prefix);

    // ---------- .xlsx ----------

    private static ClassListFileResult ReadWorkbook(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        try
        {
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true))
            {
                long unpacked = 0;
                foreach (var entry in zip.Entries) unpacked += entry.Length;
                if (unpacked > MaxUnpackedBytes) return Refuse(TooBigUnpacked);
            }

            stream.Position = 0;
            using var workbook = new XLWorkbook(stream);
            return new ClassListFileResult(ReadFirstSheet(workbook.Worksheet(1)), null);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Not a zip, not a workbook, encrypted, or a part ClosedXML can't read: all the same to the person choosing the file.
            return Refuse(CannotOpen);
        }
    }

    private static RawTable ReadFirstSheet(IXLWorksheet sheet)
    {
        var rows = new List<IReadOnlyList<string>>();
        var lines = new List<int>();
        foreach (var row in sheet.RowsUsed())
        {
            var last = row.LastCellUsed()?.Address.ColumnNumber ?? 0;
            var cells = new List<string>(last);
            for (var c = 1; c <= last; c++) cells.Add(Text(row.Cell(c)));
            if (cells.All(t => t.Length == 0)) continue;
            rows.Add(cells);
            lines.Add(row.RowNumber());
        }
        return new RawTable(rows, lines);
    }

    private static string Text(IXLCell cell)
    {
        var value = cell.HasFormula ? FormulaValue(cell) : cell.Value;
        return value.Type switch
        {
            XLDataType.Text => value.GetText().Trim(),
            XLDataType.Number => Number(value.GetNumber()),
            XLDataType.Boolean => value.GetBoolean() ? "TRUE" : "FALSE",
            XLDataType.DateTime => value.GetDateTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            XLDataType.TimeSpan => value.GetTimeSpan().ToString("c", CultureInfo.InvariantCulture),
            _ => "",   // blank, or an error such as #REF! (the import then reports the missing value on that row)
        };
    }

    /// <summary>
    /// The value stored with the formula (what Excel last showed). Some tools save a formula without one; then ClosedXML works it out, and a
    /// formula it can't work out (an unsupported function, a link to another file) gives a blank cell rather than a failed import.
    /// </summary>
    private static XLCellValue FormulaValue(IXLCell cell)
    {
        if (!cell.CachedValue.IsBlank) return cell.CachedValue;
        try { return cell.Value; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return Blank.Value; }
    }

    /// <summary>Whole numbers as plain digits whatever the cell's display format; others in the shortest exact form, with a dot.</summary>
    private static string Number(double number) =>
        Math.Abs(number) < 1e15 && number == Math.Floor(number)
            ? ((long)number).ToString(CultureInfo.InvariantCulture)
            : number.ToString("R", CultureInfo.InvariantCulture);
}
