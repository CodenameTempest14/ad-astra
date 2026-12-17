namespace AdAstra.Application.Network;

/// <summary>
/// What the connection indicator shows (P06-UI-02). <see cref="Tone"/> is a Tabler colour name (success, warning, danger);
/// <see cref="Bars"/> is how many of the three signal bars are lit; <see cref="Moving"/> means the bars pulse (reconnecting);
/// <see cref="Spoken"/> is the sentence a screen reader reads (the visible label is shorter).
/// </summary>
public sealed record ConnectionLook(string Tone, int Bars, string Label, bool Moving, string Spoken);

/// <summary>
/// The words and colours of the lab PC's connection indicator (template <c>connection-status-indicator</c>), kept out of the Razor
/// file so they are tested without a window. The link's three statuses and the queue size give four looks:
/// <list type="bullet">
/// <item>Online: green, three bars; "Online", or "Online – N queued" while submissions are still being sent.</item>
/// <item>Reconnecting with nothing queued: amber, one bar, moving.</item>
/// <item>Reconnecting with work queued: "Offline – N queued", red, one bar, still (the work is safe on this PC and goes when the link returns).</item>
/// <item>Wrong host (D-046): "Wrong PC", red, no bars, still: nothing retries it, the student checks the address and the code.</item>
/// </list>
/// Every look has its own words: colour is never the only signal.
/// </summary>
public static class ConnectionStatusViewModel
{
    public static ConnectionLook Describe(HostLinkStatus status, int queued)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(queued);
        var waiting = queued > 0 ? $" – {queued} queued" : "";
        return status switch
        {
            HostLinkStatus.Online => new("success", 3, "Online" + waiting, false,
                queued > 0 ? $"Connected to the teacher's PC. {queued} submissions are waiting to be sent." : "Connected to the teacher's PC."),
            HostLinkStatus.Reconnecting when queued == 0 => new("warning", 1, "Reconnecting…", true,
                "Lost the teacher's PC. Trying again automatically."),
            HostLinkStatus.Reconnecting => new("danger", 1, "Offline" + waiting, false,
                $"Offline. {queued} submissions are saved on this PC and will be sent when the teacher's PC answers; trying again automatically."),
            HostLinkStatus.WrongHost => new("danger", 0, "Wrong PC" + waiting, false,
                "This is not the teacher's PC for this exam. Check the address and the connection code."
                + (queued > 0 ? $" {queued} submissions are saved on this PC." : "")),
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
        };
    }
}
