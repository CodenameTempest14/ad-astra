namespace AdAstra.Application;

/// <summary>
/// `AdAstra.exe --visual-test` (P02-08): the app behaves the same on every run so a screenshot can be compared with a
/// target image (D-032). Frozen clock (D-030), fixed 1366×768 window, a localhost-only debug port for Playwright.
/// Seeded data and "animations off" are applied by the Desktop and UI layers when <see cref="Enabled"/> is true.
/// </summary>
public sealed record VisualTestMode(bool Enabled, int CdpPort)
{
    public const int DefaultCdpPort = 9333;
    public const string Flag = "--visual-test";
    private const string PortPrefix = "--cdp-port=";

    /// <summary>The moment the frozen clock shows: Monday 2026-01-12 09:30 UTC (any fixed date would do).</summary>
    public static readonly DateTimeOffset FrozenMoment = new(2026, 1, 12, 9, 30, 0, TimeSpan.Zero);

    public int Width => 1366;
    public int Height => 768;

    /// <summary>
    /// WebView2 browser arguments for visual-test mode (set as WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS by the Desktop host).
    /// A localhost-only debug port for Playwright, and --disable-gpu: paint in software like the Playwright target captures.
    /// With the GPU on, anti-aliased edges at fractional positions came out differently depending on the PC's GPU state, and
    /// three passed elements drifted to 0.9-2.9 % (s08); with it off every element matched at 0-0.002 %.
    /// --force-device-scale-factor=1: draw at scale 1 like the targets. At 125 % Windows scaling WebView2 started at
    /// dpr 1.25 in some launches and 1 in others (a start-up race outside our code); a page first laid out at 1.25 kept
    /// 1 px rounding after the pass emulated scale 1, which is exactly the s33 Mismatch (s36, 24 of 24 launches paired).
    /// </summary>
    public string BrowserArguments =>
        $"--remote-debugging-port={CdpPort} --remote-debugging-address=127.0.0.1 --disable-gpu --force-device-scale-factor=1";

    public static VisualTestMode Parse(IEnumerable<string> args)
    {
        var list = args.ToList();
        var port = DefaultCdpPort;
        var portArg = list.FirstOrDefault(a => a.StartsWith(PortPrefix, StringComparison.Ordinal));
        if (portArg is not null && !(int.TryParse(portArg[PortPrefix.Length..], out port) && port is > 1023 and < 65536))
            throw new ArgumentException($"{PortPrefix}<number> must be a port between 1024 and 65535, but was \"{portArg[PortPrefix.Length..]}\".");
        return new(list.Contains(Flag, StringComparer.Ordinal), port);
    }

    public TimeProvider CreateTimeProvider() => Enabled ? new FrozenTimeProvider(FrozenMoment) : TimeProvider.System;

    /// <summary>A clock that never moves. UTC as its local zone, so the result does not depend on the PC's time zone.</summary>
    private sealed class FrozenTimeProvider(DateTimeOffset moment) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => moment;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
