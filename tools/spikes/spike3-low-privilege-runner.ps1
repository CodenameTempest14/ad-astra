#Requires -RunAsAdministrator
<#
.SYNOPSIS
  Ad Astra Phase 6, spike 3 (D-035): can student code on the teacher's PC run as a separate low-privilege local
  account that cannot read the Ad Astra data folder?

.DESCRIPTION
  Run by the OWNER in an elevated PowerShell ("Run as administrator"). It changes the machine for about a minute
  and then undoes everything:
    1. creates a temporary local account "adastra-spike3" (member of Users only, random password never shown);
    2. makes a stand-in data folder in YOUR profile (%LOCALAPPDATA%\AdAstraSpike3-data\secret.txt) and a work folder
       C:\AdAstraSpike3\work that only the temporary account may write to;
    3. starts cmd.exe AS that account; it tries to (a) read the stand-in secret, (b) list the real
       %LOCALAPPDATA%\AdAstra folder (read-only attempt, changes nothing), (c) write a file in its own work folder;
    4. prints a verdict and saves it to %TEMP%\adastra-spike3-result.txt;
    5. deletes the account, its profile (if Windows made one) and both folders, even if a step failed.
  Your real Ad Astra data is never written, moved or deleted.

  Not covered here: the firewall rule for that account (D-035 second half) and a compiled program instead of cmd.

.NOTES
  Paste the whole output (or the result file) back into the Claude session.
#>
$ErrorActionPreference = 'Stop'

$user        = 'adastra-spike3'
$root        = 'C:\AdAstraSpike3'
$work        = Join-Path $root 'work'
$standInData = Join-Path $env:LOCALAPPDATA 'AdAstraSpike3-data'
$realData    = Join-Path $env:LOCALAPPDATA 'AdAstra'
$resultFile  = Join-Path $env:TEMP 'adastra-spike3-result.txt'
$lines       = New-Object System.Collections.Generic.List[string]
function Say([string]$text) { $lines.Add($text); Write-Host $text }

Say "Ad Astra spike 3 - $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')"
Say "Windows: $((Get-CimInstance Win32_OperatingSystem).Caption) $([Environment]::OSVersion.Version)"
Say "Run by: $([System.Security.Principal.WindowsIdentity]::GetCurrent().Name)"
Say "Real data folder exists: $(Test-Path $realData)"

$seclogon = Get-Service seclogon -ErrorAction SilentlyContinue
Say "Secondary Logon service: $(if ($seclogon) { "$($seclogon.Status), start type $($seclogon.StartType)" } else { 'not found' })"

if (Get-LocalUser -Name $user -ErrorAction SilentlyContinue) {
    Say "STOP: an account named $user already exists (an earlier run did not clean up). Remove it first: Remove-LocalUser $user"
    $lines | Set-Content $resultFile; exit 1
}

$sid = $null
try {
    # 1. temporary account with a random password nobody sees
    $bytes = New-Object byte[] 24
    [System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    $plain = [Convert]::ToBase64String($bytes) + 'aA1!'
    $secure = ConvertTo-SecureString $plain -AsPlainText -Force
    $account = New-LocalUser -Name $user -Password $secure -AccountNeverExpires -PasswordNeverExpires `
        -UserMayNotChangePassword -Description 'Ad Astra spike 3 (temporary)'   # Windows allows at most 48 characters (first run, s94)
    $sid = $account.SID.Value
    Add-LocalGroupMember -SID 'S-1-5-32-545' -Member $user   # Users (by SID: the name differs per Windows language)
    Say "Created account $user ($sid), member of Users only."

    # 2. folders
    New-Item -ItemType Directory -Path $work -Force | Out-Null
    & icacls.exe $work /grant "${user}:(OI)(CI)M" | Out-Null
    New-Item -ItemType Directory -Path $standInData -Force | Out-Null
    Set-Content -Path (Join-Path $standInData 'secret.txt') -Value 'SPIKE3-SECRET-7d2e'
    Say "Stand-in data: $standInData\secret.txt (inherits your profile's permissions)"

    $probe = Join-Path $work 'probe.cmd'
    $out   = Join-Path $work 'result.txt'
    $probeText = @(
        '@echo off'
        "whoami > `"$out`""
        "echo --- read stand-in data: >> `"$out`""
        "type `"$standInData\secret.txt`" >> `"$out`" 2>&1"
        "echo --- list real data folder: >> `"$out`""
        "dir /b `"$realData`" >> `"$out`" 2>&1"
        "echo --- write own work folder: >> `"$out`""
        "echo ok > `"$work\written.txt`" && echo WROTE >> `"$out`""
    )
    Set-Content -Path $probe -Value $probeText -Encoding Ascii

    # 3. run it as the temporary account
    $credential = New-Object System.Management.Automation.PSCredential($user, $secure)
    $process = Start-Process -FilePath "$env:SystemRoot\System32\cmd.exe" -ArgumentList '/c', "`"$probe`"" `
        -Credential $credential -WorkingDirectory $work -PassThru
    if (-not $process.WaitForExit(30000)) { $process.Kill(); Say 'The probe did not finish in 30 s and was stopped.' }
    Say "Probe exit code: $($process.ExitCode)"

    # 4. verdict
    $text = if (Test-Path $out) { Get-Content $out -Raw } else { '' }
    Say '--- what the probe wrote (as the temporary account) ---'
    Say $text.TrimEnd()
    Say '--- verdict ---'
    $ranAs    = $text -match [regex]::Escape($user)
    $leaked   = $text -match 'SPIKE3-SECRET-7d2e'
    $wrote    = Test-Path (Join-Path $work 'written.txt')
    Say "Ran as the temporary account:          $(if ($ranAs) { 'YES' } else { 'NO (see output)' })"
    Say "Stand-in secret readable by it:        $(if ($leaked) { 'YES - FAIL' } else { 'no - PASS' })"
    Say "Could write its own work folder:       $(if ($wrote) { 'yes - PASS' } else { 'NO - FAIL' })"
    Say 'Real data folder listing: see the "list real data folder" lines above (expected: Access is denied).'
}
catch {
    Say "ERROR: $($_.Exception.Message)"
}
finally {
    # 5. undo everything
    try { if (Get-LocalUser -Name $user -ErrorAction SilentlyContinue) { Remove-LocalUser -Name $user; Say "Removed account $user." } } catch { Say "Could not remove account: $($_.Exception.Message)" }
    try {
        if ($sid) {
            $userProfile = Get-CimInstance Win32_UserProfile | Where-Object { $_.SID -eq $sid }
            if ($userProfile) { $userProfile | Remove-CimInstance; Say 'Removed its Windows profile.' } else { Say 'No Windows profile was created for it.' }
        }
    } catch { Say "Could not remove its profile: $($_.Exception.Message)" }
    foreach ($folder in @($root, $standInData)) {
        try { if (Test-Path $folder) { Remove-Item $folder -Recurse -Force; Say "Removed $folder." } } catch { Say "Could not remove ${folder}: $($_.Exception.Message)" }
    }
    $lines | Set-Content $resultFile
    Write-Host "Saved to $resultFile - paste it into the Claude session."
}
