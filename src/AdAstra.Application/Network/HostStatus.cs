namespace AdAstra.Application.Network;

/// <summary>
/// What the classroom host is doing right now (P06-07): written by the app when it starts the host, read by the screens that
/// will show it (the live monitor, P06-21). A plain holder: it has no rules of its own.
/// </summary>
public sealed class HostStatus
{
    /// <summary>True while the server is listening.</summary>
    public bool Running { get; set; }

    /// <summary>The port listened on (0 until running).</summary>
    public int Port { get; set; }

    /// <summary>The code lab PCs type with the address (D-046), set once the certificate is loaded.</summary>
    public string? ConnectionCode { get; set; }

    /// <summary>Why the host is not running (a busy port, an unreadable certificate), or null. Shown to the teacher as it is.</summary>
    public string? Problem { get; set; }
}
