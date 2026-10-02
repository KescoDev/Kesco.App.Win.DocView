<#
.SYNOPSIS
Compatibility entry for the supervised source-shaped Found workflow.
.DESCRIPTION
The earlier raw-XML prototype is no longer a MainWindow entry. Its historical scenarios remain in Git history;
current criterion/provider coverage lives in automated tests and Test-DocViewSourceEditors.ps1.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-found-ui-'+[guid]::NewGuid().ToString('N'))))
$ErrorActionPreference='Stop'
& "$PSScriptRoot\Test-DocViewSourceSearch.ps1" -ArtifactDirectory $ArtifactDirectory