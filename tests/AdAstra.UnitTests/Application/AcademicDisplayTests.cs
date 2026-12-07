using AdAstra.Application.Academic;
using AdAstra.Domain;
using Xunit;

namespace AdAstra.UnitTests.Application;

/// <summary>P04-UI-05: how the academic screen words dates and counts. Same text on every PC.</summary>
[Trait("Category", "Fast")]
public sealed class AcademicDisplayTests
{
    [Fact]
    public void A_date_range_reads_day_month_year_with_an_en_dash()
    {
        Assert.Equal("1 Aug 2026 – 20 Dec 2026", AcademicDisplay.DateRange(new(2026, 8, 1), new(2026, 12, 20)));
        Assert.Equal("31 May 2027 – 1 Jun 2027", AcademicDisplay.DateRange(new(2027, 5, 31), new(2027, 6, 1)));
    }

    [Theory]
    [InlineData(0, "no sections")]
    [InlineData(1, "1 section")]
    [InlineData(2, "2 sections")]
    [InlineData(12, "12 sections")]
    public void Section_counts_use_the_right_plural(int n, string expected) => Assert.Equal(expected, AcademicDisplay.SectionCount(n));

    [Fact]
    public void Teachers_are_listed_by_name_or_say_there_is_none()
    {
        Assert.Equal("No teacher yet", AcademicDisplay.Teachers([]));
        var one = new PersonView(1, "t1", "Sample One", UserStatus.Active);
        var two = new PersonView(2, "t2", "Sample Two", UserStatus.Deactivated);
        Assert.Equal("Sample One", AcademicDisplay.Teachers([one]));
        Assert.Equal("Sample One, Sample Two", AcademicDisplay.Teachers([one, two]));
    }

    [Fact]
    public void A_section_that_an_assessment_is_given_to_says_why_it_cannot_be_deleted()
    {
        // s79 (F-TCH-09): the only thing that keeps a section is an assessment scheduled to it.
        Assert.Equal("An assessment is given to this section, so it can't be deleted. Its teacher can take the assessment off this class first.",
            AcademicStructureViewModel.Describe(AcademicError.NotEmpty, AcademicItem.Section));
    }
}
