using System.IO.Compression;
using System.Text;
using AdAstra.Application.Import;
using AdAstra.Infrastructure.Import;
using ClosedXML.Excel;
using Xunit;

namespace AdAstra.UnitTests.Import;

/// <summary>
/// P04-UI-06 / F-ADM-03, D-039: the file reader in front of <see cref="CsvTableParser"/> and <see cref="ClassListInterpreter"/>. Bytes and a
/// file name in, text cells or a what/why/fix problem out. The .xlsx files are built here with ClosedXML. Placeholder data only.
/// </summary>
[Trait("Category", "Fast")]
public sealed class ClassListFileReaderTests
{
    private static readonly ClassListFileReader Reader = new();

    private static async Task<ClassListFileResult> Read(string name, byte[] bytes) =>
        await Reader.ReadAsync(name, new MemoryStream(bytes), TestContext.Current.CancellationToken);

    private static string[][] Cells(ClassListFileResult result)
    {
        Assert.Null(result.Problem);
        Assert.NotNull(result.Table);
        return result.Table.Rows.Select(r => r.ToArray()).ToArray();
    }

    private static void AssertRefused(ClassListFileResult result, string fixMentions)
    {
        Assert.Null(result.Table);
        Assert.NotNull(result.Problem);
        Assert.Contains(fixMentions, result.Problem.What + " " + result.Problem.Why + " " + result.Problem.Fix, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>An .xlsx as ClosedXML saves it: formulas without a stored value, unless <paramref name="likeExcel"/> stores them as Excel does.</summary>
    private static byte[] Workbook(Action<XLWorkbook> fill, bool likeExcel = false)
    {
        using var wb = new XLWorkbook();
        fill(wb);
        using var ms = new MemoryStream();
        wb.SaveAs(ms, new SaveOptions { EvaluateFormulasBeforeSaving = likeExcel });
        return ms.ToArray();
    }

    // ---------- CSV text: encodings ----------

    [Fact]
    public async Task A_plain_UTF8_csv_is_read_into_cells()
    {
        var result = await Read("list.csv", Encoding.UTF8.GetBytes("Student number,Name\n2026001,Sample Peña\n"));
        Assert.Equal([["Student number", "Name"], ["2026001", "Sample Peña"]], Cells(result));
    }

    [Fact]
    public async Task A_byte_order_mark_is_not_part_of_the_first_header()
    {
        var bytes = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes("Student number,Name\n2026001,Sample\n")).ToArray();
        Assert.Equal("Student number", Cells(await Read("list.csv", bytes))[0][0]);
    }

    [Fact]
    public async Task A_Windows_1252_file_from_older_Excel_keeps_its_accented_letters()
    {
        // "Peña" in Windows-1252: ñ is the single byte 0xF1, which is not valid UTF-8 on its own.
        var bytes = Encoding.ASCII.GetBytes("Student number,Name\n2026001,Pe").Concat(new byte[] { 0xF1 }).Concat(Encoding.ASCII.GetBytes("a\n")).ToArray();
        Assert.Equal("Peña", Cells(await Read("list.csv", bytes))[1][1]);
    }

    [Fact]
    public async Task Excel_Unicode_text_UTF16_with_tabs_is_read()
    {
        var bytes = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("Student number\tName\r\n2026001\tSample Peña\r\n")).ToArray();
        Assert.Equal([["Student number", "Name"], ["2026001", "Sample Peña"]], Cells(await Read("list.txt", bytes)));
    }

    [Theory]
    [InlineData("list.CSV")]
    [InlineData("list.txt")]
    [InlineData("C:\\Lists\\Grade 10.csv")]
    public async Task Csv_and_txt_names_are_accepted_in_any_letter_case(string name)
    {
        Assert.Equal("2026001", Cells(await Read(name, Encoding.UTF8.GetBytes("No,Name\n2026001,Sample\n")))[1][0]);
    }

    // ---------- Refused files ----------

    [Fact]
    public async Task An_old_xls_file_is_refused_with_how_to_save_it()
    {
        AssertRefused(await Read("list.xls", [0xD0, 0xCF, 0x11, 0xE0]), "Save As");
    }

    [Theory]
    [InlineData("list.pdf")]
    [InlineData("list")]
    [InlineData("list.xlsm")]
    public async Task Other_file_types_are_refused(string name)
    {
        AssertRefused(await Read(name, Encoding.UTF8.GetBytes("No,Name\n1,A\n")), ".csv");
    }

