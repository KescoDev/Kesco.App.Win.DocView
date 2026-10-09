#requires -Version 5.1
<#
.SYNOPSIS
Verifies a trusted package and optionally reads SQL metadata/archive access under the current operator.
.DESCRIPTION
No GUI launch, TestConnection/GetIP, settings initialization, replication, read marker,
send/listener, account, ACL/firewall, driver, schema or registry mutation. Microsoft.Data.SqlClient
is supplied by the private-runtime probe; no SDK or system .NET 10 is used. The admitted job
owns every probe process, a finite deadline and cleanup. Paths/content/credentials are not output.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$PackageDirectory,
    [Parameter(Mandatory)][ValidatePattern('^[A-Fa-f0-9]{64}$')][string]$ExpectedManifestSha256,
    [switch]$ProbeSql,[string[]]$ArchiveReadFiles=@(),[switch]$AllowConfigurationOverride,
    [string]$EvidenceDirectory=(Join-Path $env:TEMP ('DocView-DomainPreflight-'+[guid]::NewGuid().ToString('N'))))
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'PackageIntegrity.ps1')
$root=[IO.Path]::GetFullPath($PackageDirectory)
$manifest=Join-Path $root 'package-manifest.json'
if(-not (Test-Path -LiteralPath $manifest) -or (Get-FileHash -LiteralPath $manifest -Algorithm SHA256).Hash -ne $ExpectedManifestSha256){throw 'PACKAGE_MANIFEST_TRUST_MISMATCH'}
$integrity=Test-DocViewPackageManifest -Directory $root -AllowConfigurationOverride:$AllowConfigurationOverride
$configPath=Join-Path $root 'appsettings.json'
try{$config=Get-Content -LiteralPath $configPath -Raw -Encoding UTF8 | ConvertFrom-Json}catch{throw 'CONFIGURATION_MISSING_OR_INVALID'}
if($config.DocumentView.FullPageCacheEnabled -ne $false -or $config.Logging.ErrorMail.Enabled -ne $false){throw 'CONFIGURATION_SAFE_DEFAULTS_REQUIRED'}
if($config.Logging.RetentionDays -notin @(1,2,3) -or $config.Logging.DisableAnonymization -isnot [bool] -or
    $config.SqlErrors.ShowNotifications -isnot [bool]){throw 'LOG_SQL_CONFIGURATION_INVALID'}
function Assert-NoConfigurationSecrets($Value){
    if($null -eq $Value -or $Value -is [string] -or $Value -is [ValueType]){return}
    if($Value -is [array]){foreach($entry in $Value){Assert-NoConfigurationSecrets $entry};return}
    foreach($property in $Value.PSObject.Properties){
        if($property.Name -match '(password|secret|token|credential|connectionstring)' -and $property.Value){throw 'CONFIGURATION_SECRET_PRESENT'}
        Assert-NoConfigurationSecrets $property.Value
    }
}
Assert-NoConfigurationSecrets $config
$probe=Join-Path $root 'DeploymentProbe/DocView.DeploymentProbe.exe'
Assert-DocViewAmd64 $probe
if($ArchiveReadFiles.Count -gt 8){throw 'ARCHIVE_PROBE_LIMIT'}
$evidence=[IO.Path]::GetFullPath($EvidenceDirectory)
if(-not $evidence.StartsWith([IO.Path]::GetTempPath().TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase) -or
    ((Test-Path -LiteralPath $evidence) -and @(Get-ChildItem -LiteralPath $evidence -Force).Count)){throw 'NEW_PRIVATE_TEMP_EVIDENCE_REQUIRED'}
$null=New-Item -ItemType Directory -Path $evidence -Force
$admission=Join-Path $evidence 'admitted';$probeInputFile=Join-Path $evidence 'probe-input.json'
[IO.File]::WriteAllText($probeInputFile,(@{ProbeSql=[bool]$ProbeSql;ArchiveReadFiles=$ArchiveReadFiles}|ConvertTo-Json),[Text.UTF8Encoding]::new($false))
$ownedSource=Join-Path $PSScriptRoot 'OwnedProcessScope.cs'
if(-not (Test-Path -LiteralPath $ownedSource)){$ownedSource=Join-Path $PSScriptRoot '../validation/post-merge/OwnedProcessScope.cs'}
if(-not ('DocViewValidation.OwnedProcessScope' -as [type])){Add-Type -Path $ownedSource}
$job=[DocViewValidation.OwnedProcessScope]::new()
$mutex=[Threading.Mutex]::new($false,('Local\DocView.DomainPreflight.'+[guid]::NewGuid().ToString('N')))
$process=$null;$identity=$null;$held=$false;$admitted=$false;$success=$false;$normal=$false;$forced=$false;$result=$null
try{
    $held=$mutex.WaitOne(0);if(-not $held){throw 'OWN_INVOCATION_MUTEX_UNAVAILABLE'}
    $start=[Diagnostics.ProcessStartInfo]::new($probe,('"'+$admission+'" "'+$probeInputFile+'"'))
    $start.WorkingDirectory=$env:TEMP;$start.UseShellExecute=$false;$start.CreateNoWindow=$true
    $start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
    $process=[Diagnostics.Process]::Start($start);$null=$process.Handle
    $identity=[pscustomobject]@{Pid=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks;SessionId=$process.SessionId}
    $job.Admit($process);$admitted=$true
    $output=$process.StandardOutput.ReadToEndAsync();$errors=$process.StandardError.ReadToEndAsync()
    [IO.File]::WriteAllText($admission,'admitted')
    if(-not $process.WaitForExit(25000)){throw 'PREFLIGHT_OWNED_DEADLINE'}
    if(-not [Threading.Tasks.Task]::WaitAll([Threading.Tasks.Task[]]@($output,$errors),5000)){throw 'PREFLIGHT_PIPE_DRAIN_FAILED'}
    try{$result=$output.GetAwaiter().GetResult() | ConvertFrom-Json}catch{throw 'PREFLIGHT_RESULT_INVALID'}
    $normal=$true;$success=$process.ExitCode -eq 0 -and $result.Success -and $job.ActiveCount -eq 0
    # The probe owns reviewed stable result fields, never exception messages, credentials, SID or source paths.
    $result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $evidence 'preflight-result.json') -Encoding UTF8
    [pscustomobject]@{Success=$success;Code=$result.Code;PackageVerified=$integrity.Success;ProbeSql=[bool]$ProbeSql;
        ArchiveChecks=$ArchiveReadFiles.Count;ProductAcceptance=$false;EvidenceDirectory=$evidence}
}finally{
    if($job.ActiveCount -gt 0){$forced=$true;$job.Terminate()}
    if($process -and -not $admitted -and -not $process.HasExited){$forced=$true;$process.Kill()}
    if($process){$null=$process.WaitForExit(5000)}
    $watch=[Diagnostics.Stopwatch]::StartNew()
    while($job.ActiveCount -gt 0 -and $watch.Elapsed.TotalSeconds -lt 5){Start-Sleep -Milliseconds 25}
    $wholeTree=$admitted -and $job.ActiveCount -eq 0
    $returned=$false;if($held){$mutex.ReleaseMutex();$returned=$true}
    [IO.File]::WriteAllText((Join-Path $evidence 'invocation-release.json'),(@{Identity=$identity;MutexReturned=$returned;
        WholeTreeProven=$wholeTree;NormalExit=$normal;ForcedCleanup=$forced;Success=$success;SharedAdmission=$false}|ConvertTo-Json -Depth 5))
    if($process){$process.Dispose()};$job.Dispose();$mutex.Dispose()
}
