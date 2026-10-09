#requires -Version 5.1
<# Tiny invocation-owned fixtures only; no application, DB, network, install or recursive cleanup. #>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path ([IO.Path]::GetTempPath()) ('DocView-B20-integrity-'+[guid]::NewGuid().ToString('N'))))
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/deployment/PackageIntegrity.ps1')
$artifact=[IO.Path]::GetFullPath($ArtifactDirectory)
if(-not $artifact.StartsWith([IO.Path]::GetTempPath().TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $artifact)){throw 'NEW_PRIVATE_TEMP_REQUIRED'}
$null=New-Item -ItemType Directory -Path $artifact
$checks=[Collections.Generic.List[object]]::new()
function Assert-Case([string]$Name,[bool]$Condition){if(-not $Condition){throw ('ASSERTION_FAILED_'+$Name)};$checks.Add([pscustomobject]@{Name=$Name;Passed=$true})}
function Expect-Failure([string]$Name,[scriptblock]$Action,[string]$Code){
    $caught=$false
    try{& $Action | Out-Null}catch{if($_.Exception.Message -ne $Code){throw ('WRONG_FAILURE_'+$Name)};$caught=$true}
    Assert-Case $Name $caught
}
$mutex=[Threading.Mutex]::new($false,('Local\DocView.B20.Integrity.'+[guid]::NewGuid().ToString('N')))
$held=$false
try{
    $held=$mutex.WaitOne(0);if(-not $held){throw 'OWN_MUTEX_UNAVAILABLE'}
    $package=Join-Path $artifact 'пакет с пробелами';$null=New-Item -ItemType Directory -Path $package
    $binary=Join-Path $package 'main.bin';[IO.File]::WriteAllText($binary,'original binaries')
    $config=Join-Path $package 'appsettings.json';[IO.File]::WriteAllText($config,'{"safe":true}')
    $helper=Join-Path $package 'Helpers';$null=New-Item -ItemType Directory -Path $helper
    [IO.File]::WriteAllText((Join-Path $helper 'dummy.bin'),'nested helper')
    $commit=(& git -C $root rev-parse HEAD).Trim();$tree=(& git -C $root rev-parse 'HEAD^{tree}').Trim()
    $null=Write-DocViewPackageManifest $package $commit $tree
    Assert-Case 'healthy_manifest_spaces_non_ascii' (Test-DocViewPackageManifest $package).Success
    $bootstrapZip=Join-Path $artifact 'fresh-powershell-zip.zip'
    New-DocViewPackageZip $package $bootstrapZip
    Assert-Case 'publisher_loads_compression_before_enum_use' (Test-Path -LiteralPath $bootstrapZip)
    [IO.File]::WriteAllText($binary,'tampered binaries')
    Expect-Failure 'tamper' {Test-DocViewPackageManifest $package} 'PACKAGE_FILE_HASH_MISMATCH'
    [IO.File]::WriteAllText($binary,'original binaries')
    [IO.File]::Move($binary,(Join-Path $artifact 'retained-original.bin'))
    Expect-Failure 'missing_file' {Test-DocViewPackageManifest $package} 'PACKAGE_FILE_MISSING'
    [IO.File]::Move((Join-Path $artifact 'retained-original.bin'),$binary)
    $extra=Join-Path $package 'unexpected.bin';[IO.File]::WriteAllText($extra,'extra')
    Expect-Failure 'unlisted_file' {Test-DocViewPackageManifest $package} 'PACKAGE_UNLISTED_FILE'
    [IO.File]::Move($extra,(Join-Path $artifact 'retained-extra.bin'))
    [IO.File]::WriteAllText($config,'{"safe":false}')
    Expect-Failure 'configuration_requires_opt_in' {Test-DocViewPackageManifest $package} 'PACKAGE_FILE_HASH_MISMATCH'
    Assert-Case 'configuration_override_keeps_binary_checks' (Test-DocViewPackageManifest $package -AllowConfigurationOverride).Success
    [IO.File]::WriteAllText($binary,'tampered binaries')
    Expect-Failure 'configuration_opt_in_does_not_allow_binary_tamper' {Test-DocViewPackageManifest $package -AllowConfigurationOverride} 'PACKAGE_FILE_HASH_MISMATCH'
    [IO.File]::WriteAllText($binary,'original binaries');[IO.File]::WriteAllText($config,'{"safe":true}')
    foreach($path in @('../outside','a/../b','/absolute','C:/drive','a\b','a/','a./b','CON.txt','a/NUL','a/name:stream','a/fi?le')){
        Expect-Failure ('invalid_path_'+$checks.Count) {Resolve-DocViewManifestPath $package $path} 'PACKAGE_MANIFEST_PATH_INVALID'
    }
    $zip=Join-Path $artifact 'candidate.zip';[IO.Compression.ZipFile]::CreateFromDirectory($package,$zip)
    $zipHash=(Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash
    $restore=Join-Path $artifact 'восстановление с пробелами'
    $settings=Join-Path $artifact 'retained-user-settings.json';$documents=Join-Path $artifact 'retained-document.bin'
    [IO.File]::WriteAllText($settings,'operator settings');[IO.File]::WriteAllText($documents,'fixture document')
    $beforeSettings=(Get-FileHash -LiteralPath $settings).Hash;$beforeDocument=(Get-FileHash -LiteralPath $documents).Hash
    $result=& (Join-Path $root 'tools/deployment/Restore-DocViewPackage.ps1') -Zip $zip -ExpectedSha256 $zipHash -Destination $restore
    Assert-Case 'restore_actual_zip' ($result.Success -and $result.SourceCommit -eq $commit)
    Expect-Failure 'restore_never_overwrites_old_binaries' {& (Join-Path $root 'tools/deployment/Restore-DocViewPackage.ps1') -Zip $zip -ExpectedSha256 $zipHash -Destination $restore} 'RESTORE_REQUIRES_NEW_BINARY_FOLDER'
    Assert-Case 'settings_documents_and_previous_binary_folder_preserved' (($beforeSettings -eq (Get-FileHash -LiteralPath $settings).Hash) -and ($beforeDocument -eq (Get-FileHash -LiteralPath $documents).Hash) -and (Test-DocViewPackageManifest $package).Success)
    $badZip=Join-Path $artifact 'invalid-directory-entry.zip'
    $archive=[IO.Compression.ZipFile]::Open($badZip,[IO.Compression.ZipArchiveMode]::Create)
    try{$null=$archive.CreateEntry('../outside/')}finally{$archive.Dispose()}
    $badTarget=Join-Path $artifact 'must-not-exist'
    Expect-Failure 'directory_entry_traversal_refused_before_extraction' {& (Join-Path $root 'tools/deployment/Restore-DocViewPackage.ps1') -Zip $badZip -ExpectedSha256 (Get-FileHash -LiteralPath $badZip -Algorithm SHA256).Hash -Destination $badTarget} 'PACKAGE_MANIFEST_PATH_INVALID'
    Assert-Case 'invalid_zip_creates_no_destination' (-not (Test-Path -LiteralPath $badTarget))
    $canonicalZip=Join-Path $artifact 'canonical-nested.zip';New-DocViewPackageZip $package $canonicalZip
    $canonicalArchive=[IO.Compression.ZipFile]::OpenRead($canonicalZip)
    try{Assert-Case 'publisher_zip_has_canonical_nested_paths' (@($canonicalArchive.Entries | Where-Object {$_.FullName.Contains('\')}).Count -eq 0)}finally{$canonicalArchive.Dispose()}
    $canonicalTarget=Join-Path $artifact 'canonical restore'
    $restored=& (Join-Path $root 'tools/deployment/Restore-DocViewPackage.ps1') -Zip $canonicalZip -ExpectedSha256 (Get-FileHash -LiteralPath $canonicalZip).Hash -Destination $canonicalTarget
    Assert-Case 'canonical_nested_zip_restores' $restored.Success
    $receipt=[pscustomobject]@{Success=$true;SourceCommit=$commit;Assertions=$checks.Count;Checks=$checks.ToArray();Writes='Owned tiny local fixtures only';SharedAdmission=$false}
    [IO.File]::WriteAllText((Join-Path $artifact 'result.json'),($receipt | ConvertTo-Json -Depth 6),[Text.UTF8Encoding]::new($false))
    [pscustomobject]@{Success=$true;Assertions=$checks.Count;ArtifactDirectory=$artifact}
}finally{
    $returned=$false;if($held){$mutex.ReleaseMutex();$returned=$true};$mutex.Dispose()
    [IO.File]::WriteAllText((Join-Path $artifact 'invocation-release.json'),(@{MutexReturned=$returned;SharedAdmission=$false}|ConvertTo-Json),[Text.UTF8Encoding]::new($false))
}
