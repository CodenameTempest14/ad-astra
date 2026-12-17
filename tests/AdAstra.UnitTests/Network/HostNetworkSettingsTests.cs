using System.Net;
using AdAstra.Application.Network;
using Xunit;

namespace AdAstra.UnitTests.Network;

/// <summary>
/// P06-UI-03 (F-PLT-04): what the teacher's PC shows about its place on the classroom network: the addresses lab PCs type, the port, the
/// connection code, whether the Windows Firewall lets lab PCs in, and how many lab PCs are signed in. The screen only binds this view.
/// </summary>
[Trait("Category", "Fast")]
public class HostNetworkSettingsTests
{
    private const string Code = "ABCD-EFGH-JKMN-PQRS";

    private sealed class Addresses(params string[] list) : IHostAddresses { public IReadOnlyList<string> Current() => list; }
    private sealed class Probe(FirewallProbeResult? result, bool throws = false) : IFirewallProbe
    {
        public Task<FirewallProbeResult?> ShowRuleAsync(CancellationToken cancellation) =>
            throws ? throw new InvalidOperationException("netsh missing") : Task.FromResult(result);
    }
    private sealed class Labs(int? count) : IConnectedLabPcs { public Task<int?> CountAsync() => Task.FromResult(count); }

    private static HostStatus Running(int port = 47443) => new() { Running = true, Port = port, ConnectionCode = Code };

    private static Task<HostNetworkView> Load(HostStatus status, string[]? addresses = null, FirewallProbeResult? probe = null, int? labs = 0, bool probeThrows = false) =>
        new HostNetworkSettingsViewModel(status, new Addresses(addresses ?? ["192.168.1.10"]), new Probe(probe, probeThrows), new Labs(labs)).LoadAsync();

    private static FirewallProbeResult Rule(string enabled = "Yes", string port = "47443", string action = "Allow") => new(0,
        $"Rule Name:                            Ad Astra Host\r\n----------------------------------------------------------------------\r\nEnabled:                              {enabled}\r\n" +
        $"Direction:                            In\r\nProfiles:                             Domain,Private\r\nProtocol:                             TCP\r\nLocalPort:                            {port}\r\n" +
        $"RemotePort:                           Any\r\nAction:                               {action}\r\nOk.\r\n");

    private static readonly FirewallProbeResult NoRule = new(1, "No rules match the specified criteria.\r\n");

    [Fact]
    public async Task A_running_host_shows_its_addresses_port_code_and_connected_lab_PCs()
    {
        var view = await Load(Running(), ["192.168.1.10", "10.0.0.5"], Rule(), labs: 3);

        Assert.True(view.Running);
        Assert.Equal(["192.168.1.10", "10.0.0.5"], view.Addresses);
        Assert.Equal(47443, view.Port);
        Assert.Equal(Code, view.Code);
        Assert.Equal(3, view.LabPcsConnected);
        Assert.Null(view.Problem);
    }

    [Fact]
    public async Task A_host_that_did_not_start_shows_the_problem_and_no_port_code_or_lab_count()
    {
        var view = await Load(new HostStatus { Running = false, Port = 47443, ConnectionCode = Code, Problem = "Port 47443 is used by another program." }, probe: NoRule, labs: 2);

        Assert.False(view.Running);
        Assert.Equal("Port 47443 is used by another program.", view.Problem);
        Assert.Null(view.Port);
        Assert.Null(view.Code);
        Assert.Null(view.LabPcsConnected);
        Assert.Null(view.FirewallCommand);
    }

    [Fact]
    public async Task No_address_says_to_join_the_classroom_network()
    {
        var view = await Load(Running(), addresses: [], probe: Rule());

        Assert.Empty(view.Addresses);
        Assert.Equal("No network address was found. Connect this PC to the classroom network.", view.AddressNote);
    }

    [Fact]
    public async Task With_an_address_there_is_no_note()
    {
        Assert.Null((await Load(Running(), probe: Rule())).AddressNote);
    }

