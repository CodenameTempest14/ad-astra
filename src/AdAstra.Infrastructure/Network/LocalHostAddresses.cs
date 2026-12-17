using System.Net.NetworkInformation;
using AdAstra.Application.Network;

namespace AdAstra.Infrastructure.Network;

/// <summary>The private IPv4 addresses of this PC's adapters that are up (P06-UI-03), in adapter order, each once. A failure to read adapters is an empty list, never a crash.</summary>
public sealed class LocalHostAddresses : IHostAddresses
{
    public IReadOnlyList<string> Current()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType is not NetworkInterfaceType.Loopback and not NetworkInterfaceType.Tunnel)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses.Select(a => a.Address))
                .Where(HostAddressFilter.IsClassroomAddress)
                .Select(a => a.ToString())
                .Distinct()
                .ToList();
        }
        catch (NetworkInformationException)
        {
            return [];
        }
    }
}
