using AdAstra.Application.Import;
using Xunit;

namespace AdAstra.UnitTests.Import;

/// <summary>P04-UI-06 / F-ADM-03: from a table of cells to student rows: which row is the header, which columns are the number and the name.</summary>
[Trait("Category", "Fast")]
public sealed class ClassListInterpreterTests
{
    private static RawTable Table(params string[][] rows) => new(rows.Select(r => (IReadOnlyList<string>)r).ToList(), Enumerable.Range(1, rows.Length).ToList());

    private static ClassListParseResult Run(params string[][] rows) => ClassListInterpreter.Interpret(Table(rows));

    [Fact]
    public void Student_number_and_name_columns_make_one_row_per_student_with_the_file_line_number()
    {
        var result = Run(["Student number", "Name"], ["2026001", "Sample One"], ["2026002", "Sample Two"]);

        Assert.Null(result.Problem);
        Assert.Equal([(2, "2026001", "Sample One"), (3, "2026002", "Sample Two")], result.Rows.Select(r => (r.Line, r.StudentNumber, r.DisplayName)));
    }

    [Theory]
    [InlineData("Student No.")]
    [InlineData("STUDENT ID")]
    [InlineData("student_number")]
    [InlineData("  ID  ")]
    [InlineData("Student Number:")]
    [InlineData("Number")]
    public void Header_names_are_matched_ignoring_case_spaces_and_punctuation(string header)
    {
        var result = Run([header, "Full name"], ["2026001", "Sample One"]);
        Assert.Null(result.Problem);
        Assert.Equal("2026001", Assert.Single(result.Rows).StudentNumber);
    }

    [Fact]
    public void Last_name_and_first_name_columns_become_First_Last()
    {
        var result = Run(["No.", "Last Name", "First Name"], ["2026001", "Sample", "Pat"]);
        Assert.Equal("Pat Sample", Assert.Single(result.Rows).DisplayName);
    }

    [Fact]
    public void A_Name_column_wins_over_last_and_first_and_extra_columns_are_ignored()
    {
        var result = Run(["Section", "Student number", "Name", "Last name", "First name", "Email"], ["X", "2026001", "Sample One", "Ignored", "Ignored", "x@example.invalid"]);
        Assert.Equal("Sample One", Assert.Single(result.Rows).DisplayName);
    }

    [Fact]
    public void Title_rows_above_the_header_are_skipped_and_line_numbers_still_count_them()
    {
        var result = Run(["Class list BSCS 1-A"], [""], ["Student number", "Name"], ["2026001", "Sample One"]);
        Assert.Null(result.Problem);
        Assert.Equal(4, Assert.Single(result.Rows).Line);
    }

    [Fact]
    public void A_row_reports_the_line_number_the_table_gives_it_not_its_position()
    {
        IReadOnlyList<IReadOnlyList<string>> rows = [["Student number", "Name"], ["2026001", "Sample One"], ["2026002", "Sample Two"]];
        var result = ClassListInterpreter.Interpret(new RawTable(rows, [3, 8, 21]));   // the file had blank lines and a multi-line cell
        Assert.Equal([8, 21], result.Rows.Select(r => r.Line));
    }

    [Fact]
    public void Names_are_trimmed_and_inner_spaces_collapsed_and_blank_rows_are_skipped()
    {
        var result = Run(["Student number", "Name"], ["  2026001 ", "  Sample    One  "], ["", ""], ["2026002", "Sample Two"]);
        Assert.Equal([(2, "2026001", "Sample One"), (4, "2026002", "Sample Two")], result.Rows.Select(r => (r.Line, r.StudentNumber, r.DisplayName)));
    }

    [Fact]
    public void A_short_row_gets_empty_cells_so_the_import_can_flag_it_not_crash()
    {
        var result = Run(["Student number", "Name"], ["2026001"]);
        Assert.Equal(("2026001", ""), (result.Rows[0].StudentNumber, result.Rows[0].DisplayName));
    }

    [Fact]
    public void A_header_only_file_has_no_rows_and_no_problem_so_the_screen_can_say_the_list_is_empty()
    {
        var result = Run(["Student number", "Name"]);
        Assert.Null(result.Problem);
        Assert.Empty(result.Rows);
    }

    [Theory]
    [InlineData("Student number")]
    [InlineData("Name")]
    public void Without_both_a_number_and_a_name_column_the_problem_says_what_to_add(string only)
    {
        var result = Run([only, "Remarks"], ["x", "y"]);
        Assert.NotNull(result.Problem);
        Assert.Contains("Student number", result.Problem!.Fix);
        Assert.Empty(result.Rows);
    }

    [Fact]
    public void An_empty_table_has_a_problem_not_an_exception()
    {
        Assert.NotNull(ClassListInterpreter.Interpret(new RawTable([], [])).Problem);
    }

    [Fact]
    public void Exactly_the_limit_is_still_accepted()
    {
        var rows = new List<string[]> { new[] { "Student number", "Name" } };
        rows.AddRange(Enumerable.Range(1, ClassListInterpreter.MaxRows).Select(i => new[] { "S" + i, "Sample " + i }));
        var result = Run(rows.ToArray());
        Assert.Null(result.Problem);
        Assert.Equal(ClassListInterpreter.MaxRows, result.Rows.Count);
    }

    [Fact]
    public void More_rows_than_the_limit_is_refused_with_the_limit_in_the_words()
    {
        var rows = new List<string[]> { new[] { "Student number", "Name" } };
        rows.AddRange(Enumerable.Range(1, ClassListInterpreter.MaxRows + 1).Select(i => new[] { "S" + i, "Sample " + i }));
        var result = Run(rows.ToArray());
        Assert.NotNull(result.Problem);
        Assert.Contains(ClassListInterpreter.MaxRows.ToString(), result.Problem!.Why);
        Assert.Empty(result.Rows);
    }
}
