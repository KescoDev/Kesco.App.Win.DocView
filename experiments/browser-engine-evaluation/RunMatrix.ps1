#requires -Version 5.1
<#
.SYNOPSIS
Explicit serial probe matrix; GUI Runtime is never launched as a build or headless-test side effect.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][ValidatePattern('^[a-z0-9-]{1,20}$')][string]$Prefix)
$ErrorActionPreference = 'Stop'
$cases = @()
foreach ($index in 1..3) {
    $cases += @{ Scenario = 'normal'; Run = "$Prefix-cold-$index"; Profile = "$Prefix-one-$index"; Views = 1 }
    $cases += @{ Scenario = 'normal'; Run = "$Prefix-warm-$index"; Profile = "$Prefix-one-$index"; Views = 1 }
}
$cases += @{ Scenario = 'normal'; Run = "$Prefix-three-cold"; Profile = "$Prefix-three"; Views = 3 }
$cases += @{ Scenario = 'normal'; Run = "$Prefix-three-warm"; Profile = "$Prefix-three"; Views = 3 }
foreach ($scenario in @('absent','init-failure','cancel','owner-close','hang')) { $cases += @{ Scenario = $scenario; Run = "$Prefix-$scenario"; Profile = "$Prefix-$scenario"; Views = 1 } }
foreach ($case in $cases) {
    & (Join-Path $PSScriptRoot 'Probe.ps1') @case
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
