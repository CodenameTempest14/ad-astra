using System.Globalization;
using AdAstra.Application.Settings;

namespace AdAstra.Application.Network;

// P06-UI-01: the state and the rules of the lab PC's "connect to the teacher's PC" screen (template lab-connect-to-host), kept out
// of the Razor file so they are tested without a window (like LoginViewModel). The page only binds fields and shows what this says.

/// <summary>Opens a client to one host. The lab PC's real one builds an <c>HttpHostClient</c> pinned by the code (D-046).</summary>
public interface IHostConnector
{
    /// <param name="hostAddress">An https address with its port, as <see cref="LabConnectViewModel.TryParseAddress"/> gives it.</param>
    /// <param name="connectionCode">A well-formed code in its written form (<see cref="ConnectionCode.TryNormalize"/>).</param>
    IHostClient Open(Uri hostAddress, string connectionCode);
}

public enum LabConnectState
{
    /// <summary>The form, nothing tried yet (or a field was refused before anything was sent).</summary>
    Form,
    Connecting,
    Connected,
    /// <summary>The host was asked and the link failed: the form again, with what went wrong and what to do.</summary>
    Failed,
}

/// <summary>
/// The connect screen: an address and a connection code typed in four boxes, checked here before anything is sent, then one
/// ping through a client pinned to the code (<see cref="IHostConnector"/>). Connected keeps that client for the next screen.
/// Nothing is written to disk: the address and the code live only in this object (P06-13; a restart asks again).
/// </summary>
public sealed class LabConnectViewModel(IHostConnector connector, int defaultPort = AppSettings.DefaultHostPort) : IDisposable
{
    public const int CodeGroupCount = 4;
    public const int CodeGroupLength = 4;

    public const string AddressMissing = "Enter the address of the teacher's PC.";
    public const string AddressMalformed = "Type an address like 192.168.1.10 or 192.168.1.10:47443.";
    public const string CodeMissing = "Enter the connection code.";
    public const string CodeMalformed = "The code has 16 letters and digits. Check it on the teacher's PC.";
    public const string UnreachableTitle = "The teacher's PC did not answer";
    public const string UnreachableFix = "Check the address, that Ad Astra is open on the teacher's PC, and that this PC is on the classroom network.";
    public const string WrongHostTitle = "This is not the teacher's PC for that code";
    public const string WrongHostFix = "Check the connection code and the address on the teacher's PC, then try again.";
    public const string RefusedTitle = "The teacher's PC refused the connection";
    public const string RefusedFix = "Ask your teacher.";

    private readonly string[] _groups = ["", "", "", ""];

    public string Address { get; set; } = "";

    /// <summary>What one of the four code boxes shows (capitals; what the student typed, even a character the code never uses).</summary>
    public string CodeGroup(int index) => _groups[index];

    /// <summary>The four boxes, live (the screen reads them again after each change).</summary>
    public IReadOnlyList<string> CodeGroups => _groups;

    /// <summary>The four boxes joined with dashes, as typed.</summary>
    public string Code => string.Join('-', _groups);

    public LabConnectState State { get; private set; }
    public string? AddressProblem { get; private set; }
    public string? CodeProblem { get; private set; }

    /// <summary>After a failed link: what went wrong (the alert's heading) and what to do; null otherwise.</summary>
    public string? FailureTitle { get; private set; }
    public string? FailureFix { get; private set; }

    /// <summary>When connected: the host as <c>address:port</c>, for the screen; null otherwise.</summary>
    public string? ConnectedTo { get; private set; }

    /// <summary>When connected: the pinned client the next screen (sign-in, P07) uses; null otherwise.</summary>
    public IHostClient? Client { get; private set; }

