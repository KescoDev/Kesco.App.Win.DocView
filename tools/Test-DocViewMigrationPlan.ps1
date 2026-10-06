<#
.SYNOPSIS
Read-only consistency check for the migration plan, implementation ledger and legacy entry-point maps.
.DESCRIPTION
Checks exact MainForm command registrations and ContextMode names against the pinned legacy checkout,
unique scenario IDs, known areas/statuses, acyclic dependencies and existing code/test/evidence paths.
Does not execute tests, prove business parity, mutate code or mark any feature complete.
Run when changing the plan or baseline. This is document/source consistency only;
it is not a build hook and never executes database schema or column checks.
#>
[CmdletBinding()]
param([string]$LegacyDirectory)
$ErrorActionPreference='Stop'
if(-not $LegacyDirectory){$LegacyDirectory=Join-Path $PSScriptRoot '..\..\docView_old'}
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$legacy=[IO.Path]::GetFullPath($LegacyDirectory)
$revision=& git -C $legacy rev-parse HEAD
if($LASTEXITCODE -ne 0 -or $revision -ne 'cda8bc4eb27e7c72189ed40781b1d10cbebf1537'){throw 'Unexpected legacy baseline; review inventory before changing its pin.'}
$plan=[IO.File]::ReadAllText((Join-Path $repo 'docs/migration-plan.md'))
$areas=@([regex]::Matches($plan,'(?m)^\| (B\d{2}) \|') | ForEach-Object {$_.Groups[1].Value})
if($areas.Count -ne 21 -or @($areas | Select-Object -Unique).Count -ne $areas.Count){throw 'Expected 21 unique plan areas.'}
$assignments=[IO.File]::ReadAllText((Join-Path $repo 'docs/migration-agent-plan.md'))
$assignedAreas=@([regex]::Matches($assignments,'(?m)^## \d+\. (B\d{2})\b') | ForEach-Object {$_.Groups[1].Value})
if($assignedAreas.Count -ne $areas.Count -or @($assignedAreas | Select-Object -Unique).Count -ne $areas.Count -or
   @(Compare-Object $areas $assignedAreas).Count){throw 'Detailed assignments must cover every B00-B20 area exactly once.'}
