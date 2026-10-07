<# .SYNOPSIS Resumes remaining supervised checks after VM restart/headroom recovery, using a fresh OFF/ON comparison epoch. Does not publish Git changes. #>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArtifactRoot)
$ErrorActionPreference='Stop'
$artifact=[IO.Path]::GetFullPath($ArtifactRoot)
if(-not $artifact.StartsWith([IO.Path]::GetTempPath(),[StringComparison]::OrdinalIgnoreCase)){throw 'Private TEMP required'}
$memory=Get-CimInstance Win32_OperatingSystem
if($memory.FreePhysicalMemory -lt 2621440 -or (Get-PSDrive C).Free -lt 10GB){throw 'Wait for >=2.5 GiB free RAM and >=10 GiB free disk; no measurements started'}
& (Join-Path $PSScriptRoot 'Prepare-Validation.ps1') -ArtifactRoot $artifact
$worker=Join-Path $artifact 'source/src/DocView.Imaging.Worker/bin/Release/net10.0/win-x64/DocView.Imaging.Worker.exe'
$workerDll=[IO.Path]::ChangeExtension($worker,'dll')
if((Get-FileHash -LiteralPath $workerDll -Algorithm SHA256).Hash -ne '3BA02D475645FE786E01AF8D0A15A7F19BCD9F983425704463A765E8AFC04148'){throw 'Pinned worker binary mismatch'}
$epoch=Join-Path $artifact ('final-validation-'+[DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss')+'-'+[Guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Directory -Path $epoch
$stages=@('self-check','cache-contract','cache-session','ui-presentation','ui','ui-full-cache','ui-lifecycle','ui-full-cache-lifecycle','ui-cache')
$completed=[Collections.Generic.List[string]]::new();$success=$false;$failureType=$null;$failedStage=$null;$cacheOutcomes=$null;$pixelComparisons=0;$selfProof=$null
try{
    foreach($mode in $stages){
        $result=Join-Path $epoch $mode
        if($mode -in @('self-check','cache-contract')){$null=New-Item -ItemType Directory -Path $result}
        else{& (Join-Path $PSScriptRoot 'New-Repetition.ps1') -CorpusRoot $artifact -ResultDirectory $result}
        Write-Output ('Starting supervised stage: '+$mode)
        & (Join-Path $PSScriptRoot 'Invoke-Measurement.ps1') -ArtifactDirectory $result -WorkerExecutable $worker -Mode $mode
        $completed.Add($result)
    }
    $mode='summarize-compare'
    & (Join-Path $PSScriptRoot 'Summarize-Measurement.ps1') -RunDirectory @($completed) -OutputDirectory (Join-Path $epoch 'summary')
    $pair=Import-Csv -LiteralPath (Join-Path $epoch 'summary/baseline.csv')|Where-Object{$_.Mode -in @('ui','ui-full-cache')}
    if(@($pair|Where-Object RunComplete -ne 'True').Count -or @($pair.EnvironmentKey|Select-Object -Unique).Count -ne 1){throw 'OFF/ON environment or completion mismatch; no valid comparison'}
    $off=@(Get-Content -LiteralPath (Join-Path $epoch 'ui/ui-operations.jsonl') -Encoding UTF8|ForEach-Object{$_|ConvertFrom-Json})
    $on=@(Get-Content -LiteralPath (Join-Path $epoch 'ui-full-cache/ui-full-cache-operations.jsonl') -Encoding UTF8|ForEach-Object{$_|ConvertFrom-Json})
    foreach($row in $off|Where-Object{$_.Scenario -eq 'wpf-page-return-first-last-warm' -and $_.Outcome -eq 'PASS'}){
        $match=@($on|Where-Object{$_.Scenario -eq $row.Scenario -and $_.Corpus -eq $row.Corpus -and $_.Iteration -eq $row.Iteration -and $_.Outcome -eq 'PASS'})
        if($match.Count -ne 1 -or $match[0].Width -ne $row.Width -or $match[0].Height -ne $row.Height -or $match[0].PixelSha256 -ne $row.PixelSha256){throw 'OFF/ON rendition fidelity mismatch'}
        $pixelComparisons++
    }
    if($pixelComparisons -ne 46){throw 'OFF/ON warm comparison count mismatch'}
    $offCalls=@($off|Where-Object{$_.Scenario -eq 'full-page-cache-return-calls' -and -not $_.Warmup})
    $onCalls=@($on|Where-Object{$_.Scenario -eq 'full-page-cache-return-calls' -and -not $_.Warmup})
    $cacheOutcomes=[pscustomobject]@{WarmPagePairs=$pixelComparisons;PixelsEqual=$true;OffNativeFullPageRenders=($offCalls.FullPageNativeCalls|Measure-Object -Sum).Sum;
        OnNativeFullPageRenders=($onCalls.FullPageNativeCalls|Measure-Object -Sum).Sum;OnWarmZeroNativeRender=(@($onCalls|Where-Object FullPageNativeCalls -gt 0).Count -eq 0)}
    $selfSupervisor=Get-Content -LiteralPath (Join-Path $epoch 'self-check/self-check-supervisor.json') -Raw -Encoding UTF8|ConvertFrom-Json
    $selfLease=Get-Content -LiteralPath (Join-Path $epoch 'self-check/lease-self-check/lease-release.json') -Raw -Encoding UTF8|ConvertFrom-Json
    if(-not $selfSupervisor.Success -or -not $selfSupervisor.ActualExit -or $selfSupervisor.RemainingOwnedProcesses -ne 0 -or -not $selfLease.Success){throw 'Self-check ownership incomplete'}
    $selfProof=[pscustomobject]@{NormalExit=$selfSupervisor.NormalExit;ActualExit=$selfSupervisor.ActualExit;RemainingOwnedProcesses=$selfSupervisor.RemainingOwnedProcesses;LeaseSuccess=$selfLease.Success}
    $success=$true
}catch{
    $failureType=$_.Exception.GetType().Name
    $failedStage=$mode
    throw 'Final validation incomplete; private typed receipt preserved; do not publish as complete'
}finally{
    [pscustomobject]@{Success=$success;FailureType=$failureType;FailedStage=$failedStage;Utc=[DateTime]::UtcNow;ExpectedStages=$stages;CompletedStages=@($completed|ForEach-Object{[IO.Path]::GetFileName($_)});
        CacheOutcomes=$cacheOutcomes;SelfCheck=$selfProof;
        OldEpochMerged=$false;ProductFilesChanged=$false;GitPublished=$false;DefaultsChanged=$false;SqlAccess=$false;SchemaChecksRun=$false}|ConvertTo-Json -Depth 4|Set-Content -LiteralPath (Join-Path $epoch 'final-validation-receipt.json') -Encoding UTF8
}
Write-Output ('Results ready for audit review in private directory: '+$epoch)
