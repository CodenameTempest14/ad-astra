using AdAstra.Application.Network;
using Xunit;

namespace AdAstra.UnitTests.Network;

/// <summary>
/// P06-UI-02: what the lab PC's connection indicator says for each link status and queue size. The template gives three looks
/// (online green, reconnecting amber and moving, offline with work queued red with the count); the wrong host (D-046) is a fourth,
/// red, because nothing retries it. The words must carry the state without the colour.
/// </summary>
[Trait("Category", "Fast")]
public class ConnectionStatusViewModelTests
{
    [Fact]
    public void Online_with_nothing_waiting_is_green_with_all_three_bars_and_standing_still()
    {
        var look = ConnectionStatusViewModel.Describe(HostLinkStatus.Online, queued: 0);
        Assert.Equal("success", look.Tone);
        Assert.Equal(3, look.Bars);
        Assert.Equal("Online", look.Label);
        Assert.False(look.Moving);
    }

    [Fact]
    public void Online_with_submissions_still_waiting_says_how_many_without_turning_red()
    {
        var look = ConnectionStatusViewModel.Describe(HostLinkStatus.Online, queued: 2);
        Assert.Equal("success", look.Tone);
        Assert.Equal("Online – 2 queued", look.Label);
    }

    [Fact]
    public void Reconnecting_with_an_empty_queue_is_amber_one_bar_and_moving()
    {
        var look = ConnectionStatusViewModel.Describe(HostLinkStatus.Reconnecting, queued: 0);
        Assert.Equal("warning", look.Tone);
        Assert.Equal(1, look.Bars);
        Assert.Equal("Reconnecting…", look.Label);
        Assert.True(look.Moving);
    }

    [Fact]
    public void Reconnecting_with_work_queued_is_offline_red_with_the_count()
    {
        var look = ConnectionStatusViewModel.Describe(HostLinkStatus.Reconnecting, queued: 3);
        Assert.Equal("danger", look.Tone);
        Assert.Equal(1, look.Bars);
        Assert.Equal("Offline – 3 queued", look.Label);
        Assert.False(look.Moving);
    }

    [Fact]
    public void The_wrong_host_is_red_with_no_bars_and_never_moves_because_nothing_retries_it()
    {
        var look = ConnectionStatusViewModel.Describe(HostLinkStatus.WrongHost, queued: 0);
        Assert.Equal("danger", look.Tone);
        Assert.Equal(0, look.Bars);
        Assert.Equal("Wrong PC", look.Label);
        Assert.False(look.Moving);
    }

    [Fact]
    public void The_wrong_host_with_work_queued_still_shows_the_count()
    {
        Assert.Equal("Wrong PC – 1 queued", ConnectionStatusViewModel.Describe(HostLinkStatus.WrongHost, queued: 1).Label);
    }

    [Fact]
    public void A_negative_count_is_a_bug_in_the_caller_not_a_label()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ConnectionStatusViewModel.Describe(HostLinkStatus.Online, queued: -1));
    }

    [Fact]
    public void Every_status_has_a_different_label_so_colour_is_never_the_only_signal()
    {
        var labels = Enum.GetValues<HostLinkStatus>().Select(s => ConnectionStatusViewModel.Describe(s, queued: 0).Label).ToList();
        Assert.Equal(labels.Count, labels.Distinct().Count());
    }

    [Fact]
    public void The_screen_reader_sentence_explains_the_automatic_retry_while_the_link_is_down()
    {
        Assert.Contains("trying again", ConnectionStatusViewModel.Describe(HostLinkStatus.Reconnecting, queued: 2).Spoken);
        Assert.DoesNotContain("trying again", ConnectionStatusViewModel.Describe(HostLinkStatus.WrongHost, queued: 2).Spoken);
    }
}