    /// <summary>
    /// A box's new text. Spaces and dashes are dropped and letters shown in capitals; more than four characters (a paste) run on
    /// into the next boxes, and what does not fit in the last box is dropped. Gives the box to move to (the one after the last
    /// full box, or the box where a paste ended), or null to stay.
    /// </summary>
    public int? SetCodeGroup(int index, string? typed)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, CodeGroupCount);

        var text = new string((typed ?? "").Where(c => c is not (' ' or '-')).Select(char.ToUpperInvariant).ToArray());
        var box = index;
        _groups[box] = text.Length > CodeGroupLength ? text[..CodeGroupLength] : text;
        var rest = text.Length > CodeGroupLength ? text[CodeGroupLength..] : "";
        while (rest.Length > 0 && box < CodeGroupCount - 1)
        {
            box++;
            _groups[box] = rest.Length > CodeGroupLength ? rest[..CodeGroupLength] : rest;
            rest = rest.Length > CodeGroupLength ? rest[CodeGroupLength..] : "";
        }

        if (_groups[box].Length == CodeGroupLength) return box < CodeGroupCount - 1 ? box + 1 : null;
        return box != index ? box : null;
    }

    public async Task<LabConnectState> ConnectAsync(CancellationToken cancellationToken)
    {
        if (State == LabConnectState.Connecting) return State;   // set before the first await, so a double press is caught

        FailureTitle = FailureFix = null;
        AddressProblem = string.IsNullOrWhiteSpace(Address) ? AddressMissing
            : TryParseAddress(Address, defaultPort, out _) ? null : AddressMalformed;
        CodeProblem = _groups.All(g => g.Length == 0) ? CodeMissing
            : ConnectionCode.TryNormalize(Code, out _) ? null : CodeMalformed;
        if (AddressProblem is not null || CodeProblem is not null)
        {
            State = LabConnectState.Form;
            return State;
        }

        TryParseAddress(Address, defaultPort, out var address);
        ConnectionCode.TryNormalize(Code, out var code);
        LetClientGo();
        State = LabConnectState.Connecting;
        var client = connector.Open(address, code);
        try
        {
            var answer = await client.PingAsync(cancellationToken);
            if (answer.IsOk)
            {
                Client = client;
                ConnectedTo = $"{address.Host}:{address.Port.ToString(CultureInfo.InvariantCulture)}";
                State = LabConnectState.Connected;
                return State;
            }

            (FailureTitle, FailureFix) = answer.Error switch
            {
                HostCallError.Unreachable => (UnreachableTitle, UnreachableFix),
                HostCallError.WrongHost => (WrongHostTitle, WrongHostFix),
                _ => (RefusedTitle, answer.Message ?? RefusedFix),
            };
            (client as IDisposable)?.Dispose();
            State = LabConnectState.Failed;
            return State;
        }
        catch
        {
            (client as IDisposable)?.Dispose();
            State = LabConnectState.Form;
            throw;
        }
    }

    /// <summary>Back to the form, the fields kept; the client is let go.</summary>
    public void ChangeConnection()
    {
        LetClientGo();
        State = LabConnectState.Form;
    }

    /// <summary>
    /// What a student may type as the teacher's PC: an IPv4 address, a name, or an IPv6 address in brackets, with an optional
    /// <c>:port</c> (1–65535; <paramref name="defaultPort"/> when there is none) and an optional <c>https://</c> in front. Never
    /// plain HTTP (D-046), no path, query or user name. Gives the https address with its port.
    /// </summary>
    public static bool TryParseAddress(string? typed, int defaultPort, out Uri address)
    {
        address = null!;
        var text = (typed ?? "").Trim();
        if (text.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) text = text["https://".Length..];
        else if (text.Contains("://", StringComparison.Ordinal)) return false;
        if (text.EndsWith('/')) text = text[..^1];
        if (text.Length == 0 || text.IndexOfAny(['/', '\\', '?', '#', '@', ' ']) >= 0) return false;

        string host;
        var port = defaultPort;
        string? portText = null;
        if (text.StartsWith('['))
        {
            var end = text.IndexOf(']', StringComparison.Ordinal);
            if (end < 0) return false;
            host = text[1..end];
            var after = text[(end + 1)..];
            if (after.Length > 0)
            {
                if (after[0] != ':') return false;
                portText = after[1..];
            }
            if (Uri.CheckHostName(host) != UriHostNameType.IPv6) return false;
        }
        else
        {
            var colon = text.IndexOf(':', StringComparison.Ordinal);
            if (colon >= 0)
            {
                if (text.LastIndexOf(':') != colon) return false;   // a bare IPv6 address: the port could not be told apart
                portText = text[(colon + 1)..];
                host = text[..colon];
            }
            else host = text;
            if (Uri.CheckHostName(host) is not (UriHostNameType.IPv4 or UriHostNameType.Dns)) return false;
        }

        if (portText is not null
            && !(int.TryParse(portText, NumberStyles.None, CultureInfo.InvariantCulture, out port) && port is >= 1 and <= 65535))
            return false;

        address = new UriBuilder(Uri.UriSchemeHttps, host, port).Uri;
        return true;
    }

    public void Dispose() => LetClientGo();

    private void LetClientGo()
    {
        (Client as IDisposable)?.Dispose();
        Client = null;
        ConnectedTo = null;
    }
}
