<#
.SYNOPSIS
Materializes the existing child consistency case and its pinned historical fixture outside tracked source.
.DESCRIPTION
Two paths and the framework selection getter in a copy of the scenario are adapted. All assertions,
deadlines, guards and ownership proofs remain in that scenario. The PNG is read
from the reviewed Git blob; it is neither downloaded nor committed as evidence.
The caller launches the returned ignored snapshot after other stand cases finish.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Repository,[Parameter(Mandatory)][string]$ExpectedSourceSha)
$ErrorActionPreference='Stop'
$repositoryRoot=[IO.Path]::GetFullPath($Repository)
. (Join-Path $PSScriptRoot 'Assert-ValidationSource.ps1')
$null=Assert-DocViewValidationSource -Repository $repositoryRoot -ExpectedSourceSha $ExpectedSourceSha
$snapshot=Join-Path $repositoryRoot 'tools/validation/post-merge/bin/child-consistency'
$null=New-Item -ItemType Directory -Path $snapshot -Force
$fixture=Join-Path $snapshot 'a05-child-band.png'
$blob='c0f174b58d58478f39f3949fb409777784b650d4:docs/audits/agent-a-desktop-evidence/a05-child-band.png'
$info=[Diagnostics.ProcessStartInfo]::new((Get-Command git.exe).Source,('-C "'+$repositoryRoot+'" show '+$blob))
$info.UseShellExecute=$false;$info.CreateNoWindow=$true;$info.RedirectStandardOutput=$true;$info.RedirectStandardError=$true
$process=[Diagnostics.Process]::Start($info);$null=$process.Handle
$errors=$process.StandardError.ReadToEndAsync()
$output=[IO.File]::Open($fixture,[IO.FileMode]::Create,[IO.FileAccess]::Write,[IO.FileShare]::None)
try{
    $copy=$process.StandardOutput.BaseStream.CopyToAsync($output)
    if(-not $process.WaitForExit(15000)){throw 'Owned fixture materialization deadline exceeded'}
    if(-not [Threading.Tasks.Task]::WaitAll([Threading.Tasks.Task[]]@($copy,$errors),5000)){throw 'Owned fixture pipe deadline exceeded'}
    $null=$copy.GetAwaiter().GetResult()
    if($process.ExitCode -ne 0){throw 'Pinned historical fixture unavailable'}
}finally{
    $output.Dispose()
    if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)}
    $process.Dispose()
}
if((Get-FileHash -LiteralPath $fixture).Hash -ne '8dd4d380cf6341989987579ca2d6e48557632c27e1555464fc62ecfe34d51603'){throw 'Pinned historical fixture hash mismatch'}
$scenario=Join-Path $repositoryRoot 'tools/validation/workspace-composition/Test-WorkspaceComposition.ps1'
$text=[IO.File]::ReadAllText($scenario)
$originalTools='$tools=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot ''..\..''))'
$originalFixture='$historical=Join-Path $tools ''..\docs\audits\agent-a-desktop-evidence\a05-child-band.png'''
if(-not $text.Contains($originalTools) -or -not $text.Contains($originalFixture)){throw 'Existing scenario paths changed; assertions must be reviewed'}
$newTools='$tools=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot ''..\..\..\..''))'
$newFixture='$historical=Join-Path $PSScriptRoot ''a05-child-band.png'''
$text=$text.Replace($originalTools,$newTools).Replace($originalFixture,$newFixture)
# SelectionPattern exposes GetSelection on Current, not GetCurrentSelection on the pattern.
# Preserve the native selected-element/count assertions; change only their framework getter.
$oldSelection='.GetCurrentPattern([Windows.Automation.SelectionPattern]::Pattern).GetCurrentSelection()'
$newSelection='.GetCurrentPattern([Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()'
if(-not $text.Contains($oldSelection)){throw 'Selection getter changed; consistency assertions must be reviewed'}
$text=$text.Replace($oldSelection,$newSelection)
$snapshotScript=Join-Path $snapshot 'Test-WorkspaceComposition.ps1'
# Windows PowerShell requires the BOM to parse the existing Cyrillic assertions.
[IO.File]::WriteAllText($snapshotScript,$text,[Text.UTF8Encoding]::new($true))
# The original relative companion imports now resolve from their reviewed group.
Copy-Item -LiteralPath (Join-Path $repositoryRoot 'tools/validation/workspace-composition/StandLeaseGuard.ps1'),(Join-Path $repositoryRoot 'tools/validation/workspace-composition/PageConsistencyEvidence.ps1') -Destination $snapshot
[pscustomobject]@{Script=$snapshotScript;ScriptSha256=(Get-FileHash -LiteralPath $snapshotScript).Hash;HistoricalBlob=$blob;FixtureSha256=(Get-FileHash -LiteralPath $fixture).Hash;SourceScenarioSha256=(Get-FileHash -LiteralPath $scenario).Hash;PathAdaptations=2;SelectionGetterAdaptations=1;AssertionsChanged=$false}