    [Fact]
    public async Task An_open_rule_for_this_port_is_Open_and_needs_no_command()
    {
        var view = await Load(Running(), probe: Rule());

        Assert.Equal(FirewallState.Open, view.Firewall);
        Assert.Equal("Open. Lab PCs on the classroom network can reach port 47443.", view.FirewallWords);
        Assert.Null(view.FirewallCommand);
    }

    [Fact]
    public async Task No_rule_is_NotSet_and_shows_the_exact_command_for_this_port()
    {
        var view = await Load(Running(50000), probe: NoRule);

        Assert.Equal(FirewallState.NotSet, view.Firewall);
        Assert.Equal("Not set up. Lab PCs cannot connect until the rule is added.", view.FirewallWords);
        Assert.Equal(HostFirewall.AddRuleCommand(50000), view.FirewallCommand);
    }

    [Fact]
    public async Task A_rule_for_another_port_is_OtherPort_and_shows_the_command()
    {
        var view = await Load(Running(47443), probe: Rule(port: "50000"));

        Assert.Equal(FirewallState.OtherPort, view.Firewall);
        Assert.Equal("The rule is for a different port than the one in use (47443).", view.FirewallWords);
        Assert.Equal(HostFirewall.AddRuleCommand(47443), view.FirewallCommand);
    }

    [Fact]
    public async Task A_rule_that_is_turned_off_is_Disabled()
    {
        var view = await Load(Running(), probe: Rule(enabled: "No"));

        Assert.Equal(FirewallState.Disabled, view.Firewall);
        Assert.Equal("The rule exists but is turned off.", view.FirewallWords);
        Assert.NotNull(view.FirewallCommand);
    }

    [Fact]
    public async Task A_check_that_could_not_run_says_so_and_never_throws()
    {
        var view = await Load(Running(), probeThrows: true);

        Assert.Equal(FirewallState.NotChecked, view.Firewall);
        Assert.Equal("Could not be checked on this PC.", view.FirewallWords);
        Assert.Null(view.FirewallCommand);
    }

    [Fact]
    public async Task No_answer_from_the_check_is_NotChecked()
    {
        Assert.Equal(FirewallState.NotChecked, (await Load(Running(), probe: null)).Firewall);
    }

    [Fact]
    public void The_reader_takes_a_port_in_a_list_or_a_range()
    {
        Assert.Equal(FirewallState.Open, FirewallRuleReader.Read(Rule(port: "80,47443"), 47443));
        Assert.Equal(FirewallState.Open, FirewallRuleReader.Read(Rule(port: "47000-47999"), 47443));
        Assert.Equal(FirewallState.OtherPort, FirewallRuleReader.Read(Rule(port: "47000-47100"), 47443));
        Assert.Equal(FirewallState.Open, FirewallRuleReader.Read(Rule(port: "47443-47500"), 47443));
        Assert.Equal(FirewallState.Open, FirewallRuleReader.Read(Rule(port: "47000-47443"), 47443));
        Assert.Equal(FirewallState.Open, FirewallRuleReader.Read(Rule(port: "Any"), 47443));
    }

    [Fact]
    public void A_block_rule_with_the_right_port_is_not_Open()
    {
        Assert.Equal(FirewallState.OtherPort, FirewallRuleReader.Read(Rule(action: "Block"), 47443));
    }

    [Fact]
    public void Output_in_another_language_that_cannot_be_read_is_NotChecked()
    {
        Assert.Equal(FirewallState.NotChecked, FirewallRuleReader.Read(new FirewallProbeResult(0, "Nom de la règle : Ad Astra Host\r\nPort local : 47443\r\n"), 47443));
    }

    [Theory]
    [InlineData("192.168.1.10", true)]
    [InlineData("10.4.0.7", true)]
    [InlineData("172.16.5.1", true)]
    [InlineData("172.31.255.1", true)]
    [InlineData("172.32.0.1", false)]
    [InlineData("127.0.0.1", false)]
    [InlineData("169.254.3.4", false)]
    [InlineData("8.8.8.8", false)]
    [InlineData("::1", false)]
    [InlineData("fe80::1", false)]
    public void Only_private_IPv4_addresses_count_as_the_classroom_network(string text, bool expected)
    {
        Assert.Equal(expected, HostAddressFilter.IsClassroomAddress(IPAddress.Parse(text)));
    }
}
