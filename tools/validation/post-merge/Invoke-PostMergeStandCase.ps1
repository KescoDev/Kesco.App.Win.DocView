<#
.SYNOPSIS
Finite external lease and owned-process harness for post-merge SQL/GUI runners.
.DESCRIPTION
Exact product merge only, with the separately recorded authorized validation guard overlay.
Fresh fail-closed inventory after acquire; actual retained process instances include launcher
and observed descendants. No ACL/product/fixture setup changes.
Read-only fixture admission precedes SQL tests. Artifacts and raw diagnostics stay in TEMP.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Repository,[Parameter(Mandatory)][string]$ArtifactDirectory,
    [ValidateSet('FullTests','CombinedGui','ImageFullLocal','ImageFullUnc','ImageLostSave','ImageLostDelete','ProcessChurn')][string]$Case='FullTests',
    [Parameter(Mandatory)][string]$ExpectedSourceSha,[string]$AdmissionFile,[switch]$ScenarioWorker)
$ErrorActionPreference='Stop'
# No tool/child starts until the supervisor admits this launcher to its private job.
if($ScenarioWorker){
    if(-not $AdmissionFile){throw 'Owned admission barrier required'}
    $barrier=[Diagnostics.Stopwatch]::StartNew()
    while(-not [IO.File]::Exists($AdmissionFile)){
        if($barrier.Elapsed.TotalSeconds -ge 30){throw 'Owned admission deadline exceeded'}
        Start-Sleep -Milliseconds 20
    }
}
$repositoryRoot=[IO.Path]::GetFullPath($Repository)
$artifact=[IO.Path]::GetFullPath($ArtifactDirectory)
. (Join-Path $PSScriptRoot 'Assert-ValidationSource.ps1')
$source=Assert-DocViewValidationSource -Repository $repositoryRoot -ExpectedSourceSha $ExpectedSourceSha
if(-not $artifact.StartsWith([IO.Path]::GetTempPath(),[StringComparison]::OrdinalIgnoreCase) -or $artifact.Contains('"') -or $repositoryRoot.Contains('"')){throw 'Private TEMP and literal paths required'}
$null=New-Item -ItemType Directory -Path $artifact -Force
$tools=Join-Path $repositoryRoot 'tools'
. (Join-Path $tools 'Write-DocViewUiScenarioState.ps1')
. (Join-Path $tools 'validation/workspace-composition/StandLeaseGuard.ps1')
. (Join-Path $PSScriptRoot 'OwnedProcessIdentity.ps1')
if($ScenarioWorker){
    try{
        if($Case -eq 'ProcessChurn'){
            $children=[Collections.Generic.List[Diagnostics.Process]]::new()
            try{
                for($batch=0;$batch -lt 3;$batch++){
                    for($index=0;$index -lt 12;$index++){
                        $childInfo=[Diagnostics.ProcessStartInfo]::new((Join-Path $PSHOME 'powershell.exe'),'-NoProfile -NonInteractive -Command "Start-Sleep -Milliseconds 250; exit 0"')
                        $childInfo.UseShellExecute=$false;$childInfo.CreateNoWindow=$true
                        $child=[Diagnostics.Process]::Start($childInfo);$null=$child.Handle;$children.Add($child)
                    }
                    foreach($child in $children){if(-not $child.WaitForExit(10000) -or $child.ExitCode -ne 0){throw 'Churn child did not exit normally'}}
                }
                Write-DocViewScenarioJson (Join-Path $artifact 'process-churn-result.json') ([pscustomobject]@{Success=$true;Children=$children.Count;NormalExit=$true})
            }finally{foreach($child in $children){if(-not $child.HasExited){$child.Kill();$null=$child.WaitForExit(5000)};$child.Dispose()}}
        }elseif($Case -eq 'FullTests'){
            & (Join-Path $tools 'validation/combined/Invoke-CombinedTests.ps1') -ArtifactDirectory $artifact -RunName mval02-full -DeadlineSeconds 1860
        }elseif($Case -eq 'CombinedGui'){
            & (Join-Path $tools 'validation/combined/Invoke-CombinedGui.ps1') -ArtifactDirectory $artifact -Only @('ui-self-test','shell','archive-sql','archive-sql-notifications','NativeContent','EditorConflict','SaveRecovery')
        }else{
            $mode=if($Case -eq 'ImageLostSave'){'LostSave'}elseif($Case -eq 'ImageLostDelete'){'LostDelete'}else{'Full'}
            $imageResult=& (Join-Path $tools 'validation/image-workflow/Test-DocViewImageWorkflow.ps1') -ArtifactDirectory (Join-Path $artifact 'scenario') -Case $mode -Unc:($Case -eq 'ImageFullUnc')
            $imageResult
            $record=Get-Content -LiteralPath (Join-Path $artifact 'scenario/result.json') -Raw -Encoding UTF8|ConvertFrom-Json
            if($record.Success -ne $true -or $record.NativeExitCode -ne 0){throw 'Image success and native exit unproven'}
        }
        if($LASTEXITCODE -ne 0){throw 'Existing runner reported nonzero exit'}
        exit 0
    }catch{
        Write-DocViewScenarioJson (Join-Path $artifact 'harness-worker-failure.json') ([pscustomobject]@{FailureType=$_.Exception.GetType().Name;Case=$Case})
        exit 1
    }
}
function Read-SyntheticStand{
    Add-Type -AssemblyName System.Data
    $connection=[Data.SqlClient.SqlConnection]::new('Server=localhost;Database=Документы;Integrated Security=true;Encrypt=true;TrustServerCertificate=true;Connect Timeout=5')
    try{
        $connection.Open();$command=$connection.CreateCommand();$command.CommandTimeout=10
        $command.CommandText=@'
SELECT
 CASE WHEN CAST(SERVERPROPERTY('Edition') AS nvarchar(128)) LIKE '%Developer%'
 AND (SELECT COUNT(*) FROM dbo.Документы)=140
 AND NOT EXISTS(SELECT 1 FROM dbo.Документы WHERE Описание NOT LIKE N'DOCVIEW-TEST-v1:%')
 AND EXISTS(SELECT 1 FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID() AND Login='docview.test.operator' AND Примечания=N'DOCVIEW-TEST-v1')
 AND NOT EXISTS(SELECT 1 FROM dbo.РегистрацияРассылки) THEN 1 ELSE 0 END;
'@
        $valid=[int]$command.ExecuteScalar() -eq 1
        if(-not $valid){throw 'Existing synthetic SQL fixture unavailable'}
        $source='C:\docView_migration\TestArchive\v1\0000\00000001.pdf'
        [pscustomobject]@{SqlSyntheticGuard=$true;OriginalPdfSha256=(Get-FileHash -LiteralPath $source).Hash;SetupRun=$false;SchemaChecksRun=$false;Utc=[DateTime]::UtcNow.ToString('o')}
    }finally{$connection.Dispose()}
}
$imageCase=$Case -like 'Image*'
$mutex=[Threading.Mutex]::new($false,'Global\DocView.AgentAB.StandLease')
$desktopMutex=if($Case -eq 'CombinedGui' -or $imageCase){[Threading.Mutex]::new($false,'Local\DocView.AgentAB.StandLease')}else{$null}
$inventories=[Collections.Generic.List[object]]::new()
$scriptPath=$PSCommandPath
try{
    $acquire={
        $held=$false
        try{$held=$mutex.WaitOne(0)}catch [Threading.AbandonedMutexException]{$held=$true}
        if($held -and $desktopMutex){
            try{$desktopHeld=$desktopMutex.WaitOne(0)}catch [Threading.AbandonedMutexException]{$desktopHeld=$true}
            catch{$mutex.ReleaseMutex();throw}
            if(-not $desktopHeld){$mutex.ReleaseMutex();$held=$false}
        }
        [pscustomobject]@{Held=$held}
    }
    $inventory={$facts=@(Get-DocViewStandProcessFacts);$inventories.Add([pscustomobject]@{Utc=[DateTime]::UtcNow.ToString('o');RelevantProcesses=$facts});Write-DocViewScenarioJson (Join-Path $artifact 'process-inventory.json') @($inventories.ToArray());$facts}
    $run={param($name)
        $caseDirectory=Join-Path $artifact $name
        $null=New-Item -ItemType Directory -Path $caseDirectory -Force
        $sqlCase=$name -in @('FullTests','CombinedGui')
        $before=$null
        if($sqlCase){$before=Read-SyntheticStand;Write-DocViewScenarioJson (Join-Path $caseDirectory 'stand-before.json') $before}
        $deadline=if($name -eq 'FullTests'){1980}elseif($name -eq 'CombinedGui'){3000}elseif($name -eq 'ProcessChurn'){90}else{720}
        $admission=Join-Path $caseDirectory 'launcher-admitted'
        $start=[Diagnostics.ProcessStartInfo]::new((Join-Path $PSHOME 'powershell.exe'),('-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "'+$scriptPath+'" -ScenarioWorker -Repository "'+$repositoryRoot+'" -ArtifactDirectory "'+$caseDirectory+'" -Case '+$name+' -ExpectedSourceSha '+$ExpectedSourceSha+' -AdmissionFile "'+$admission+'"'))
        $start.WorkingDirectory=$repositoryRoot;$start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
        Write-DocViewScenarioJson (Join-Path $caseDirectory 'source.json') $source
        $fixture='C:\docView_migration\TestArchive\v1\0000\00000001.pdf'
        $fixtureBefore=(Get-FileHash -LiteralPath $fixture).Hash
        Write-DocViewScenarioJson (Join-Path $caseDirectory 'fixture-before.json') ([pscustomobject]@{SourceSha256=$fixtureBefore;SetupRun=$false})
        try{
            Invoke-DocViewOwnedProcess -StartInfo $start -ArtifactDirectory $caseDirectory -AdmissionFile $admission -DeadlineSeconds $deadline
        }finally{
            $fixtureAfter=(Get-FileHash -LiteralPath $fixture).Hash
            Write-DocViewScenarioJson (Join-Path $caseDirectory 'fixture-after.json') ([pscustomobject]@{SourceSha256=$fixtureAfter;Preserved=($fixtureBefore -eq $fixtureAfter);SetupRun=$false})
            if($sqlCase){$after=Read-SyntheticStand;Write-DocViewScenarioJson (Join-Path $caseDirectory 'stand-after.json') $after;if($after.OriginalPdfSha256 -ne $before.OriginalPdfSha256){throw 'Original fixture source changed'}}
            if($fixtureBefore -ne $fixtureAfter){throw 'Original fixture source changed'}
        }
    }
    $proof={param($name) Test-DocViewOwnedCaseExit -CaseDirectory (Join-Path $artifact $name)}
    $null=Invoke-DocViewStandLeaseBatch -Cases @($Case) -Acquire $acquire -Release {try{if($desktopMutex){$desktopMutex.ReleaseMutex()}}finally{$mutex.ReleaseMutex()}} -GetLiveProcesses $inventory -RunCase $run -ProveOwnExit $proof -WriteReceipt {param($receipt) Write-DocViewScenarioJson (Join-Path $artifact 'lease-batch-receipt.json') $receipt}
}finally{$mutex.Dispose();if($desktopMutex){$desktopMutex.Dispose()}}
