<#
.SYNOPSIS
  Adds, shows or removes the Windows Firewall rule that lets lab PCs reach the Ad Astra host (P06-07).

.DESCRIPTION
  Run by the OWNER in an ELEVATED PowerShell (Run as administrator); the app itself is not elevated and cannot do this.
  The rule is narrow on purpose: TCP, the one host port, the local subnet only, private and domain networks only.
  The command it runs is the same text the app writes to its log (HostFirewall.AddRuleCommand), so the two cannot drift.
  The installer (P09) will do the same job for a real classroom PC.

.PARAMETER Action
  Add (default), Show or Remove.

.PARAMETER Port
  The host port (1024-65535). Default 47443 = AppSettings.DefaultHostPort; use the HostPort of settings.json if you changed it.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File tools\host-firewall.ps1 -Action Add
#>
param(
    [ValidateSet('Add', 'Show', 'Remove')] [string] $Action = 'Add',
    [ValidateRange(1024, 65535)] [int] $Port = 47443
)

$ruleName = 'Ad Astra Host'
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)

if ($Action -ne 'Show' -and -not $isAdmin) {
    Write-Host "This needs an elevated PowerShell (Run as administrator). Nothing was changed." -ForegroundColor Yellow
    exit 1
}

switch ($Action) {
    'Show' {
        netsh advfirewall firewall show rule name="$ruleName"
    }
    'Remove' {
        netsh advfirewall firewall delete rule name="$ruleName"
    }
    'Add' {
        # One rule of this name only: a changed port must not leave the old one open.
        netsh advfirewall firewall delete rule name="$ruleName" | Out-Null
        netsh advfirewall firewall add rule name="$ruleName" dir=in action=allow protocol=TCP localport=$Port remoteip=LocalSubnet profile=private,domain
        Write-Host "Rule '$ruleName' added for TCP port $Port (local subnet, private and domain networks)." -ForegroundColor Green
    }
}
