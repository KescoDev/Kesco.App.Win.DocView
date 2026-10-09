#requires -Version 5.1
<#
.SYNOPSIS
Extracts one fingerprinted package into a new binary folder, then verifies its manifest.
.DESCRIPTION
No install, SDK, registry, settings import, document mutation or previous-folder removal.
Caller supplies a SHA256 obtained independently from the reviewed handoff. Extracted
files/size/path traversal are bounded before extraction; reparse destinations are refused.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Zip,
    [Parameter(Mandatory)][ValidatePattern('^[A-Fa-f0-9]{64}$')][string]$ExpectedSha256,
    [Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'PackageIntegrity.ps1')
$target=[IO.Path]::GetFullPath($Destination).TrimEnd('\')
if(Test-Path -LiteralPath $target){throw 'RESTORE_REQUIRES_NEW_BINARY_FOLDER'}
if((Get-FileHash -LiteralPath $Zip -Algorithm SHA256).Hash -ne $ExpectedSha256){throw 'ZIP_TRUST_MISMATCH'}
$ancestor=Split-Path -Parent $target
while($ancestor){
    if((Test-Path -LiteralPath $ancestor) -and ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'RESTORE_REPARSE_POINT'}
    $ancestor=Split-Path -Parent $ancestor
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive=[IO.Compression.ZipFile]::OpenRead($Zip)
try{
    if($archive.Entries.Count -gt 10000){throw 'ZIP_ENTRY_LIMIT'}
    $size=0L;$names=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach($entry in $archive.Entries){
        # .NET Framework ZipFile can emit Windows separators; validate the canonical path before extraction.
        $canonical=$entry.FullName.Replace('\','/')
        $name=$canonical.TrimEnd('/')
        $null=Resolve-DocViewManifestPath $target $name
        if(-not $names.Add($name) -or $entry.Length -gt 1GB -or
            (($entry.ExternalAttributes -shr 16) -band 0xF000) -eq 0xA000 -or
            ($canonical.EndsWith('/') -and $entry.Length -ne 0)){throw 'ZIP_ENTRY_INVALID'}
        $size+=$entry.Length;if($size -gt 2GB){throw 'ZIP_EXPANSION_LIMIT'}
    }
}finally{$archive.Dispose()}
[IO.Compression.ZipFile]::ExtractToDirectory($Zip,$target)
$result=Test-DocViewPackageManifest -Directory $target
[pscustomobject]@{Success=$result.Success;Directory=$target;SourceCommit=$result.SourceCommit;
    ManifestSha256=$result.ManifestSha256;PreviousBinariesUntouched=$true;SettingsAndDocumentsUntouched=$true}
