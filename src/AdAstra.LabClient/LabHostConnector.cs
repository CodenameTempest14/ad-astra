using AdAstra.Application.Network;

namespace AdAstra.LabClient;

/// <summary>
/// The lab PC's real <see cref="IHostConnector"/> (P06-UI-01): an <see cref="HttpHostClient"/> pinned by the typed code (D-046), sent
/// as this PC's Windows name (the host binds a session to it, D-047). The caller disposes the client when it lets it go.
/// </summary>
public sealed class LabHostConnector : IHostConnector
{
    public IHostClient Open(Uri hostAddress, string connectionCode) => new HttpHostClient(hostAddress, connectionCode, Environment.MachineName);
}
