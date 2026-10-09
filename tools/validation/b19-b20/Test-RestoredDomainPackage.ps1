#requires -Version 5.1
<# Actual trusted ZIP restore and read-only/error checks of an owned copy. Original package, settings and documents stay intact. #>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$PackageDirectory,
    [Parameter(Mandatory)][string]$Zip,
    [Parameter(Mandatory)][ValidatePattern('^[A-Fa-f0-9]{64}$')][string]$ExpectedZipSha256,
    [Parameter(Mandatory)][ValidatePattern('^[A-Fa-f0-9]{64}$')][string]$ExpectedManifestSha256,
    [string]$ArtifactDirectory=(Join-Path $env:TEMP ('DocView-B20-domain-copy-'+[guid]::NewGuid().ToString('N'))))
$ErrorActionPreference='Stop'
$artifact=[IO.Path]::GetFullPath($ArtifactDirectory)
if(-not $artifact.StartsWith([IO.Path]::GetTempPath().TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $artifact)){throw 'NEW_PRIVATE_TEMP_REQUIRED'}
$null=New-Item -ItemType Directory -Path $artifact
$checks=[Collections.Generic.List[string]]::new();$runs=[Collections.Generic.List[object]]::new()
function Assert([string]$Name,[bool]$Condition){if(-not $Condition){throw ('ASSERTION_'+$Name)};$checks.Add($Name)}
function Reject([string]$Name,[scriptblock]$Action,[string]$Code){
    $caught=$false
    try{& $Action | Out-Null}catch{if($_.Exception.Message -ne $Code){throw ('WRONG_FAILURE_'+$Name)};$caught=$true}
    Assert $Name $caught
}
$original=[IO.Path]::GetFullPath($PackageDirectory)
Assert 'trusted_original_manifest' ((Get-FileHash -LiteralPath (Join-Path $original 'package-manifest.json')).Hash -eq $ExpectedManifestSha256)
$restore=Join-Path $artifact 'restored package'
$savedSettings=Join-Path $artifact 'existing-settings.json';$savedDocument=Join-Path $artifact 'existing-document.txt'
[IO.File]::WriteAllText($savedSettings,'{"Version":99,"UserValue":"retained"}')
[IO.File]::WriteAllText($savedDocument,'Project-owned preservation fixture; no real document.')
$settingsHash=(Get-FileHash -LiteralPath $savedSettings).Hash;$documentHash=(Get-FileHash -LiteralPath $savedDocument).Hash
$oldServer=$env:DOCVIEW_SQL_SERVER;$oldAuth=$env:DOCVIEW_SQL_AUTH
$oldRuntime=$env:DOTNET_ROOT;$oldRuntimeX64=$env:DOTNET_ROOT_X64
try{
    $receipt=& (Join-Path $original 'deployment/Restore-DocViewPackage.ps1') -Zip $Zip -ExpectedSha256 $ExpectedZipSha256 -Destination $restore
    Assert 'actual_packaged_restore' $receipt.Success
    Assert 'same_manifest_after_restore' ((Get-FileHash -LiteralPath (Join-Path $restore 'package-manifest.json')).Hash -eq $ExpectedManifestSha256)
    $preflight=Join-Path $restore 'deployment/Test-DocViewDomainPreflight.ps1'
    $env:DOTNET_ROOT=Join-Path $artifact 'absent-global-runtime';$env:DOTNET_ROOT_X64=$env:DOTNET_ROOT
    function Probe([string]$Name,[string]$Expected,[bool]$Success,[switch]$Sql,[string[]]$Files=@()){
        $result=& $preflight -PackageDirectory $restore -ExpectedManifestSha256 $ExpectedManifestSha256 -ProbeSql:$Sql -ArchiveReadFiles $Files
        Assert ($Name+'_outcome') ($result.Success -eq $Success -and $result.Code -eq $Expected)
        $release=Get-Content -LiteralPath (Join-Path $result.EvidenceDirectory 'invocation-release.json') -Raw -Encoding UTF8 | ConvertFrom-Json
        Assert ($Name+'_owned_release') ($release.MutexReturned -and $release.WholeTreeProven -and $release.NormalExit -and -not $release.ForcedCleanup)
        $runs.Add($result)
    }
    Probe 'package_only' 'PACKAGE_ONLY_OK' $true
    $env:DOCVIEW_SQL_SERVER='localhost';$env:DOCVIEW_SQL_AUTH='Windows'
    Probe 'local_readonly_sql' 'READONLY_METADATA_OK' $true -Sql
    $env:DOCVIEW_SQL_SERVER='127.0.0.1,1'
    Probe 'unavailable_sql' 'SQL_Unavailable' $false -Sql
    Probe 'readable_archive' 'READONLY_ARCHIVE_OK' $true -Files @($savedDocument)
    Probe 'missing_archive' 'ARCHIVE_ACCESS_FAILED' $false -Files @((Join-Path $artifact 'missing-image.tif'))
    Probe 'missing_local_smb_share' 'ARCHIVE_ACCESS_FAILED' $false -Files @(('\\localhost\DocView-B20-Missing-'+[guid]::NewGuid().ToString('N')+'\image.tif'))
    $config=Join-Path $restore 'appsettings.json';$worker=Join-Path $restore 'ImagingWorker/DocView.Imaging.Worker.exe'
    $configBackup=Join-Path $artifact 'original-appsettings.json';$workerBackup=Join-Path $artifact 'original-worker.exe'
    Move-Item -LiteralPath $config -Destination $configBackup
    try{Reject 'missing_config_rejected' {& $preflight -PackageDirectory $restore -ExpectedManifestSha256 $ExpectedManifestSha256} 'PACKAGE_FILE_MISSING'}
    finally{Move-Item -LiteralPath $configBackup -Destination $config}
    Move-Item -LiteralPath $worker -Destination $workerBackup
    try{Reject 'missing_dependency_rejected' {& $preflight -PackageDirectory $restore -ExpectedManifestSha256 $ExpectedManifestSha256} 'PACKAGE_FILE_MISSING'}
    finally{Move-Item -LiteralPath $workerBackup -Destination $worker}
    $originalConfig=[IO.File]::ReadAllBytes($config)
    try{
        [IO.File]::WriteAllText($config,'broken')
        Reject 'malformed_config_override_rejected' {& $preflight -PackageDirectory $restore -ExpectedManifestSha256 $ExpectedManifestSha256 -AllowConfigurationOverride} 'CONFIGURATION_MISSING_OR_INVALID'
        $unsafe=([Text.Encoding]::UTF8.GetString($originalConfig).TrimStart([char]0xfeff) | ConvertFrom-Json)
        $unsafe.DocumentView.FullPageCacheEnabled=$true
        [IO.File]::WriteAllText($config,($unsafe | ConvertTo-Json -Depth 8))
        Reject 'unsafe_cache_override_rejected' {& $preflight -PackageDirectory $restore -ExpectedManifestSha256 $ExpectedManifestSha256 -AllowConfigurationOverride} 'CONFIGURATION_SAFE_DEFAULTS_REQUIRED'
        $unsafe.DocumentView.FullPageCacheEnabled=$false
        $unsafe | Add-Member NoteProperty Password 'synthetic-secret-marker'
        [IO.File]::WriteAllText($config,($unsafe | ConvertTo-Json -Depth 8))
        Reject 'configuration_secret_rejected' {& $preflight -PackageDirectory $restore -ExpectedManifestSha256 $ExpectedManifestSha256 -AllowConfigurationOverride} 'CONFIGURATION_SECRET_PRESENT'
    }finally{[IO.File]::WriteAllBytes($config,$originalConfig)}
    Reject 'restore_does_not_overwrite_binaries' {& (Join-Path $original 'deployment/Restore-DocViewPackage.ps1') -Zip $Zip -ExpectedSha256 $ExpectedZipSha256 -Destination $restore} 'RESTORE_REQUIRES_NEW_BINARY_FOLDER'
    . (Join-Path $original 'deployment/PackageIntegrity.ps1')
    Assert 'restored_copy_integrity_retained' (Test-DocViewPackageManifest $restore).Success
    Assert 'original_package_integrity_retained' (Test-DocViewPackageManifest $original).Success
    Assert 'settings_retained_byte_identically' ((Get-FileHash -LiteralPath $savedSettings).Hash -eq $settingsHash)
    Assert 'documents_retained_byte_identically' ((Get-FileHash -LiteralPath $savedDocument).Hash -eq $documentHash)
    $result=[pscustomobject]@{Success=$true;Checks=$checks.ToArray();Runs=$runs.ToArray();RestoredDirectory=$restore;DomainDeploymentVerified=$false;Sql2008R2Verified=$false;OrdinaryOperatorVerified=$false}
    $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $artifact 'result.json') -Encoding UTF8
    $result
}catch{[pscustomobject]@{Success=$false;FailureType=$_.Exception.GetType().Name;Checks=$checks.ToArray();Runs=$runs.ToArray()} | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $artifact 'result.json') -Encoding UTF8;throw}
finally{$env:DOCVIEW_SQL_SERVER=$oldServer;$env:DOCVIEW_SQL_AUTH=$oldAuth;$env:DOTNET_ROOT=$oldRuntime;$env:DOTNET_ROOT_X64=$oldRuntimeX64}
