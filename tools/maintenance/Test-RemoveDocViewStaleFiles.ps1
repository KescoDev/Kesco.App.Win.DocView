#requires -Version 5.1
<# Isolated cleanup regression. Deletes only synthetic targets under a newly created private fixture. #>
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
$fixture=Join-Path ([IO.Path]::GetTempPath()) ('DocViewCleanup-selftest-'+[guid]::NewGuid().ToString('N'))
$migration=Join-Path $fixture 'migration';$temp=Join-Path $fixture 'temp';$outside=Join-Path $fixture 'outside'
foreach($path in @($migration,$temp,$outside)){$null=New-Item -ItemType Directory -Path $path}
$old=[DateTime]::UtcNow.AddDays(-3)
$checks=[Collections.Generic.List[string]]::new()
function Assert([string]$Name,[bool]$Pass){if(-not$Pass){throw ('SELFTEST_'+$Name)};$checks.Add($Name)}
function Directory([string]$Path){$null=New-Item -ItemType Directory -Path $Path -Force;return $Path}
function File([string]$Path,[string]$Value='synthetic'){
    $null=Directory ([IO.Path]::GetDirectoryName($Path));[IO.File]::WriteAllText($Path,$Value);return $Path
}
function Age([string]$Path){
    $item=Get-Item -LiteralPath $Path -Force;$item.CreationTimeUtc=$old;$item.LastWriteTimeUtc=$old
    if($item.PSIsContainer){foreach($child in Get-ChildItem -LiteralPath $Path -Recurse -Force){$child.CreationTimeUtc=$old;$child.LastWriteTimeUtc=$old}}
}
$stale=Directory (Join-Path $temp ('MSBuildTemp'+[guid]::NewGuid().ToString('N')));$null=File (Join-Path $stale 'scratch.tmp');Age $stale
$empty=Directory (Join-Path $temp 'abcdefgh.xyz');Age $empty
$random=Directory (Join-Path $temp 'ijklmnop.xyz');$randomFile=File (Join-Path $random 'keep.dat');Age $random
$recent=Directory (Join-Path $temp ('MSBuildTemp'+[guid]::NewGuid().ToString('N')));Age $recent;$recentFile=File (Join-Path $recent 'new.tmp')
$corpus=File (Join-Path $temp 'docview-img-perf-synthetic\corpus\heavy.tiff');Age ([IO.Path]::GetDirectoryName($corpus))
$external=File (Join-Path $outside 'keep.txt')
$junction=Join-Path $temp ('MSBuildTemp'+[guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Junction -Path $junction -Target $outside
$nested=Directory (Join-Path $temp ('MSBuildTemp'+[guid]::NewGuid().ToString('N')))
$null=New-Item -ItemType Junction -Path (Join-Path $nested 'link') -Target $outside
$gitScratch=Directory (Join-Path $temp ('MSBuildTemp'+[guid]::NewGuid().ToString('N')));$null=File (Join-Path $gitScratch '.git');Age $gitScratch
$repo=Directory (Join-Path $migration 'docView');& git -C $repo init --quiet;if($LASTEXITCODE){throw 'Fixture Git init failed'}
$source=File (Join-Path $repo 'DocumentEditingHostService.cs') 'protected source'
$project=File (Join-Path $repo 'src\A\A.csproj') '<Project />'
$bin=Directory (Join-Path $repo 'src\A\bin');$null=File (Join-Path $bin 'output.dll');Age $bin
$obj=Directory (Join-Path $repo 'src\A\obj');$null=File (Join-Path $obj 'generated.tmp');Age $obj
$project2=File (Join-Path $repo 'src\Б с пробелом\B.csproj') '<Project />'
$tracked=File (Join-Path $repo 'src\Б с пробелом\bin\tracked.txt');Age ([IO.Path]::GetDirectoryName($tracked))
& git -C $repo add -- src;if($LASTEXITCODE){throw 'Fixture Git stage failed'}
# Only the synthetic generated outputs in A are untracked; the Unicode/space path stays tracked.
& git -C $repo rm --cached --quiet -- src/A/bin/output.dll src/A/obj/generated.tmp;if($LASTEXITCODE){throw 'Fixture index preparation failed'}
$busy=Directory (Join-Path $temp ('MSBuildTemp'+[guid]::NewGuid().ToString('N')));$null=File (Join-Path $busy 'scratch.tmp');Age $busy
$helper=File (Join-Path $fixture 'live-reference.ps1') 'param([string]$WatchedPath) Start-Sleep -Seconds 8'
foreach($value in @($helper,$busy)){if($value.Contains('"')){throw 'Literal fixture arguments required'}}
$start=[Diagnostics.ProcessStartInfo]::new((Join-Path $PSHOME 'powershell.exe'),('-NoProfile -NonInteractive -File "'+$helper+'" -WatchedPath "'+$busy+'"'))
$start.UseShellExecute=$false;$start.CreateNoWindow=$true
$owned=[Diagnostics.Process]::Start($start)
$scriptPath=Join-Path $PSScriptRoot 'Remove-DocViewStaleFiles.ps1'
try{
    & $scriptPath -MigrationRoot $migration -TempRoot $temp -IncludeBuildOutputs
    Assert 'preview_preserves_candidates' ((Test-Path -LiteralPath $stale)-and(Test-Path -LiteralPath $bin)-and(Test-Path -LiteralPath $empty))
    & $scriptPath -MigrationRoot $migration -TempRoot $temp -IncludeBuildOutputs -Apply -WhatIf
    Assert 'whatif_preserves_candidates' ((Test-Path -LiteralPath $stale)-and(Test-Path -LiteralPath $bin)-and(Test-Path -LiteralPath $empty))
    & $scriptPath -MigrationRoot $migration -TempRoot $temp -IncludeBuildOutputs -Apply
    Assert 'stale_scratch_removed' (-not(Test-Path -LiteralPath $stale))
    Assert 'stale_empty_random_removed' (-not(Test-Path -LiteralPath $empty))
    Assert 'generated_bin_obj_removed' (-not(Test-Path -LiteralPath $bin)-and-not(Test-Path -LiteralPath $obj))
    Assert 'tracked_unicode_path_preserved' (Test-Path -LiteralPath $tracked)
    Assert 'source_preserved' ((Get-Content -LiteralPath $source -Raw)-eq'protected source')
    Assert 'recent_descendant_preserved' (Test-Path -LiteralPath $recentFile)
    Assert 'nonempty_random_preserved' (Test-Path -LiteralPath $randomFile)
    Assert 'corpus_preserved' (Test-Path -LiteralPath $corpus)
    Assert 'root_and_nested_reparse_targets_preserved' ((Test-Path -LiteralPath $junction)-and(Test-Path -LiteralPath $nested)-and(Test-Path -LiteralPath $external))
    Assert 'git_metadata_tree_preserved' (Test-Path -LiteralPath $gitScratch)
    Assert 'live_referenced_target_preserved' (Test-Path -LiteralPath $busy)
}finally{
    if(-not$owned.WaitForExit(15000)){throw 'Owned finite helper did not exit'}
    Assert 'owned_helper_normal_exit' ($owned.ExitCode-eq0);$owned.Dispose()
}
$receipt=[pscustomobject]@{Success=$true;Checks=$checks.ToArray();Fixture=$fixture;Scope='Synthetic fixture only; no real TEMP/migration cleanup executed'}
$receipt|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $fixture 'selftest-result.json') -Encoding UTF8
$receipt
