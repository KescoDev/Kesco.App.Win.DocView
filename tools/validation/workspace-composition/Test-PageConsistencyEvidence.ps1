<#
.SYNOPSIS
Finite offline regression for the synthetic painted-page evidence reader.
.DESCRIPTION
Reads the preserved review-only PNG without opening windows, acquiring the stand,
changing pixels, connecting SQL, or claiming a successful runtime child scenario.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArtifactDirectory)
$ErrorActionPreference='Stop'
. "$PSScriptRoot\PageConsistencyEvidence.ps1"
. "$PSScriptRoot\..\..\Write-DocViewUiScenarioState.ps1"
if((Test-Path -LiteralPath $ArtifactDirectory) -and @(Get-ChildItem -LiteralPath $ArtifactDirectory -Force).Count){throw 'Use fresh empty private artifacts.'}
$null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
$png=Join-Path $PSScriptRoot '..\..\..\docs\audits\agent-a-desktop-evidence\a05-child-band.png'
$watch=[Diagnostics.Stopwatch]::StartNew();$passed=[Collections.Generic.List[string]]::new()
$paint=Get-DocViewSyntheticPaintEvidence -Path $png -Left 150 -Top 130 -Right 960 -Bottom 660
if($paint.Page -ne 2 -or $paint.MarkerCounts[0] -ne 0 -or $paint.MarkerCounts[2] -ne 0 -or $paint.Sha256 -ne '8dd4d380cf6341989987579ca2d6e48557632c27e1555464fc62ecfe34d51603'){throw 'Historical image identity/page marker differs'}
$passed.Add('Preserved original main image is exclusively page2, not page3')
$rejected=$false
try{$null=Get-DocViewSyntheticPaintEvidence -Path $png -Left 160 -Top 190 -Right 200 -Bottom 220}catch{if($_.Exception.Message -eq 'Painted page marker absent or mixed; UIA alone cannot accept this frame'){$rejected=$true}else{throw}}
if(-not $rejected){throw 'Blank image-only region was accepted as page evidence'}
$passed.Add('Absent painted marker cannot pass on UIA metadata')
$rejected=$false
try{$null=Get-DocViewSyntheticPaintEvidence -Path $png -Left -1 -Top 130 -Right 960 -Bottom 660}catch{if($_.Exception.Message -eq 'Invalid image-only pixel region'){$rejected=$true}else{throw}}
if(-not $rejected){throw 'Out-of-image rectangle was accepted'}
$passed.Add('Invalid capture geometry fails instead of examining unrelated pixels')
Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$true;Passed=$passed.Count;Checks=$passed;HistoricalPainted=$paint;ElapsedSeconds=$watch.Elapsed.TotalSeconds;Scope='Offline evidence reader only; GUI proof pending'})
Write-Host ('PASS '+$passed.Count+'/'+$passed.Count+' offline page-evidence regression')
