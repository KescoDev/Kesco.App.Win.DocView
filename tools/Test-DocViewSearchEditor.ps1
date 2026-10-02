<#
.SYNOPSIS
Compatibility entry for the supervised source editor family scenarios.
.DESCRIPTION
Uses the mandatory legacy composition. The earlier raw-XML/tab prototype is no longer a MainWindow entry;
saved-query tree and conflict scenarios are documented separately in docs/features/search-validation.md.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-search-editor-ui-'+[guid]::NewGuid().ToString('N'))))
$ErrorActionPreference='Stop'
& "$PSScriptRoot\Test-DocViewSourceEditors.ps1" -ArtifactDirectory $ArtifactDirectory