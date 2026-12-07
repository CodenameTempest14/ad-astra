using AdAstra.Application.Import;
using Xunit;

namespace AdAstra.UnitTests.Import;

/// <summary>P04-UI-06 / F-ADM-03: the CSV reader (D-039, our own parser). Pure text in, rows of cells out. Placeholder data only.</summary>
[Trait("Category", "Fast")]
public sealed class CsvTableParserTests
{
    private static string[][] Rows(string text) => CsvTableParser.Parse(text).Rows.Select(r => r.ToArray()).ToArray();

    [Fact]
    public void Commas_split_cells_and_each_line_is_a_row()
    {
        Assert.Equal([["Student number", "Name"], ["2026001", "Sample One"]], Rows("Student number,Name\n2026001,Sample One\n"));
    }

    [Theory]
    [InlineData("a;b;c\n1;2;3", ';')]
    [InlineData("a\tb\tc\n1\t2\t3", '\t')]
    [InlineData("a,b,c\n1,2,3", ',')]
    public void The_separator_is_found_from_the_text_so_regional_Excel_exports_work(string text, char separator)
    {
        Assert.Equal(separator, CsvTableParser.Parse(text).Separator);
        Assert.Equal([["a", "b", "c"], ["1", "2", "3"]], Rows(text));
    }

    [Fact]
    public void A_separator_inside_quotes_is_part_of_the_cell_and_does_not_decide_the_separator()
    {
        var table = CsvTableParser.Parse("Name;Note\n\"Sample, One\";\"a, b, c, d, e\"\n");
        Assert.Equal(';', table.Separator);
        Assert.Equal([["Name", "Note"], ["Sample, One", "a, b, c, d, e"]], table.Rows.Select(r => r.ToArray()).ToArray());
    }

    [Fact]
    public void Quotes_can_be_doubled_and_a_quoted_cell_can_hold_a_line_break()
    {
        Assert.Equal([["say \"hi\"", "line one\nline two"]], Rows("\"say \"\"hi\"\"\",\"line one\nline two\"\n"));
    }

    [Fact]
    public void A_byte_order_mark_at_the_start_is_not_part_of_the_first_cell()
    {
        Assert.Equal([["Student number", "Name"]], Rows("\uFEFFStudent number,Name\n"));
    }

    [Theory]
    [InlineData("a,b\r\n1,2\r\n")]
    [InlineData("a,b\n1,2\n")]
    [InlineData("a,b\r1,2\r")]
    [InlineData("a,b\n1,2")]
    public void Windows_Unix_and_old_Mac_line_endings_all_work_and_a_final_line_end_adds_no_row(string text)
    {
        Assert.Equal([["a", "b"], ["1", "2"]], Rows(text));
    }

    [Fact]
    public void Blank_lines_are_skipped_but_every_row_keeps_its_own_line_number()
    {
        var table = CsvTableParser.Parse("a,b\n\n1,2\n   \n3,4\n");
        Assert.Equal([["a", "b"], ["1", "2"], ["3", "4"]], table.Rows.Select(r => r.ToArray()).ToArray());
        Assert.Equal([1, 3, 5], table.LineNumbers);
    }

    [Fact]
    public void Cells_are_trimmed_and_short_rows_stay_short()
    {
        Assert.Equal([["a", "b", "c"], ["1", "2"]], Rows(" a , b ,c\n1,2\n"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("\n\n  \n")]
    [InlineData("\uFEFF")]
    public void Nothing_in_the_text_is_no_rows(string text) => Assert.Empty(CsvTableParser.Parse(text).Rows);

    [Fact]
    public void An_unclosed_quote_takes_the_rest_of_the_text_instead_of_throwing()
    {
        Assert.Equal([["a", "b,c\n1,2"]], Rows("a,\"b,c\n1,2"));
    }
}
