using System.ComponentModel;
using System.Diagnostics;
using AdAstra.Application.Network;

namespace AdAstra.Infrastructure.Network;

/// <summary>
/// Asks Windows Firewall whether the rule "Ad Astra Host" exists, with <c>netsh advfirewall firewall show rule</c> (reading rules needs no administrator).
/// It only reads: it never adds or changes a rule (the app is not elevated; the teacher or the installer runs the add command). A missing netsh, a
/// refusal or a timeout is null, which the screen shows as "could not be checked".
/// </summary>
public sealed class NetshFirewallProbe : IFirewallProbe
{
    public async Task<FirewallProbeResult?> ShowRuleAsync(CancellationToken cancellation)
    {
        var start = new ProcessStartInfo("netsh", ["advfirewall", "firewall", "show", "rule", $"name={HostFirewall.RuleName}"])
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        try
        {
            using var process = Process.Start(start);
            if (process is null) return null;
            try
            {
                var output = await process.StandardOutput.ReadToEndAsync(cancellation);
                await process.WaitForExitAsync(cancellation);
                return new FirewallProbeResult(process.ExitCode, output);
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(true); } catch (InvalidOperationException) { }
                return null;
            }
        }
        catch (Win32Exception)
        {
            return null;
        }
    }
}
