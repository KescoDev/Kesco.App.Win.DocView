<# .SYNOPSIS Checks or installs the Windows dependencies of the supplied x64 Kesco_XP/WSC package. No SQL or firewall changes. #>
[CmdletBinding()]
param([switch]$Apply,[string]$Vc2010X64Installer)
$ErrorActionPreference='Stop'
if(-not [Environment]::Is64BitProcess){throw 'Use 64-bit Windows PowerShell.'}
$runtime=Test-Path "$env:WINDIR/System32/msvcr100.dll"
$scriptEngine=Test-Path "$env:WINDIR/System32/vbscript.dll"
$scriptComponent=Test-Path "$env:WINDIR/System32/scrobj.dll"
[pscustomobject]@{Vc2010X64Present=$runtime;VBScriptPresent=$scriptEngine;ScriptComponentRuntimePresent=$scriptComponent;Apply=[bool]$Apply}
if(-not $Apply){return}
$admin=[Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
if(-not $admin.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)){throw 'Run this script in an elevated 64-bit Windows PowerShell.'}
if(-not $scriptEngine){
    $cap=@(Get-WindowsCapability -Online|Where-Object Name -like 'VBScript*')
    if($cap.Count -ne 1){throw 'VBScript capability not uniquely available on this Windows image.'}
    $result=Add-WindowsCapability -Online -Name $cap[0].Name
    if($result.RestartNeeded){throw 'Windows requests restart; restart manually before installing master objects.'}
}
if(-not $runtime){
    if(-not $Vc2010X64Installer){throw 'Provide -Vc2010X64Installer with vcredist_x64.exe from https://www.microsoft.com/en-us/download/details.aspx?id=26999'}
    $file=(Resolve-Path -LiteralPath $Vc2010X64Installer).Path
    $signature=Get-AuthenticodeSignature -LiteralPath $file
    if($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'Microsoft Corporation'){throw 'A valid Microsoft-signed installer is required.'}
    $process=Start-Process -FilePath $file -ArgumentList '/q /norestart' -PassThru -WindowStyle Hidden
    try{
        if(-not $process.WaitForExit(300000)){throw 'VC installer still running after five minutes; inspect it before continuing.'}
        if($process.ExitCode -notin @(0,1638,3010)){throw ('VC installer exit code: '+$process.ExitCode)}
        if($process.ExitCode -eq 3010){Write-Warning 'Restart requested; no automatic restart.'}
    }finally{$process.Dispose()}
}
foreach($name in @('msvcr100.dll','vbscript.dll','scrobj.dll')){if(-not(Test-Path "$env:WINDIR/System32/$name")){throw ('Missing dependency: '+$name)}}
Write-Output 'Dependencies available. The x86 Kesco DLL is preserved but is not loaded by x64 SQL Server.'
