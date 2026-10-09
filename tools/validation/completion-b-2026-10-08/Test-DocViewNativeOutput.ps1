<#
.SYNOPSIS
Native archive discovery and user-authorized synthetic Download smoke with real SQL audit.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArtifactDirectory, [switch]$ScenarioWorker)
$ErrorActionPreference='Stop'
$tools=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
. "$tools\validation\ui-parity\CompletedDialogStandGuard.ps1"
if(-not $ScenarioWorker){
    $lease=$null; $previous=$env:DOCVIEW_COMPLETION_B_LEASE_OWNER
    $context=[pscustomobject]@{Held=$false;AcquireKind='Normal';Preflight=$null;CaseStarted=$false;CaseSucceeded=$false}
    if((Test-Path -LiteralPath $ArtifactDirectory) -and @(Get-ChildItem -LiteralPath $ArtifactDirectory -Force).Count){throw 'FRESH_ARTIFACTS_REQUIRED'}
    try{
        $created=$false; $lease=[Threading.Mutex]::new($false,('Local\DocView.Run.'+[guid]::NewGuid().ToString('N')),[ref]$created)
        if($created){$context.AcquireKind='New'}
        Enter-CompletedDialogStandLease $lease $context
        $env:DOCVIEW_COMPLETION_B_LEASE_OWNER=[string]$PID; $context.CaseStarted=$true
        $case=& "$tools\Invoke-DocViewUiScenario.ps1" -ScriptPath $PSCommandPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds 240 -StepTimeoutSeconds 45
        if($case.Success -ne $true){throw 'NATIVE_ACCESS_CASE_FAILED'}
        $context.CaseSucceeded=$true; $case
    }finally{
        $proof=[pscustomobject]@{Readable=$false;Reusable=$false;Success=$false;Reason='FINAL_IDENTITY_UNREADABLE'}
        $mutexReturned=$false
        try{
            if($context.Held){
                try{
                    # Even artifact-directory or cleanup-proof failures must return the lease.
                    $null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
                    Save-CompletedDialogGuardJson (Join-Path $ArtifactDirectory 'stand-preflight.json') $context.Preflight
                    $proof=Get-CompletedDialogReleaseProof (Join-Path $ArtifactDirectory 'known-owned-processes.json') $context
                    Save-CompletedDialogGuardJson (Join-Path $ArtifactDirectory 'stand-first-postflight.json') $proof
                    $drain=[Diagnostics.Stopwatch]::StartNew()
                    while(-not $proof.Reusable -and $drain.Elapsed.TotalSeconds -lt 10){
                        Start-Sleep -Milliseconds 200
                        $proof=Get-CompletedDialogReleaseProof (Join-Path $ArtifactDirectory 'known-owned-processes.json') $context
                    }
                    Save-CompletedDialogGuardJson (Join-Path $ArtifactDirectory 'stand-final-inventory.json') $proof
                }catch{
                    $proof=[pscustomobject]@{Readable=$false;Reusable=$false;Success=$false;Reason='FINAL_IDENTITY_UNREADABLE'}
                    Save-CompletedDialogGuardJson (Join-Path $ArtifactDirectory 'stand-final-inventory.json') $proof
                }finally{
                    $lease.ReleaseMutex()
                    $mutexReturned=$true
                    # Returning a mutex alone never proves the shared stand reusable.
                    if($proof.Reusable){Write-Host 'RUN_FINISHED: owned processes exited; private mutex returned.'}
                    Save-CompletedDialogGuardJson (Join-Path $ArtifactDirectory 'lease-release.json') ([pscustomobject]@{Lease='PrivateInvocation';SharedLock=$false;MutexReturned=$true;ReusableStand=$proof.Reusable})
                }
            }
        }finally{
            try{if($lease){$lease.Dispose()}}
            finally{$env:DOCVIEW_COMPLETION_B_LEASE_OWNER=$previous}
        }
        if($context.Held -and (-not $mutexReturned -or -not $proof.Reusable)){throw 'STAND_NOT_REUSABLE'}
    }
    return
}
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
. "$tools\Write-DocViewUiScenarioState.ps1"
$script:version=0; $script:handle=0; $process=$null; $connection=$null
$script:ledger=Join-Path $ArtifactDirectory 'known-owned-processes.json'
$script:known=@(Get-CompletedDialogOwnIdentity $PID 'scenario-worker')
$owner=Get-CompletedDialogOwnIdentity ([int]$env:DOCVIEW_COMPLETION_B_LEASE_OWNER) 'lease-owner'
if($script:known[0].ParentId -ne $owner.Id){throw 'LEASE_OWNER_NOT_PARENT'}
$script:known+=$owner
Save-CompletedDialogGuardJson $script:ledger ([pscustomobject]@{Version=1;Known=$script:known})
function Step([string]$Label){
    $script:version++
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'state.json') ([pscustomobject]@{Version=$script:version;LastAction=$Label;ExpectedState=$Label;WindowHandle=$script:handle})
}
function Sql([string]$Text){
    $command=$connection.CreateCommand(); $command.CommandTimeout=10; $command.CommandText=$Text
    try{ $table=[Data.DataTable]::new(); $reader=$command.ExecuteReader(); try{$table.Load($reader)}finally{$reader.Dispose()}; return ,$table }finally{$command.Dispose()}
}
function Observe{
    $watch=[Diagnostics.Stopwatch]::StartNew()
    do{
        $script:known=Update-CompletedDialogKnownProcesses $script:ledger $script:known
        $snapshot=Get-CompletedDialogStandSnapshot
        # Active owners/helpers are allowed only after exact creation/session matching.
        # Final postflight requires every child exit. A helper created between the
        # two bounded inventories must first enter the original identity ledger.
        $allowed=@(foreach($row in $snapshot.Rows){
            if(@($script:known | Where-Object {$_.Id -eq $row.Id -and $_.CreatedUtcTicks -eq $row.CreatedUtcTicks -and $_.SessionId -eq $row.SessionId}).Count){$row.Id}
        })
        $proof=Get-CompletedDialogStandProof $snapshot $script:known $allowed
        if($proof.Reusable){return}
        Save-CompletedDialogGuardJson (Join-Path $ArtifactDirectory ('action-process-observation-'+$script:version+'.json')) $proof
        if(@($proof.RelevantInventory | Where-Object {$_.Kind -eq 'CONFLICTING_RUNNER'}).Count){throw 'ACTUAL_FOREIGN_PROCESS_CONFLICT'}
        Start-Sleep -Milliseconds 100
    }while($watch.Elapsed.TotalSeconds -lt 3)
    throw 'ACTUAL_PROCESS_IDENTITY_NOT_ESTABLISHED'
}
function Find([string]$Id){
    $condition=[Windows.Automation.AndCondition]::new(
        [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$process.Id),
        [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))
    [Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Descendants,$condition)
}
function Wait([scriptblock]$Condition,[string]$Label){
    Step $Label; $watch=[Diagnostics.Stopwatch]::StartNew()
    do{if(& $Condition){return};if($process.HasExited){throw 'OWN_APP_EXITED_EARLY'};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt 20)
    throw $Label
}
function Driver([string]$Action,[string]$Id='', [string]$Text='',[long]$Window=$script:handle){
    Observe; Step "$Action $Id"
    if($Action -eq 'invoke' -and $Id -like 'Menu.*'){
        # WPF exposes one open popup peer through two tree paths. Collapse only
        # identical UIA runtime identities; different matching controls still deny.
        $condition=[Windows.Automation.AndCondition]::new(
            [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$process.Id),
            [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))
        $matches=@([Windows.Automation.AutomationElement]::RootElement.FindAll([Windows.Automation.TreeScope]::Descendants,$condition))
        $identities=@($matches | ForEach-Object {($_.GetRuntimeId() -join '/')} | Select-Object -Unique)
        if($identities.Count -ne 1){throw 'MENU_IDENTITY_NOT_UNIQUE'}
        $matches[0].GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
        Observe; return
    }
    $arguments=@{Action=$Action;ProcessId=$process.Id;WindowHandle=$Window;TimeoutSeconds=8}
    if($Id){$arguments.AutomationId=$Id};if($Action -eq 'set-text'){$arguments.Text=$Text}
    if($Action -eq 'key'){$arguments.Key=$Text}
    $null=& "$tools\Invoke-DocViewUi.ps1" @arguments
    Observe
}
function Snapshot{
    $table=Sql 'SELECT (SELECT COUNT(*) FROM dbo.Документы) Documents,(SELECT COUNT(*) FROM dbo.ИзображенияДокументов) Images,(SELECT COUNT(*) FROM dbo.logSaveDisk) DownloadAudits,(SELECT COUNT(*) FROM dbo.АрхивыИзображенийЛокальные) LocalMappings;'
    $row=$table.Rows[0]; return "$($row.Documents)/$($row.Images)/$($row.DownloadAudits)/$($row.LocalMappings)"
}
function Files{
    $root='C:\docView_migration\TestArchive\v1'
    $entries=@(Get-ChildItem -LiteralPath $root -Recurse -File)
    if($entries.Count -gt 4096 -or @(Get-ChildItem -LiteralPath $root -Recurse -Force | Where-Object {$_.Attributes -band [IO.FileAttributes]::ReparsePoint}).Count){throw 'FIXTURE_FILES_UNBOUNDED'}
    return ($entries | Sort-Object FullName | ForEach-Object {$_.FullName.Substring($root.Length)+':'+$_.Length+':'+(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash}) -join "`n"
}
try{
    Step 'actual SID Developer synthetic-only fixture guard'
    $connection=[Data.SqlClient.SqlConnection]::new('Server=localhost;Database=Документы;Integrated Security=true;Connect Timeout=5');$connection.Open()
    $guard=(Sql @'
SELECT CONVERT(int,SERVERPROPERTY('EngineEdition')) Edition,HOST_NAME() HostName,IS_SRVROLEMEMBER('sysadmin') Sysadmin,
 (SELECT COUNT(*) FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID() AND Примечания=N'DOCVIEW-TEST-v1') Actors,
 (SELECT COUNT(*) FROM dbo.Документы) Documents,
 (SELECT COUNT(*) FROM dbo.Документы WHERE Описание LIKE N'DOCVIEW-TEST-v1:%') Synthetic,
 (SELECT COUNT(*) FROM dbo.АрхивыИзображенийЛокальные) LocalMappings;
'@).Rows[0]
    if($guard.Edition -ne 3 -or $guard.Actors -ne 1 -or $guard.Documents -lt 140 -or $guard.Synthetic -ne $guard.Documents -or $guard.LocalMappings -lt 1 -or $guard.HostName -ne $env:COMPUTERNAME){throw 'CURRENT_FIXTURE_GATE_MISMATCH'}
    $fixture=(Sql @'
SELECT TOP(1) w.КодДокументаВРаботе WorkItemId,w.КодДокумента DocumentId,
 dbo.fn_ПраваНаОтправкуДокументаИзАрхива(w.КодДокумента) Rights
FROM dbo.vwДокументыВРаботеСообщения w JOIN Инвентаризация.dbo.Сотрудники e ON e.КодСотрудника=w.КодСотрудника
WHERE e.SID=SUSER_SID() AND e.Примечания=N'DOCVIEW-TEST-v1' AND w.КодПапкиДокументов IS NULL ORDER BY w.Сообщение DESC,w.КодДокументаВРаботе DESC;
'@).Rows[0]
    if($null -eq $fixture -or $fixture.Rights -ne 7){throw 'INDEPENDENT_DOWNLOAD_GATE_MISMATCH'}
    $ip=(Sql 'DECLARE @IPs varchar(160); EXEC master.dbo.sp_GetIP @IPs OUTPUT; SELECT @IPs IPs;').Rows[0].IPs
    if([string]::IsNullOrWhiteSpace($ip)){throw 'ACTUAL_GETIP_EMPTY'}
    $image=(Sql "SELECT i.КодИзображенияДокумента Id,i.ТипИзображения Format FROM dbo.Документы d JOIN dbo.ИзображенияДокументов i ON i.КодИзображенияДокумента=d.КодИзображенияДокументаОсновного WHERE d.КодДокумента=$($fixture.DocumentId)").Rows[0]
    $sourcePath=Join-Path 'C:\docView_migration\TestArchive\v1' (('{0:D4}\{1:D8}.{2}' -f [int][Math]::Floor($image.Id/10000),[int]$image.Id,$image.Format.ToLowerInvariant()))
    $filesBefore=(Get-FileHash -LiteralPath $sourcePath).Hash
    $reason='DOCVIEW TEST native '+[guid]::NewGuid().ToString('N')
    $auditBefore=[int](Sql "SELECT COUNT(*) N FROM dbo.logSaveDisk WHERE ПричинаСохранения=N'$reason';").Rows[0].N
    Save-CompletedDialogGuardJson (Join-Path $ArtifactDirectory 'native-access-gates.json') ([pscustomobject]@{ActualHostName=$true;WorkstationSubstitution=$false;GetIP=$ip;LocalMappings=$guard.LocalMappings;Mask=7;ActorSysadmin=[bool]$guard.Sysadmin;OrdinaryOperatorAccepted=$false})
    Step 'launch actual native SQL application'
    $start=[Diagnostics.ProcessStartInfo]::new($env:DOCVIEW_TEST_EXECUTABLE);$start.UseShellExecute=$false
    $start.EnvironmentVariables['DOCVIEW_LOG_DIRECTORY']=Join-Path $ArtifactDirectory 'logs'
    $start.EnvironmentVariables['DOCVIEW_ENVIRONMENT']='Development'
    $process=[Diagnostics.Process]::Start($start);$null=$process.Handle
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-process.json') ([pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks})
    $script:known+=Get-CompletedDialogOwnIdentity $process.Id 'native-application';Save-CompletedDialogGuardJson $script:ledger ([pscustomobject]@{Version=1;Known=$script:known})
    Wait {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'native main window'
    $script:handle=[long]$process.MainWindowHandle
    Wait {$null -ne (Find "Document.$($fixture.WorkItemId)")} 'actual work document loaded'
    Driver select "Document.$($fixture.WorkItemId)"
    Wait {(Find 'Archive.DocumentCard').Current.Name -like "*#$($fixture.DocumentId)*"} 'actual document selected'
    Driver key 'Menu.Document' 'DOWN';Wait {$null -ne (Find 'Menu.Save')} 'native save menu ready';Driver invoke 'Menu.Save'
    Wait {$null -ne (Find 'Save.Native.Archive.Window')} 'native archive discovery succeeded'
    $archiveWindow=(Find 'Save.Native.Archive.Window').Current.NativeWindowHandle
    Driver close '' '' $archiveWindow
    Wait {$null -eq (Find 'Save.Native.Archive.Window')} 'archive chooser closed without save'
    Driver key 'Menu.Document' 'DOWN';Wait {$null -ne (Find 'Menu.ArchiveImageOutput')} 'native archive output menu ready';Driver invoke 'Menu.ArchiveImageOutput'
    Wait {$null -ne (Find 'ArchiveOutput.Window')} 'actual archive output window'
    $outputWindow=(Find 'ArchiveOutput.Window').Current.NativeWindowHandle
    Wait {(Find 'ArchiveOutput.Status').Current.Name -like 'Выберите изображения*'} 'actual archive metadata selection'
    $destination=Join-Path $ArtifactDirectory 'output';$null=New-Item -ItemType Directory -Path $destination
    Driver set-text 'ArchiveOutput.Directory' $destination $outputWindow
    Driver set-text 'ArchiveOutput.Reason' $reason $outputWindow
    Driver toggle 'ArchiveOutput.ConfirmedLocal' '' $outputWindow
    Driver invoke 'ArchiveOutput.Save' '' $outputWindow
    Wait {(Find 'ArchiveOutput.Status').Current.Name -like 'Сохранено файлов: 1 из 1*'} 'real archive Download completed'
    if((Find 'ArchiveOutput.Save').Current.IsEnabled -or @(Get-ChildItem -LiteralPath $destination -File).Count -ne 1){throw 'DOWNLOAD_RESULT_OR_REPLAY_GATE_FAILED'}
    Driver invoke 'ArchiveOutput.Close' '' $outputWindow
    Wait {$null -eq (Find 'ArchiveOutput.Window')} 'archive output owned close'
    $collisionResults=@()
    foreach($policy in @('Replace','Skip','Cancel','CopyName')){
        Step "new explicit Download intent: $policy"
        $priorFile=Get-ChildItem -LiteralPath $destination -File
        $priorHash=(Get-FileHash -LiteralPath $priorFile.FullName).Hash
        Driver key 'Menu.Document' 'DOWN';Wait {$null -ne (Find 'Menu.ArchiveImageOutput')} 'output menu ready';Driver invoke 'Menu.ArchiveImageOutput'
        Wait {$null -ne (Find 'ArchiveOutput.Window')} 'next output window'
        $outputWindow=(Find 'ArchiveOutput.Window').Current.NativeWindowHandle
        Wait {(Find 'ArchiveOutput.Status').Current.Name -like 'Выберите изображения*'} 'fresh output selection'
        Driver set-text 'ArchiveOutput.Directory' $destination $outputWindow
        Driver set-text 'ArchiveOutput.Reason' $reason $outputWindow
        Driver toggle 'ArchiveOutput.ConfirmedLocal' '' $outputWindow
        Driver key 'ArchiveOutput.Collision' 'HOME' $outputWindow
        $index=@('CopyName','Replace','Skip','Cancel').IndexOf($policy)
        for($n=0;$n -lt $index;$n++){Driver key 'ArchiveOutput.Collision' 'DOWN' $outputWindow}
        Driver invoke 'ArchiveOutput.Save' '' $outputWindow
        $expected=if($policy -in @('Skip','Cancel')){'Сохранено файлов: 0 из 1*'}else{'Сохранено файлов: 1 из 1*'}
        Wait {(Find 'ArchiveOutput.Status').Current.Name -like $expected} "collision $policy completed"
        $files=@(Get-ChildItem -LiteralPath $destination -File)
        $expectedCount=if($policy -eq 'CopyName'){2}else{1}
        if($files.Count -ne $expectedCount -or (Find 'ArchiveOutput.Save').Current.IsEnabled){throw 'COLLISION_RESULT_OR_REPLAY_GATE_FAILED'}
        if($policy -in @('Skip','Cancel','CopyName') -and (Get-FileHash -LiteralPath $priorFile.FullName).Hash -ne $priorHash){throw 'COLLISION_EXISTING_TARGET_CHANGED'}
        $collisionResults+=[pscustomobject]@{Policy=$policy;Passed=$true;Files=$files.Count}
        Driver invoke 'ArchiveOutput.Close' '' $outputWindow
        Wait {$null -eq (Find 'ArchiveOutput.Window')} 'collision owner closed'
    }
    Driver close
    if(-not $process.WaitForExit(15000) -or $process.ExitCode -ne 0){throw 'NATIVE_APP_DRAIN_FAILED'}
    Observe
    $auditAfter=[int](Sql "SELECT COUNT(*) N FROM dbo.logSaveDisk WHERE ПричинаСохранения=N'$reason';").Rows[0].N
    if((Get-FileHash -LiteralPath $sourcePath).Hash -ne $filesBefore -or $auditAfter -ne $auditBefore+5){throw 'ORIGINAL_INTEGRITY_OR_AUDIT_COUNT_FAILED'}
    $outFile=Get-ChildItem -LiteralPath $destination -File
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Scenario='B completion native archive Download';Success=$true;NativeSaveDiscovery=$true;NativeSaveDispatched=$false;NativeDownload=$true;AuditDelta=$auditAfter-$auditBefore;CollisionPolicies=$collisionResults;OutputFiles=@($outFile | ForEach-Object {[pscustomobject]@{Bytes=$_.Length;SHA256=(Get-FileHash -LiteralPath $_.FullName).Hash}});OriginalsUnchanged=$true;AppExited=$true;AutomaticReplay=$false;OrdinaryOperatorAccepted=$false})
}catch{
    Save-CompletedDialogGuardJson (Join-Path $ArtifactDirectory 'first-failure.json') ([pscustomobject]@{Stage=$script:version;FailureType=$_.Exception.GetType().Name;FailureId=$_.FullyQualifiedErrorId;Line=$_.InvocationInfo.ScriptLineNumber;Command=$_.InvocationInfo.MyCommand.Name})
    if($process -and -not $process.HasExited -and $script:handle){
        try{& "$tools\Invoke-DocViewUi.ps1" -Action inspect -ProcessId $process.Id -WindowHandle $script:handle -TimeoutSeconds 3 | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $ArtifactDirectory 'failure-inspect.json') -Encoding UTF8}catch{}
    }
    throw 'NATIVE_ACCESS_CASE_FAILED'
}finally{
    if($process){if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()}
    if($connection){$connection.Dispose()}
}
