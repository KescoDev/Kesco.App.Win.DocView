<# .SYNOPSIS Finalizes an existing private validation epoch, including a separately resumed ON run. Never executes or relabels incomplete trials. #>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$EpochDirectory,
      [string]$FullPageOnDirectoryName='ui-full-cache',
      [string]$FullPageOnLifecycleDirectoryName='ui-full-cache-lifecycle')
$ErrorActionPreference='Stop'
$epoch=[IO.Path]::GetFullPath($EpochDirectory)
if(-not $epoch.StartsWith([IO.Path]::GetTempPath(),[StringComparison]::OrdinalIgnoreCase)){throw 'Private TEMP required'}
if($FullPageOnDirectoryName -notmatch '^ui-full-cache(-resumed)?$'){throw 'Closed ON result name required'}
if($FullPageOnLifecycleDirectoryName -notmatch '^(ui-full-cache-lifecycle|on-life-final)$'){throw 'Closed ON lifecycle result name required'}
$modes=@('self-check','cache-contract','cache-session','ui-presentation','ui','ui-full-cache','ui-lifecycle','ui-full-cache-lifecycle','ui-cache')
$proof=@(foreach($mode in $modes){
    $name=if($mode -eq 'ui-full-cache'){$FullPageOnDirectoryName}elseif($mode -eq 'ui-full-cache-lifecycle'){$FullPageOnLifecycleDirectoryName}else{$mode}
    $root=Join-Path $epoch $name
    $supervisor=Get-Content -LiteralPath (Join-Path $root ($mode+'-supervisor.json')) -Raw -Encoding UTF8|ConvertFrom-Json
    $lease=Get-Content -LiteralPath (Join-Path $root ('lease-'+$mode+'/lease-release.json')) -Raw -Encoding UTF8|ConvertFrom-Json
    if(-not $supervisor.Success -or -not $supervisor.NormalExit -or -not $supervisor.ActualExit -or $supervisor.ForcedCleanup -or $supervisor.NativeExitCode -ne 0 -or $supervisor.RemainingOwnedProcesses -ne 0 -or -not $lease.Success){throw 'Stage ownership incomplete'}
    [pscustomobject]@{Mode=$mode;Directory=$name;NormalExit=$true;ActualExit=$true;RemainingOwnedProcesses=0;LeaseSuccess=$true}
})
$offRoot=Join-Path $epoch 'ui';$onRoot=Join-Path $epoch $FullPageOnDirectoryName
$offEnvironment=Get-Content -LiteralPath (Join-Path $offRoot 'ui-environment.json') -Raw -Encoding UTF8|ConvertFrom-Json
$onEnvironment=Get-Content -LiteralPath (Join-Path $onRoot 'ui-full-cache-environment.json') -Raw -Encoding UTF8|ConvertFrom-Json
if(-not $offEnvironment.EnvironmentKey -or $offEnvironment.EnvironmentKey -ne $onEnvironment.EnvironmentKey){throw 'OFF/ON environment mismatch'}
# Windows PowerShell ConvertFrom-Json emits the JSON array as one pipeline object.
# Assign it directly so foreach visits binary records rather than one nested array.
$offBinaries=Get-Content -LiteralPath (Join-Path $offRoot 'lease-ui/binary-hashes.json') -Raw -Encoding UTF8|ConvertFrom-Json
$onBinaries=Get-Content -LiteralPath (Join-Path $onRoot 'lease-ui-full-cache/binary-hashes.json') -Raw -Encoding UTF8|ConvertFrom-Json
if(-not $offBinaries.Count -or @($offBinaries|Where-Object {-not $_.Role -or -not $_.Name -or $_.Sha256 -notmatch '^[A-Fa-f0-9]{64}$'}).Count){throw 'Invalid OFF binary manifest'}
if($offBinaries.Count -ne $onBinaries.Count){throw 'OFF/ON binary count mismatch'}
foreach($binary in $offBinaries){
    $match=@($onBinaries|Where-Object{$_.Role -eq $binary.Role -and $_.Name -eq $binary.Name -and $_.Sha256 -eq $binary.Sha256})
    if($match.Count -ne 1){throw 'OFF/ON binary mismatch'}
}
$off=@(Get-Content -LiteralPath (Join-Path $offRoot 'ui-operations.jsonl') -Encoding UTF8|ForEach-Object{$_|ConvertFrom-Json})
$on=@(Get-Content -LiteralPath (Join-Path $onRoot 'ui-full-cache-operations.jsonl') -Encoding UTF8|ForEach-Object{$_|ConvertFrom-Json})
$pairs=0
foreach($row in $off|Where-Object{$_.Scenario -eq 'wpf-page-return-first-last-warm' -and $_.Outcome -eq 'PASS'}){
    $match=@($on|Where-Object{$_.Scenario -eq $row.Scenario -and $_.Corpus -eq $row.Corpus -and $_.Iteration -eq $row.Iteration -and $_.Outcome -eq 'PASS'})
    if($match.Count -ne 1 -or $match[0].Width -ne $row.Width -or $match[0].Height -ne $row.Height -or $match[0].PixelSha256 -ne $row.PixelSha256){throw 'OFF/ON rendition mismatch'}
    $pairs++
}
if($pairs -ne 46){throw 'OFF/ON warm comparison count mismatch'}
$offCalls=@($off|Where-Object{$_.Scenario -eq 'full-page-cache-return-calls' -and -not $_.Warmup})
$onCalls=@($on|Where-Object{$_.Scenario -eq 'full-page-cache-return-calls' -and -not $_.Warmup})
$failedOperations=@(foreach($stage in $proof){
    $path=Join-Path (Join-Path $epoch $stage.Directory) ($stage.Mode+'-operations.jsonl')
    if(Test-Path -LiteralPath $path){Get-Content -LiteralPath $path -Encoding UTF8|ForEach-Object{$_|ConvertFrom-Json}|Where-Object Outcome -eq 'FAIL'|Select-Object @{Name='Mode';Expression={$stage.Mode}},Corpus,Scenario,Iteration,WallMs,FailureType}
})
[pscustomobject]@{
    Success=$true;Status='COMPLETED_MEASUREMENTS_WITH_PRODUCT_FAILURES';Utc=[DateTime]::UtcNow
    ExpectedStages=$modes;CompletedStages=$modes;StageProof=$proof;EnvironmentKey=$offEnvironment.EnvironmentKey;BinaryPairs=$offBinaries.Count
    CacheOutcomes=[pscustomobject]@{WarmPagePairs=$pairs;PixelsEqual=$true;OffNativeFullPageRenders=($offCalls.FullPageNativeCalls|Measure-Object -Sum).Sum;OnNativeFullPageRenders=($onCalls.FullPageNativeCalls|Measure-Object -Sum).Sum;OnWarmZeroNativeRender=(@($onCalls|Where-Object FullPageNativeCalls -gt 0).Count -eq 0)}
    ProductFailures=$failedOperations
    InterruptedTrials=@(
        if($FullPageOnDirectoryName -ne 'ui-full-cache'){[pscustomobject]@{Directory='ui-full-cache';Status='INCOMPLETE';Reason='Supervisor and lease completion receipts absent; cause unknown';UsedForComparison=$false}}
        if($FullPageOnLifecycleDirectoryName -ne 'ui-full-cache-lifecycle'){
            [pscustomobject]@{Directory='ui-full-cache-lifecycle';Status='NOT_STARTED';Reason='Long path prevented setup; first typed receipt preserved';UsedForComparison=$false}
            [pscustomobject]@{Directory='ui-full-cache-lifecycle-resumed';Status='NOT_STARTED';Reason='Guard atomic temporary path exceeded legacy Windows path bound';UsedForComparison=$false}
            [pscustomobject]@{Directory='on-life';Status='USER_INTERRUPTED';Reason='User confirmed manually closing both DocView test windows';UsedForComparison=$false}
        }
    )
    OldEpochMerged=$false;ProductFilesChanged=$false;DefaultsChanged=$false;SqlAccess=$false;SchemaChecksRun=$false;GitPublished=$false
}|ConvertTo-Json -Depth 6|Set-Content -LiteralPath (Join-Path $epoch 'final-validation-receipt.json') -Encoding UTF8
Write-Output 'Completed stages and OFF/ON evidence verified; product failures retained separately.'
