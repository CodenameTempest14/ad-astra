using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace AdAstra.Application.Network;

// P06-UI-03 (F-PLT-04): the "Classroom network" group of the teacher PC's settings. What it shows is read from the running host, never typed:
// the addresses lab PCs type, the port, the connection code (D-046), whether Windows Firewall lets lab PCs in, how many lab PCs are signed in.
// The screen only binds a HostNetworkView; the rules and the words are here, so they are tested without a browser.

/// <summary>What the Windows Firewall rule "Ad Astra Host" (<see cref="HostFirewall.RuleName"/>) does for the host's port.</summary>
public enum FirewallState
{
    /// <summary>An enabled allow rule covers the port.</summary>
    Open,
    /// <summary>No rule of that name.</summary>
    NotSet,
    /// <summary>A rule exists but does not allow this port (another port, or a block rule).</summary>
    OtherPort,
    /// <summary>The rule exists but is turned off.</summary>
    Disabled,
    /// <summary>The check could not run, or its answer could not be read.</summary>
    NotChecked,
}

/// <summary>What <c>netsh advfirewall firewall show rule</c> answered: its exit code (0 = a rule was found, 1 = none) and its text.</summary>
public sealed record FirewallProbeResult(int ExitCode, string Output);

/// <summary>The addresses of this PC that lab PCs can type (private IPv4 of adapters that are up).</summary>
public interface IHostAddresses { IReadOnlyList<string> Current(); }

/// <summary>Asks Windows about the rule. Null = it could not be asked (no netsh, timed out, refused).</summary>
public interface IFirewallProbe { Task<FirewallProbeResult?> ShowRuleAsync(CancellationToken cancellation); }

/// <summary>How many lab PCs have a signed-in session right now. Null = the signed-in person may not see lab PCs.</summary>
public interface IConnectedLabPcs { Task<int?> CountAsync(); }

/// <summary>What the "Classroom network" group shows. <see cref="Port"/>, <see cref="Code"/> and <see cref="LabPcsConnected"/> are null while the host is not running.</summary>
public sealed record HostNetworkView(bool Running, string? Problem, IReadOnlyList<string> Addresses, string? AddressNote, int? Port, string? Code,
    FirewallState Firewall, string FirewallWords, string? FirewallCommand, int? LabPcsConnected);

/// <summary>Reads the text of <c>netsh advfirewall firewall show rule name="Ad Astra Host"</c>. Only the exit code and the English field names are used: any other language is NotChecked, never a guess.</summary>
public static class FirewallRuleReader
{
    public static FirewallState Read(FirewallProbeResult? result, int port)
    {
        if (result is null) return FirewallState.NotChecked;
        if (result.ExitCode != 0) return result.ExitCode == 1 ? FirewallState.NotSet : FirewallState.NotChecked;

        string? enabled = null, localPort = null, action = null;
        foreach (var line in result.Output.Split('\n'))
        {
            var colon = line.IndexOf(':');
            if (colon < 0) continue;
            var key = line[..colon].Trim();
            var value = line[(colon + 1)..].Trim();
            if (key.Equals("Enabled", StringComparison.Ordinal)) enabled ??= value;
            else if (key.Equals("LocalPort", StringComparison.Ordinal)) localPort ??= value;
            else if (key.Equals("Action", StringComparison.Ordinal)) action ??= value;
        }
        if (enabled is null || localPort is null || action is null) return FirewallState.NotChecked;
        if (!enabled.Equals("Yes", StringComparison.OrdinalIgnoreCase)) return FirewallState.Disabled;
        return action.Equals("Allow", StringComparison.OrdinalIgnoreCase) && Covers(localPort, port) ? FirewallState.Open : FirewallState.OtherPort;
    }

    /// <summary>"Any", "47443", "80,47443" or "47000-47999".</summary>
    private static bool Covers(string ports, int port)
    {
        if (ports.Equals("Any", StringComparison.OrdinalIgnoreCase)) return true;
        foreach (var part in ports.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var dash = part.IndexOf('-');
            if (dash < 0)
            {
                if (int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var one) && one == port) return true;
            }
            else if (int.TryParse(part[..dash], NumberStyles.None, CultureInfo.InvariantCulture, out var low)
                     && int.TryParse(part[(dash + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var high) && port >= low && port <= high)
            {
                return true;
            }
        }
        return false;
    }
}

/// <summary>Which of this PC's addresses are worth showing: private IPv4 (10/8, 172.16/12, 192.168/16). Loopback, link-local (169.254), public and IPv6 are not what a lab PC types.</summary>
public static class HostAddressFilter
{
    public static bool IsClassroomAddress(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork) return false;
        var b = address.GetAddressBytes();
        return b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168);
    }
}

public sealed class HostNetworkSettingsViewModel(HostStatus status, IHostAddresses addresses, IFirewallProbe firewall, IConnectedLabPcs labPcs)
{
    public const string NoAddressNote = "No network address was found. Connect this PC to the classroom network.";

    /// <summary>The check gives up after this long (a stuck netsh must not hold the page).</summary>
    public static readonly TimeSpan FirewallTimeout = TimeSpan.FromSeconds(5);

    public async Task<HostNetworkView> LoadAsync()
    {
        var running = status.Running;
        int? port = running ? status.Port : null;
        var list = addresses.Current();

        var state = FirewallState.NotChecked;
        if (running)
        {
            try
            {
                using var timeout = new CancellationTokenSource(FirewallTimeout);
                state = FirewallRuleReader.Read(await firewall.ShowRuleAsync(timeout.Token), status.Port);
            }
            catch (Exception)
            {
                state = FirewallState.NotChecked;
            }
        }

        var words = Words(state, port);
        var command = port is { } p && state is FirewallState.NotSet or FirewallState.OtherPort or FirewallState.Disabled ? HostFirewall.AddRuleCommand(p) : null;
        return new HostNetworkView(running, status.Problem, list, list.Count == 0 ? NoAddressNote : null, port, running ? status.ConnectionCode : null,
            state, words, command, running ? await labPcs.CountAsync() : null);
    }

    private static string Words(FirewallState state, int? port) => state switch
    {
        FirewallState.Open => string.Create(CultureInfo.InvariantCulture, $"Open. Lab PCs on the classroom network can reach port {port}."),
        FirewallState.NotSet => "Not set up. Lab PCs cannot connect until the rule is added.",
        FirewallState.OtherPort => string.Create(CultureInfo.InvariantCulture, $"The rule is for a different port than the one in use ({port})."),
        FirewallState.Disabled => "The rule exists but is turned off.",
        _ => "Could not be checked on this PC.",
    };
}

/// <summary>The lab PCs with at least one open session, counted through <see cref="LabPcService"/> (so the permission is checked there). Null when the person may not list lab PCs.</summary>
public sealed class ConnectedLabPcs(LabPcService labPcs, Accounts.ICurrentSession session) : IConnectedLabPcs
{
    public async Task<int?> CountAsync()
    {
        try
        {
            return (await labPcs.ListAsync(session.Actor)).Count(p => p.OpenSessions > 0);
        }
        catch (Accounts.NotAuthorizedException)
        {
            return null;
        }
    }
}
