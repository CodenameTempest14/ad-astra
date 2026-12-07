namespace AdAstra.UI.Components.Tabs;

/// <summary>
/// Arrow-key movement for a row of choices where only the chosen one is in the Tab order (the "roving tabindex" pattern of the
/// WAI-ARIA tabs and radio-group examples). Used by <c>AppTabs</c> and <c>SegmentedControl</c>. Disabled choices are skipped;
/// moving past either end wraps around. Home and End go to the first and last enabled choice.
/// </summary>
public static class RovingSelection
{
    /// <summary>
    /// The index chosen after <paramref name="key"/> (a DOM key name such as "ArrowRight"), or null when the key does not move the
    /// choice (another key, or nothing enabled). <paramref name="disabled"/> has one entry per choice.
    /// </summary>
    public static int? Move(IReadOnlyList<bool> disabled, int current, string key)
    {
        var count = disabled.Count;
        if (count == 0 || disabled.All(d => d)) return null;
        switch (key)
        {
            case "Home":
                return Scan(disabled, -1, +1);
            case "End":
                return Scan(disabled, count, -1);
            case "ArrowRight" or "ArrowDown":
                return Scan(disabled, current, +1);
            case "ArrowLeft" or "ArrowUp":
                return Scan(disabled, current, -1);
            default:
                return null;
        }
    }

    // The first enabled index after `from` going in `step` direction, wrapping around; `from` itself is tried last.
    private static int Scan(IReadOnlyList<bool> disabled, int from, int step)
    {
        var count = disabled.Count;
        for (var i = 1; i <= count; i++)
        {
            var index = ((from + i * step) % count + count) % count;
            if (!disabled[index]) return index;
        }
        return from;
    }
}
