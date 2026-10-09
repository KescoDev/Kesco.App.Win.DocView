<#
.SYNOPSIS
Read-only pinned source, registry/context/command and UI inventory for B01-B18.
.DESCRIPTION
Does not execute business SQL, launch product or change existing sources/helpers.
Counts and source matches are an index, never proof that handlers are reachable.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$EvidenceDirectory)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..'))
$source='0c9df0a4fbce1d2b2d5b133edc0ca259cd100c40'
$task='aa25842a54a1e18d282678d8ab4bee509bb03d27'
$legacy='C:\docView_migration\docView_old'
$diff=@(& git -C $root diff --name-only $source -- src tests Directory.Build.props Directory.Build.targets 'Архив документов.sln')
if($LASTEXITCODE -ne 0 -or $diff.Count){throw 'Product source differs from audited pin'}
$head=& git -C $root rev-parse HEAD
$legacyHead=& git -c "safe.directory=$legacy" -C $legacy rev-parse HEAD
if($LASTEXITCODE -ne 0 -or $legacyHead -ne 'cda8bc4eb27e7c72189ed40781b1d10cbebf1537'){throw 'Legacy pin differs'}
$submodules=@(& git -c "safe.directory=$legacy" -C $legacy submodule status)
if($LASTEXITCODE -ne 0 -or @($submodules|Where-Object {$_ -match '^[-+U]'}).Count){throw 'Legacy submodule pin differs'}
$registry=@(Import-Csv -Encoding UTF8 (Join-Path $root 'docs/migration-progress.csv')|Where-Object Id -Match '^B(0[1-9]|1[0-8])\.')
$commands=@(Import-Csv -Encoding UTF8 (Join-Path $root 'docs/migration-command-map.csv'))
$contexts=@(Import-Csv -Encoding UTF8 (Join-Path $root 'docs/migration-context-map.csv'))
$sourceFiles=@(& git -C $root ls-files -- src)
$windows=@(foreach($relative in $sourceFiles){if($relative -like '*Presentation.Wpf*' -and $relative -like '*.cs'){
 $lines=[IO.File]::ReadAllLines((Join-Path $root $relative));
 for($index=0;$index -lt $lines.Length;$index++){
  if($relative -match '(Window|Pane|MainWindow)[^/]*\.cs$' -and $lines[$index] -notmatch '\babstract\s+class\b' -and $lines[$index] -match '\bclass\s+(\w+(?:Window|Pane))\s*(:|\()'){
   [ordered]@{Path=$relative;Line=($index+1);Class=$Matches[1];States='source inspection required; no runtime claim'}
  }
 }
}})
$coverage=@(foreach($row in $registry){[ordered]@{
 Id=$row.Id;Area=$row.Area;Scenario=$row.Scenario;RegistryStatus=$row.Status
 ImplementationRefs=@($row.Implementation.Split(';')|Where-Object {$_})
 TestRefs=@($row.Tests.Split(';')|Where-Object {$_})
 LegacyCommands=@($commands|Where-Object Area -EQ $row.Area|Select-Object Command,Handler,Source,Line)
 Contexts=@($contexts|Where-Object {$_.Areas.Split(';') -contains $row.Area}|Select-Object -ExpandProperty Context)
 Depth='INDEX_ONLY_PENDING_SEMANTIC_REVIEW'
}})
$result=[ordered]@{
 ProductSource=$source;ProductTree=(& git -C $root rev-parse "$source^{tree}")
 TaskSource=$task;ObservedHead=$head;LegacySource=$legacyHead;LegacySubmodulePins=$submodules
 ProductDiffEmpty=$true;ProtectedUserBlob=(& git -C $root hash-object src/DocView.Presentation.Core/DocumentEditorViewModel/DocumentEditingHostService.cs)
 ScenarioCount=$registry.Count;AreaCount=@($registry.Area|Sort-Object -Unique).Count
 ContextCount=$contexts.Count;CommandMapCount=$commands.Count;SourceFileCount=$sourceFiles.Count
 Windows=$windows;UniqueViewCount=@($windows.Class|Sort-Object -Unique).Count;Coverage=$coverage
}
$null=New-Item -ItemType Directory -Path $EvidenceDirectory -Force
[IO.File]::WriteAllText((Join-Path $EvidenceDirectory 'inventory.json'),($result|ConvertTo-Json -Depth 10),(New-Object Text.UTF8Encoding($false)))
[pscustomobject]@{ProductDiffEmpty=$true;ScenarioCount=$registry.Count;AreaCount=$result.AreaCount;ContextCount=$contexts.Count;CommandCount=$commands.Count;WindowSourceEntries=$windows.Count}