# Verify new planning links as files only; this neither queries SQL nor proves
# that the source analysis has exhaustively traced every business branch.
foreach($document in @('docs/migration-agent-plan.md','docs/legacy-business-analysis.md')){
 $documentPath=Join-Path $repo $document
 foreach($match in [regex]::Matches([IO.File]::ReadAllText($documentPath),'\[[^\]]+\]\(([^)]+)\)')){
  $link=$match.Groups[1].Value.Split('#')[0]
  if(-not $link -or $link -match '^https?://'){continue}
  if(-not (Test-Path -LiteralPath (Join-Path (Split-Path $documentPath) $link) -PathType Leaf)){
   throw "Missing planning document link in ${document}: $link"
  }
 }
}
$progress=@(Import-Csv (Join-Path $repo 'docs/migration-progress.csv') -Encoding UTF8)
$byId=@{}
foreach($entry in $progress){
 if($entry.Id -notmatch '^B\d{2}\.\d{2}$' -or $byId.ContainsKey($entry.Id)){throw "Invalid/duplicate scenario ID: $($entry.Id)"}
 if($entry.Area -notin $areas -or -not $entry.Id.StartsWith($entry.Area+'.')){throw "Unknown area: $($entry.Id)"}
 if($entry.Status -notin @('Planned','Analysis','InProgress','Implemented','StandVerified','ParityVerified','Blocked')){throw "Unknown status: $($entry.Id)"}
 if($entry.Status -eq 'Implemented' -and -not $entry.Implementation){throw "Implemented scenario lacks implementation: $($entry.Id)"}
 foreach($column in @('Implementation','Tests','Evidence','ParityEvidence')){
  foreach($path in @($entry.$column -split ';' | Where-Object {$_})){
   $full=[IO.Path]::GetFullPath((Join-Path $repo $path))
   if(-not $full.StartsWith($repo+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase) -or -not (Test-Path -LiteralPath $full -PathType Leaf)){throw "Missing or external $column reference in $($entry.Id): $path"}
  }
 }
 if($entry.Status -in @('StandVerified','ParityVerified')){
  foreach($column in @('Implementation','Tests','Evidence')){if(-not $entry.$column){throw "Verified scenario lacks $column evidence: $($entry.Id)"}}
 }
 if($entry.Status -eq 'ParityVerified' -and -not $entry.ParityEvidence){throw "Missing actual legacy comparison: $($entry.Id)"}
 if($entry.Status -eq 'Blocked' -and -not $entry.Remaining){throw "Blocked scenario lacks reason: $($entry.Id)"}
 $byId[$entry.Id]=$entry
}
foreach($area in $areas){if(-not @($progress | Where-Object Area -eq $area).Count){throw "Area has no implementation scenarios: $area"}}
# One active area may contain several coupled scenarios in the user-authorized
# cycle: complete the area's logic first, then test/debug it together.
if(@($progress | Where-Object Status -eq InProgress | Select-Object -ExpandProperty Area -Unique).Count -gt 1){throw 'Finish the active area before starting another implementation.'}
$visited=@{}; $visiting=@{}
function Visit([string]$Id){
 if($visited.ContainsKey($Id)){return}
 if($visiting.ContainsKey($Id)){throw "Cyclic dependency: $Id"}
 if(-not $byId.ContainsKey($Id)){throw "Unknown dependency: $Id"}
 $visiting[$Id]=$true
 foreach($dependency in @($byId[$Id].DependsOn -split ';' | Where-Object {$_})){Visit $dependency}
 $visiting.Remove($Id); $visited[$Id]=$true
}
foreach($id in $byId.Keys){Visit $id}
foreach($entry in @($progress | Where-Object {$_.Status -in @('StandVerified','ParityVerified')})){
 foreach($dependency in @($entry.DependsOn -split ';' | Where-Object {$_})){
  if($byId[$dependency].Status -notin @('StandVerified','ParityVerified')){throw "Verified scenario has an unverified dependency: $($entry.Id) -> $dependency"}
 }
}
$source='Kesco.App.Win.DocView/Forms/MainFormDialog.cs'
$lines=[IO.File]::ReadAllLines((Join-Path $legacy $source),[Text.Encoding]::GetEncoding(1251))
$actual=@{}
for($i=0;$i -lt $lines.Length;$i++){
 if($lines[$i] -match '^\s*cl.Add\(new CommandManagement.Command\("([^"]+)",\s*([^,]+),\s*([^)]*)\)'){
  $actual[$Matches[1]]=@{Handler=$Matches[2].Trim();Availability=$Matches[3].Trim();Line=$i+1}
 }
}
$commands=@(Import-Csv (Join-Path $repo 'docs/migration-command-map.csv') -Encoding UTF8)
if($commands.Count -ne $actual.Count -or @($commands.Command | Select-Object -Unique).Count -ne $commands.Count){throw 'Command inventory count/uniqueness differs.'}
foreach($entry in $commands){
 $found=$actual[$entry.Command]
 if($null -eq $found -or $entry.Area -notin $areas -or $entry.Source -ne $source -or $entry.Baseline -ne 'cda8bc4' -or
    $entry.Handler -ne $found.Handler -or $entry.Availability -ne $found.Availability -or [int]$entry.Line -ne $found.Line){throw "Command inventory differs: $($entry.Command)"}
}
$contextSource='Kesco.App.Win.DocView/Misc/ContextMode.cs'
$enum=[IO.File]::ReadAllText((Join-Path $legacy $contextSource))
$enumNames=@([regex]::Matches($enum,'(?m)^\s*([A-Za-z]+)\s*(?:=\s*-?\d+)?\s*,?\s*$') | ForEach-Object {$_.Groups[1].Value})
$contexts=@(Import-Csv (Join-Path $repo 'docs/migration-context-map.csv') -Encoding UTF8)
if($contexts.Count -ne $enumNames.Count -or @($contexts.Context | Select-Object -Unique).Count -ne $contexts.Count){throw 'Context inventory count/uniqueness differs.'}
foreach($entry in $contexts){
 if($entry.Context -notin $enumNames -or $entry.Source -ne $contextSource -or $entry.Baseline -ne 'cda8bc4'){throw "Context differs: $($entry.Context)"}
 foreach($area in $entry.Areas.Split(';')){if($area -notin $areas){throw "Unknown context area: $area"}}
}
[pscustomobject]@{Success=$true;Areas=$areas.Count;DetailedAssignments=$assignedAreas.Count;Scenarios=$progress.Count;MainFormCommands=$commands.Count;Contexts=$contexts.Count;
 StandVerified=@($progress | Where-Object Status -eq StandVerified).Count;ParityVerified=@($progress | Where-Object Status -eq ParityVerified).Count;
 Note='Consistency only: does not run tests or establish completeness/parity of the legacy business rules.'}
