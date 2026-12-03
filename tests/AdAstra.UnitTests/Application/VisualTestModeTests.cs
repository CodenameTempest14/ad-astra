using AdAstra.Application;
using Xunit;

namespace AdAstra.UnitTests.Application;

/// <summary>P02-08: `--visual-test` makes the app repeatable so a screenshot today equals a screenshot tomorrow.</summary>
[Trait("Category", "Fast")]
public class VisualTestModeTests
{
    [Fact]
    public void Without_the_flag_the_app_runs_normally_with_the_real_clock()
    {
        var mode = VisualTestMode.Parse([]);
        Assert.False(mode.Enabled);
        Assert.Same(TimeProvider.System, mode.CreateTimeProvider());
    }

    [Fact]
    public void The_flag_freezes_the_clock_at_a_fixed_moment_that_never_moves()
    {
        var mode = VisualTestMode.Parse(["--visual-test"]);
        Assert.True(mode.Enabled);

        var clock = mode.CreateTimeProvider();
        var first = clock.GetUtcNow();
        Thread.Sleep(30);                                   // real time passes, the frozen clock must not
        Assert.Equal(first, clock.GetUtcNow());
        Assert.Equal(VisualTestMode.FrozenMoment, first);
    }

    [Fact]
    public void The_frozen_clock_reports_the_same_local_time_on_every_PC()
    {
        var clock = VisualTestMode.Parse(["--visual-test"]).CreateTimeProvider();
        Assert.Equal(TimeZoneInfo.Utc, clock.LocalTimeZone);
    }

    [Fact]
    public void Window_size_is_fixed_at_1366_by_768_and_the_debug_port_has_a_default_that_can_be_changed()
    {
        var mode = VisualTestMode.Parse(["--visual-test"]);
        Assert.Equal((1366, 768), (mode.Width, mode.Height));
        Assert.Equal(9333, mode.CdpPort);
        Assert.Equal(9444, VisualTestMode.Parse(["--visual-test", "--cdp-port=9444"]).CdpPort);
    }

    [Fact]
    public void The_browser_always_draws_at_scale_1_like_the_targets_whatever_the_Windows_scale()
    {
        // s36: at 125 % Windows scaling WebView2 started at dpr 1.25 in some launches and 1 in others; every 1.25 launch gave
        // the s33 Mismatch counts (24 of 24 paired), every 1 launch a Match. Forcing scale 1 removes the race.
        var args = VisualTestMode.Parse(["--visual-test", "--cdp-port=9444"]).BrowserArguments.Split(' ');
        Assert.Contains("--force-device-scale-factor=1", args);
        Assert.Contains("--disable-gpu", args);
        Assert.Contains("--remote-debugging-port=9444", args);
        Assert.Contains("--remote-debugging-address=127.0.0.1", args);
    }

    [Fact]
    public void A_port_without_the_flag_does_nothing()
        => Assert.False(VisualTestMode.Parse(["--cdp-port=9444"]).Enabled);

    [Fact]
    public void A_bad_port_is_rejected_with_a_clear_message()
    {
        var ex = Assert.Throws<ArgumentException>(() => VisualTestMode.Parse(["--visual-test", "--cdp-port=abc"]));
        Assert.Contains("--cdp-port", ex.Message);
    }
}
