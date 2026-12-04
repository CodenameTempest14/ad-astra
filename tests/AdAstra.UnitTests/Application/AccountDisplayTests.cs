using AdAstra.Application.Accounts;
using AdAstra.Domain;
using Xunit;

namespace AdAstra.UnitTests.Application;

/// <summary>P04-UI-03: the words the account list shows. Pure rules, so no browser is needed.</summary>
[Trait("Category", "Fast")]
public sealed class AccountDisplayTests
{
    private static AccountSummary Row(UserStatus status = UserStatus.Active, bool locked = false, bool must = false) =>
        new(1, "u", "User", new HashSet<Role> { Role.Student }, status, locked, must, null);

    [Fact]
    public void An_ordinary_account_is_Active()
    {
        Assert.Equal(AccountStatusKind.Active, AccountDisplay.StatusOf(Row()));
    }

    [Fact]
    public void Must_change_password_is_shown_when_nothing_stronger_applies()
    {
        Assert.Equal(AccountStatusKind.MustChangePassword, AccountDisplay.StatusOf(Row(must: true)));
    }

    [Fact]
    public void Locked_wins_over_must_change_password()
    {
        Assert.Equal(AccountStatusKind.Locked, AccountDisplay.StatusOf(Row(locked: true, must: true)));
    }

    [Fact]
    public void Deactivated_wins_over_everything()
    {
        Assert.Equal(AccountStatusKind.Deactivated, AccountDisplay.StatusOf(Row(UserStatus.Deactivated, locked: true, must: true)));
    }

    private static readonly TimeZoneInfo Utc = TimeZoneInfo.Utc;
    private static readonly DateTime Now = new(2026, 12, 4, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Never_signed_in_says_Never()
    {
        Assert.Equal("Never", AccountDisplay.LastSignIn(null, Now, Utc));
    }

    [Fact]
    public void Today_and_yesterday_use_those_words_with_the_time()
    {
        Assert.Equal("Today, 07:58", AccountDisplay.LastSignIn(new DateTime(2026, 12, 4, 7, 58, 0, DateTimeKind.Utc), Now, Utc));
        Assert.Equal("Yesterday, 13:10", AccountDisplay.LastSignIn(new DateTime(2026, 12, 3, 13, 10, 0, DateTimeKind.Utc), Now, Utc));
    }

    [Fact]
    public void Older_dates_in_this_year_show_day_and_month_only()
    {
        Assert.Equal("12 Nov, 10:40", AccountDisplay.LastSignIn(new DateTime(2026, 11, 12, 10, 40, 0, DateTimeKind.Utc), Now, Utc));
    }

    [Fact]
    public void Dates_from_an_earlier_year_include_the_year()
    {
        Assert.Equal("30 Dec 2025, 09:05", AccountDisplay.LastSignIn(new DateTime(2025, 12, 30, 9, 5, 0, DateTimeKind.Utc), Now, Utc));
    }

    [Fact]
    public void Today_is_judged_in_the_PC_time_zone_not_in_UTC()
    {
        // 23:30 UTC on 3 Dec is 07:30 on 4 Dec in UTC+8: "Today" for a person in that zone.
        var plus8 = TimeZoneInfo.CreateCustomTimeZone("test+8", TimeSpan.FromHours(8), "t", "t");
        Assert.Equal("Today, 07:30", AccountDisplay.LastSignIn(new DateTime(2026, 12, 3, 23, 30, 0, DateTimeKind.Utc), Now, plus8));
    }

    [Theory]
    [InlineData(0, "No accounts")]
    [InlineData(1, "1 account")]
    [InlineData(132, "132 accounts")]
    public void The_count_line_has_a_singular_and_a_plural(int count, string expected)
    {
        Assert.Equal(expected, AccountDisplay.CountText(count, filtered: false));
    }

    [Fact]
    public void A_filtered_count_says_match()
    {
        Assert.Equal("2 accounts match", AccountDisplay.CountText(2, filtered: true));
        Assert.Equal("1 account matches", AccountDisplay.CountText(1, filtered: true));
        Assert.Equal("No accounts match", AccountDisplay.CountText(0, filtered: true));
    }
}

[Trait("Category", "Fast")]
public sealed class AccountRowActionsTests
{
    private static AccountSummary Row(long id = 5, UserStatus status = UserStatus.Active, bool locked = false) =>
        new(id, "u", "User", new HashSet<Role> { Role.Student }, status, locked, false, null);

    [Fact]
    public void An_active_account_can_be_reset_and_deactivated_but_not_reactivated()
    {
        var a = AccountRowActions.For(Row(), currentUserId: 1);
        Assert.True(a.CanReset);
        Assert.True(a.CanDeactivate);
        Assert.False(a.CanReactivate);
        Assert.False(a.ResetInline);
        Assert.True(a.EditInline);
    }

    [Fact]
    public void A_locked_account_gets_Reset_password_inline_in_place_of_Edit_because_a_reset_also_unlocks()
    {
        var a = AccountRowActions.For(Row(locked: true), 1);
        Assert.True(a.ResetInline);
        Assert.False(a.EditInline);   // Edit moves into the menu: the row would otherwise be wider than the page at 1366 px
    }

    [Fact]
    public void A_deactivated_account_can_only_be_reactivated_or_edited()
    {
        var a = AccountRowActions.For(Row(status: UserStatus.Deactivated, locked: true), 1);
        Assert.False(a.CanReset);
        Assert.False(a.CanDeactivate);
        Assert.True(a.CanReactivate);
        Assert.False(a.ResetInline);
        Assert.True(a.EditInline);
    }

    [Fact]
    public void Nobody_is_offered_Deactivate_for_the_account_they_are_signed_in_with()
    {
        Assert.False(AccountRowActions.For(Row(id: 1), currentUserId: 1).CanDeactivate);
        Assert.True(AccountRowActions.For(Row(id: 2), currentUserId: 1).CanDeactivate);
        Assert.True(AccountRowActions.For(Row(id: 1), currentUserId: null).CanDeactivate);
    }
}
