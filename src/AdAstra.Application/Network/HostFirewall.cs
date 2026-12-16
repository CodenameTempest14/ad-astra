namespace AdAstra.Application.Network;

/// <summary>
/// The Windows Firewall rule that lets lab PCs reach the host (P06-07). Ad Astra runs as the teacher, not as an administrator,
/// so it cannot add the rule itself: it builds the exact command for the teacher (or the installer, P09) to run elevated. The
/// rule is narrow on purpose: TCP, the one host port, the local subnet only, private and domain networks only (never the public
/// profile, such as a café or hotel network).
/// </summary>
public static class HostFirewall
{
    /// <summary>The rule's name in Windows Firewall.</summary>
    public const string RuleName = "Ad Astra Host";

    /// <summary>The command that adds the rule for <paramref name="port"/> (1024 to 65535, the range the settings file accepts).</summary>
    public static string AddRuleCommand(int port)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(port, 1024);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(port, 65535);
        return string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"netsh advfirewall firewall add rule name=\"{RuleName}\" dir=in action=allow protocol=TCP localport={port} remoteip=LocalSubnet profile=private,domain");
    }

    /// <summary>The command that removes the rule again (all rules of that name, so a changed port leaves nothing behind).</summary>
    public static string RemoveRuleCommand() => $"netsh advfirewall firewall delete rule name=\"{RuleName}\"";
}
