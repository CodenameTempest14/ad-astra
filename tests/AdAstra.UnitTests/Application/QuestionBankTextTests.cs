using AdAstra.Application.Assessments;
using AdAstra.Domain;
using Xunit;

namespace AdAstra.UnitTests.Application;

/// <summary>
/// P05-UI-07: the words of the question bank. Every sentence is ONE string (s56/s57 lesson: separate text nodes are drawn
/// differently by Chromium and WebView2). Numbers use the invariant culture.
/// </summary>
[Trait("Category", "Fast")]
public sealed class QuestionBankTextTests
{
    private static QuestionSummary Q(bool mine, bool shared, string owner = "Ana Reyes", string language = "python",
        QuestionDifficulty difficulty = QuestionDifficulty.Easy) =>
        new(1, "Sum of two numbers", language, difficulty, ["loops"], shared, mine, owner, true, 2, new DateTime(2026, 12, 8, 0, 0, 0, DateTimeKind.Utc));

    [Theory]
    [InlineData(0, 0, "0 questions")]
    [InlineData(1, 1, "1 question")]
    [InlineData(7, 7, "7 questions")]
    [InlineData(2, 7, "2 of 7 questions")]
    [InlineData(0, 7, "0 of 7 questions")]
    [InlineData(1500, 1500, "1,500 questions")]
    public void The_count_says_how_many_and_how_many_a_filter_hides(int shown, int total, string expected) =>
        Assert.Equal(expected, QuestionBankText.Count(shown, total));

    [Theory]
    [InlineData(QuestionScope.MineAndShared, "All questions")]
    [InlineData(QuestionScope.Mine, "My questions")]
    [InlineData(QuestionScope.Shared, "Shared with me")]
    public void Each_scope_has_a_plain_name(QuestionScope scope, string expected) =>
        Assert.Equal(expected, QuestionBankText.Scope(scope));

    [Fact]
    public void The_owner_line_says_whose_it_is_and_whether_others_can_see_it()
    {
        Assert.Equal("Yours · private", QuestionBankText.Owner(Q(mine: true, shared: false)));
        Assert.Equal("Yours · shared", QuestionBankText.Owner(Q(mine: true, shared: true)));
        Assert.Equal("Shared by Ana Reyes", QuestionBankText.Owner(Q(mine: false, shared: true)));
    }

    [Theory]
    [InlineData("python", QuestionDifficulty.Easy, "Python · Easy")]
    [InlineData("cpp", QuestionDifficulty.Hard, "C++ · Hard")]
    [InlineData("csharp", QuestionDifficulty.Medium, "C# · Medium")]
    public void The_line_under_the_title_gives_language_and_difficulty(string language, QuestionDifficulty difficulty, string expected) =>
        Assert.Equal(expected, QuestionBankText.About(Q(true, false, language: language, difficulty: difficulty)));

    [Theory]
    [InlineData(0, "No tests")]
    [InlineData(1, "1 test")]
    [InlineData(12, "12 tests")]
    public void The_test_count_reads_naturally(int count, string expected) =>
        Assert.Equal(expected, QuestionBankText.Tests(count));

    [Theory]
    [InlineData(1, "+1")]
    [InlineData(4, "+4")]
    public void Tags_that_do_not_fit_are_counted(int hidden, string expected) =>
        Assert.Equal(expected, QuestionBankText.MoreTags(hidden));

    [Fact]
    public void A_clone_note_names_the_copy_and_says_it_is_private() =>
        Assert.Equal("Copy made: “Sum (copy)”. It is private until you share it.", QuestionBankText.Cloned("Sum (copy)"));

    [Fact]
    public void A_delete_note_names_the_question() =>
        Assert.Equal("“Sum” was deleted.", QuestionBankText.Deleted("Sum"));

    [Fact]
    public void Each_refusal_says_why_in_plain_words()
    {
        Assert.Equal("That question no longer exists, or it is no longer shared. The list has been refreshed.",
            QuestionBankText.Describe(QuestionError.NotFound));
        Assert.Equal("An assessment uses this question, so it can't be deleted. Remove it from the assessment first, or clone it to make a changed copy.",
            QuestionBankText.Describe(QuestionError.InUse));
        Assert.Equal("That could not be done.", QuestionBankText.Describe(QuestionError.Invalid));
    }
}
