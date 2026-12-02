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