    [Fact]
    public async Task A_file_over_5_MB_is_refused_and_one_of_exactly_5_MB_is_read()
    {
        var header = Encoding.ASCII.GetBytes("No,Name\n1,A\n");
        byte[] OfSize(long size) => header.Concat(Enumerable.Repeat((byte)'\n', (int)(size - header.Length))).ToArray();

        Assert.Null((await Read("list.csv", OfSize(ClassListFileLimits.MaxBytes))).Problem);
        AssertRefused(await Read("list.csv", OfSize(ClassListFileLimits.MaxBytes + 1)), "5 MB");
    }

    [Fact]
    public async Task The_size_limit_holds_for_a_stream_that_cannot_tell_its_length()
    {
        var bytes = new byte[ClassListFileLimits.MaxBytes + 1];
        var result = await Reader.ReadAsync("list.csv", new UnseekableStream(bytes), TestContext.Current.CancellationToken);
        AssertRefused(result, "5 MB");
    }

    [Fact]
    public async Task A_damaged_xlsx_is_a_problem_not_an_exception()
    {
        AssertRefused(await Read("list.xlsx", [1, 2, 3, 4, 5]), "xlsx");
    }

    [Fact]
    public async Task A_csv_renamed_to_xlsx_is_a_problem_not_an_exception()
    {
        AssertRefused(await Read("list.xlsx", Encoding.UTF8.GetBytes("No,Name\n1,A\n")), "xlsx");
    }

    [Fact]
    public async Task An_xlsx_that_would_unpack_to_more_than_50_MB_is_refused_before_it_is_opened()
    {
        // A small zip whose one entry inflates to 51 MB of zeros: the kind of file that would fill the memory if ClosedXML opened it.
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        using (var entry = zip.CreateEntry("xl/worksheets/sheet1.xml", CompressionLevel.Fastest).Open())
        {
            var zeros = new byte[1024 * 1024];
            for (var i = 0; i < 51; i++) entry.Write(zeros);
        }
        Assert.True(ms.Length < ClassListFileLimits.MaxBytes);
        AssertRefused(await Read("list.xlsx", ms.ToArray()), "too large");
    }

    // ---------- .xlsx cells ----------

    [Fact]
    public async Task An_xlsx_first_sheet_is_read_into_text_cells_with_Excel_row_numbers()
    {
        var bytes = Workbook(wb =>
        {
            var ws = wb.AddWorksheet("Grade 10");
            ws.Cell("A1").Value = "Class list";        // a title row above the header
            ws.Cell("A3").Value = "Student number";    // row 2 left blank
            ws.Cell("B3").Value = "Name";
            ws.Cell("A4").Value = "2026001";
            ws.Cell("B4").Value = "Sample One";
            wb.AddWorksheet("Other").Cell("A1").Value = "not this sheet";
        });

        var result = await Read("list.xlsx", bytes);

        Assert.Equal([["Class list"], ["Student number", "Name"], ["2026001", "Sample One"]], Cells(result));
        Assert.Equal([1, 3, 4], result.Table!.LineNumbers);
    }

    [Fact]
    public async Task The_first_sheet_is_the_first_tab_even_when_another_was_added_first()
    {
        var bytes = Workbook(wb =>
        {
            wb.AddWorksheet("Added first").Cell("A1").Value = "second tab";
            wb.AddWorksheet("Added second", 1).Cell("A1").Value = "first tab";
        });
        Assert.Equal("first tab", Cells(await Read("list.xlsx", bytes))[0][0]);
    }

    [Fact]
    public async Task A_student_number_stored_as_a_number_is_whole_number_text_not_2_point_03E09()
    {
        var bytes = Workbook(wb =>
        {
            var ws = wb.AddWorksheet("S");
            ws.Cell("A1").Value = 2026000123;
            ws.Cell("A1").Style.NumberFormat.Format = "0.00E+00";   // what Excel shows for a long number in a narrow column
            ws.Cell("B1").Value = 12.5;
            ws.Cell("C1").Value = -3;
        });
        Assert.Equal([["2026000123", "12.5", "-3"]], Cells(await Read("list.xlsx", bytes)));
    }

    [Fact]
    public async Task A_number_typed_as_text_keeps_its_leading_zeros()
    {
        var bytes = Workbook(wb => wb.AddWorksheet("S").Cell("A1").Value = "007123");
        Assert.Equal("007123", Cells(await Read("list.xlsx", bytes))[0][0]);
    }

