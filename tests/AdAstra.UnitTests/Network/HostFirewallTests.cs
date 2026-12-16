using AdAstra.Application.Network;
using Xunit;

namespace AdAstra.UnitTests.Network;

/// <summary>
/// P06-07: the one Windows Firewall rule that lets lab PCs reach the host. The app is not elevated and cannot add it; it shows the
/// exact command for the teacher or the installer (P09). The rule must be narrow: TCP, this one port, the local network only,
/// never the public profile (a café or hotel network).
/// </summary>
[Trait("Category", "Fast")]
public class HostFirewallTests
{
    [Fact]
    public void The_add_command_opens_one_tcp_port_inbound_for_the_local_subnet_on_private_and_domain_networks_only()
    {
        var command = HostFirewall.AddRuleCommand(47443);

        Assert.Equal(
            "netsh advfirewall firewall add rule name=\"Ad Astra Host\" dir=in action=allow protocol=TCP localport=47443 remoteip=LocalSubnet profile=private,domain",
            command);
    }

    [Fact]
    public void The_command_never_includes_the_public_profile_or_any_remote_address()
    {
        var command = HostFirewall.AddRuleCommand(50000);

        Assert.DoesNotContain("public", command, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("remoteip=any", command, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("remoteip=LocalSubnet", command);
    }

    [Fact]
    public void The_remove_command_names_the_same_rule()
    {
        Assert.Equal("netsh advfirewall firewall delete rule name=\"Ad Astra Host\"", HostFirewall.RemoveRuleCommand());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1023)]
    [InlineData(65536)]
    [InlineData(-1)]
    public void A_port_outside_the_settings_range_gets_no_command(int port)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => HostFirewall.AddRuleCommand(port));
    }
}
