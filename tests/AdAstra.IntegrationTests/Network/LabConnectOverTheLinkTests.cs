using AdAstra.Application.Network;
using AdAstra.IntegrationTests.Academic;
using AdAstra.LabClient;
using Xunit;

namespace AdAstra.IntegrationTests.Network;

/// <summary>
/// P06-UI-01 (s104): the connect screen's rules with the lab PC's REAL connector (<see cref="LabHostConnector"/>, pinned HTTPS) against a
/// real host: the address typed as a student would (no scheme), the code typed in lower case into the first box. The scripted
/// answers are in <c>LabConnectViewModelTests</c>; this proves the pieces fit.
/// </summary>
[Trait("Category", "Integration")]
public sealed class LabConnectOverTheLinkTests : IDisposable
{
    private readonly AcademicTestBed _bed = new();

    public void Dispose() => _bed.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_hosts_own_code_connects_and_the_kept_client_still_reaches_the_host()
    {
        await using var host = await HostTestServer.StartAsync(_bed.Factory, _bed.Clock);
        using var model = new LabConnectViewModel(new LabHostConnector()) { Address = $"127.0.0.1:{host.Address.Port}" };
        model.SetCodeGroup(0, host.Code.ToLowerInvariant());

        Assert.Equal(LabConnectState.Connected, await model.ConnectAsync(Ct));
        Assert.Equal($"127.0.0.1:{host.Address.Port}", model.ConnectedTo);
        Assert.True((await model.Client!.PingAsync(Ct)).IsOk);
    }

    [Fact]
    public async Task Another_hosts_code_is_refused_as_the_wrong_pc()
    {
        await using var host = await HostTestServer.StartAsync(_bed.Factory, _bed.Clock);
        var otherCode = host.Code.StartsWith('0') ? "1111-1111-1111-1111" : "0000-0000-0000-0000";
        using var model = new LabConnectViewModel(new LabHostConnector()) { Address = $"127.0.0.1:{host.Address.Port}" };
        model.SetCodeGroup(0, otherCode);

        Assert.Equal(LabConnectState.Failed, await model.ConnectAsync(Ct));
        Assert.Equal(LabConnectViewModel.WrongHostTitle, model.FailureTitle);
        Assert.Null(model.Client);
    }
}