    [Fact]
    public async Task Dates_true_false_and_padded_text_become_plain_text()
    {
        var bytes = Workbook(wb =>
        {
            var ws = wb.AddWorksheet("S");
            ws.Cell("A1").Value = new DateTime(2026, 6, 1);
            ws.Cell("B1").Value = true;
            ws.Cell("C1").Value = "  Sample Two  ";
        });
        Assert.Equal([["2026-06-01", "TRUE", "Sample Two"]], Cells(await Read("list.xlsx", bytes)));
    }

    [Theory]
    [InlineData(true)]    // Excel stores the value it last showed next to the formula
    [InlineData(false)]   // some tools store the formula alone: it is worked out on read
    public async Task A_formula_cell_gives_its_value(bool likeExcel)
    {
        var bytes = Workbook(wb =>
        {
            var ws = wb.AddWorksheet("S");
            ws.Cell("A1").Value = "Sample";
            ws.Cell("B1").Value = "One";
            ws.Cell("C1").FormulaA1 = "A1&\" \"&B1";
        }, likeExcel);
        Assert.Equal("Sample One", Cells(await Read("list.xlsx", bytes))[0][2]);
    }

    [Fact]
    public async Task A_formula_that_cannot_be_worked_out_is_a_blank_cell_not_a_failed_file()
    {
        var bytes = Workbook(wb =>
        {
            var ws = wb.AddWorksheet("S");
            ws.Cell("A1").Value = "2026001";
            ws.Cell("B1").FormulaA1 = "NOSUCHFUNCTION(A1)";   // a function ClosedXML does not know (an add-in, a newer Excel)
        });
        Assert.Equal([["2026001", ""]], Cells(await Read("list.xlsx", bytes)));
    }

    [Fact]
    public async Task Formulas_that_point_at_each_other_are_blank_cells_not_a_failed_file()
    {
        var bytes = Workbook(wb =>
        {
            var ws = wb.AddWorksheet("S");
            ws.Cell("A1").Value = "2026001";
            ws.Cell("B1").FormulaA1 = "C1";
            ws.Cell("C1").FormulaA1 = "B1";
        });
        Assert.Equal([["2026001", "", ""]], Cells(await Read("list.xlsx", bytes)));
    }

    [Fact]
    public async Task Blank_cells_inside_a_row_keep_the_columns_in_place()
    {
        var bytes = Workbook(wb =>
        {
            var ws = wb.AddWorksheet("S");
            ws.Cell("A1").Value = "No";
            ws.Cell("C1").Value = "Name";
        });
        Assert.Equal([["No", "", "Name"]], Cells(await Read("list.xlsx", bytes)));
    }

    [Fact]
    public async Task An_empty_workbook_gives_an_empty_table_and_the_interpreter_explains()
    {
        var result = await Read("list.xlsx", Workbook(wb => wb.AddWorksheet("S")));
        Assert.Empty(Cells(result));
        Assert.NotNull(ClassListInterpreter.Interpret(result.Table!).Problem);
    }

    [Fact]
    public async Task An_xlsx_and_the_same_list_as_csv_give_the_same_students()
    {
        var xlsx = Workbook(wb =>
        {
            var ws = wb.AddWorksheet("S");
            ws.Cell("A1").Value = "Student No.";
            ws.Cell("B1").Value = "Last name";
            ws.Cell("C1").Value = "First name";
            ws.Cell("A2").Value = 2026000123;
            ws.Cell("B2").Value = "Peña";
            ws.Cell("C2").Value = "Sample";
        });
        var csv = Encoding.UTF8.GetBytes("Student No.,Last name,First name\n2026000123,Peña,Sample\n");

        var fromXlsx = ClassListInterpreter.Interpret((await Read("list.xlsx", xlsx)).Table!).Rows;
        var fromCsv = ClassListInterpreter.Interpret((await Read("list.csv", csv)).Table!).Rows;

        Assert.Equal([new ClassListRow(2, "2026000123", "Sample Peña")], fromXlsx);
        Assert.Equal(fromCsv, fromXlsx);
    }

    /// <summary>A stream like a browser upload: no Length, no Seek.</summary>
    private sealed class UnseekableStream(byte[] bytes) : Stream
    {
        private readonly MemoryStream _inner = new(bytes);
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
