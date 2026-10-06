#requires -Version 5.1
<#
.SYNOPSIS
Explicit synthetic GUI probe through the independent owned-process supervisor, never part of build/test.
#>
[CmdletBinding()]
param([ValidateSet('normal','absent','init-failure','cancel','owner-close','hang')][string]$Scenario = 'normal',
    [Parameter(Mandatory)][ValidatePattern('^[a-z0-9-]{1,40}$')][string]$Run,
    [Parameter(Mandatory)][ValidatePattern('^[a-z0-9-]{1,40}$')][string]$Profile,
    [ValidateRange(1,3)][int]$Views = 1)
$ErrorActionPreference = 'Stop'
if (Get-Process -Name 'DocView.Presentation.Wpf','DocView.Browser.Host','Evaluation.Harness' -ErrorAction SilentlyContinue) { throw 'Desktop is occupied by DocView; defer this probe.' }
$supervisor = Join-Path $PSScriptRoot 'Supervisor/bin/Release/net10.0-windows/Evaluation.Supervisor.exe'
& $supervisor $Scenario $Run $Profile $Views
if ($LASTEXITCODE -eq 3) { Write-Output 'Runtime probe BLOCKED: Evergreen unavailable; no installation attempted.'; exit 3 }
if ($LASTEXITCODE -ne 0) { throw 'Probe failed; inspect experiment-local sanitized results.' }
