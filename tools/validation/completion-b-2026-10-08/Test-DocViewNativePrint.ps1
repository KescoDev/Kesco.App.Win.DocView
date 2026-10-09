<#
.SYNOPSIS
Native selected archive Print preview and disabled submission, with unchanged source/audit and owned cleanup.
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
function Driver([string]$Action,[string]$Id=''){
    Observe; Step "$Action $Id"
    if($Action -eq 'close'){
        $condition=[Windows.Automation.AndCondition]::new([Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$process.Id),[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NativeWindowHandleProperty,[int]$script:handle))
        $match=[Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Children,$condition)
        if(-not $match){throw 'OWN_WINDOW_MISSING'}
        $match.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).Close();return
    }
    $condition=[Windows.Automation.AndCondition]::new([Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$process.Id),[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))
    $matches=@([Windows.Automation.AutomationElement]::RootElement.FindAll([Windows.Automation.TreeScope]::Descendants,$condition))
    $identities=@($matches | ForEach-Object {($_.GetRuntimeId() -join '/')} | Select-Object -Unique)
    if($identities.Count -ne 1){throw 'OWN_CONTROL_IDENTITY_NOT_UNIQUE'}
    if($Action -eq 'invoke'){$matches[0].GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()}
    elseif($Action -eq 'select'){$matches[0].GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()}
    elseif($Action -eq 'expand'){$matches[0].GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()}
    else{throw 'UNSUPPORTED_SEMANTIC_ACTION'}
    Observe
}
try{
    Step 'actual SID Developer synthetic-only fixture guard'
    $connection=[Data.SqlClient.SqlConnection]::new('Server=localhost;Database=Документы;Integrated Security=true;Connect Timeout=5');$connection.Open()
    $guard=(Sql @"
SELECT CONVERT(int,SERVERPROPERTY('EngineEdition')) Edition,HOST_NAME() HostName,IS_SRVROLEMEMBER('sysadmin') Sysadmin,
 (SELECT COUNT(*) FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID() AND Примечания=N'DOCVIEW-TEST-v1') Actors,
 (SELECT COUNT(*) FROM dbo.Документы) Documents,
 (SELECT COUNT(*) FROM dbo.Документы WHERE Описание LIKE N'DOCVIEW-TEST-v1:%') Synthetic;
"@).Rows[0]
    if($guard.Edition -ne 3 -or $guard.Actors -ne 1 -or $guard.Documents -lt 140 -or $guard.Synthetic -ne $guard.Documents -or $guard.HostName -ne $env:COMPUTERNAME){throw 'CURRENT_FIXTURE_GATE_MISMATCH'}
    $fixture=(Sql @"
SELECT TOP(1) w.КодДокументаВРаботе WorkItemId,w.КодДокумента DocumentId,dbo.fn_ПраваНаОтправкуДокументаИзАрхива(w.КодДокумента) Rights
FROM dbo.vwДокументыВРаботеСообщения w JOIN Инвентаризация.dbo.Сотрудники e ON e.КодСотрудника=w.КодСотрудника
WHERE e.SID=SUSER_SID() AND e.Примечания=N'DOCVIEW-TEST-v1' AND w.КодПапкиДокументов IS NULL
 AND w.КодДокумента IN(SELECT КодДокумента FROM dbo.Документы WHERE Описание LIKE N'DOCVIEW-TEST-v1: B native %')
 AND EXISTS(SELECT 1 FROM dbo.ИзображенияДокументов i WHERE i.КодДокумента=w.КодДокумента AND i.ТипИзображения='TIF' AND i.КодХранилища=0)
ORDER BY w.Сообщение DESC,w.КодДокументаВРаботе DESC;
"@).Rows[0]
    if($null -eq $fixture -or ([int]$fixture.Rights -band 4) -ne 4){throw 'INDEPENDENT_PRINT_GATE_MISMATCH'}
    $image=(Sql "SELECT TOP(1) КодИзображенияДокумента Id,ТипИзображения Format FROM dbo.ИзображенияДокументов WHERE КодДокумента=$($fixture.DocumentId) AND ТипИзображения='TIF' AND КодХранилища=0 ORDER BY КодИзображенияДокумента DESC").Rows[0]
    $sourcePath=Join-Path 'C:\docView_migration\TestArchive\v1' (('{0:D4}\{1:D8}.{2}' -f [int][Math]::Floor($image.Id/10000),[int]$image.Id,$image.Format.ToLowerInvariant()))
    $sourceHash=(Get-FileHash -LiteralPath $sourcePath).Hash
    $auditSql="SELECT (SELECT COUNT(*) FROM dbo.logPrint WHERE КодИзображенияДокумента=$($image.Id)) PrintAudit,(SELECT COUNT(*) FROM dbo.logSaveDisk WHERE КодИзображенияДокумента=$($image.Id)) DownloadAudit;"
    $auditsBefore=(Sql $auditSql).Rows[0]
    $queue=Get-Printer -Name 'Microsoft Print to PDF' -ErrorAction Stop
    if($queue.Name -cne 'Microsoft Print to PDF'){throw 'READ_ONLY_QUEUE_MISSING'}
    $jobsBefore=@(Get-PrintJob -PrinterName $queue.Name).Count
    Step 'launch native SQL shell with submission disabled'
    $start=[Diagnostics.ProcessStartInfo]::new($env:DOCVIEW_TEST_EXECUTABLE);$start.UseShellExecute=$false
    $start.EnvironmentVariables['DOCVIEW_LOG_DIRECTORY']=Join-Path $ArtifactDirectory 'logs'
    $start.EnvironmentVariables['DOCVIEW_ENVIRONMENT']='Development'
    $start.EnvironmentVariables['DOCVIEW_NATIVE_PRINTER']=$queue.Name
    $start.EnvironmentVariables['DOCVIEW_NATIVE_PRINT_ENABLED']='0'
    $process=[Diagnostics.Process]::Start($start);$null=$process.Handle
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-process.json') ([pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks})
    $script:known+=Get-CompletedDialogOwnIdentity $process.Id 'native-application';Save-CompletedDialogGuardJson $script:ledger ([pscustomobject]@{Version=1;Known=$script:known})
    Wait {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'native main window'
    $script:handle=[long]$process.MainWindowHandle
    Wait {$null -ne (Find "Document.$($fixture.WorkItemId)")} 'actual work document loaded'
    Driver select "Document.$($fixture.WorkItemId)"
    Wait {(Find 'Archive.DocumentCard').Current.Name -like "*#$($fixture.DocumentId)*"} 'actual document selected'
    Wait {$null -ne (Find "Preview.Variant.Image.$($image.Id)")} 'native saved TIFF variant'
    Driver select "Preview.Variant.Image.$($image.Id)"
    Wait {(Find 'Preview.Edit').Current.IsEnabled} 'native source loaded'
    Driver expand 'Menu.Send';Wait {if(Find 'Menu.Print'){return $true}; (Find 'Menu.Send').GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand(); return $false} 'Print menu ready';Driver invoke 'Menu.Print'
    Wait {$null -ne (Find 'B16.Print')} 'native Print window'
    Driver invoke 'B16.ListPrinters'
    Wait {(Find 'B16.Status').Current.Name -eq 'Список принтеров загружен.'} 'real isolated printer catalog'
    Driver invoke 'B16.Preview'
    Wait {(Find 'B16.Status').Current.Name -eq 'Предпросмотр подготовлен.'} 'actual TIFF raster Print preview'
    Driver invoke 'B16.Submit'
    Wait {(Find 'B16.Status').Current.Name -eq 'Действие не выполнено. Проверьте доступность источника.'} 'disabled submission explicit refusal'
    if((Find 'B16.Reconcile').Current.IsEnabled -or (Find 'B16.Reprint').Current.IsEnabled){throw 'DISABLED_SUBMIT_FABRICATED_JOB'}
    Driver invoke 'B16.Close'
    Wait {$null -eq (Find 'B16.Print')} 'Print leases and helpers drained'
    Driver expand 'Menu.Send';Wait {if(Find 'Menu.Print'){return $true}; (Find 'Menu.Send').GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand(); return $false} 'Print reopen menu';Driver invoke 'Menu.Print'
    Wait {$null -ne (Find 'B16.Print')} 'Print reopened'
    Driver invoke 'B16.Preview'
    Wait {(Find 'B16.Status').Current.Name -eq 'Предпросмотр подготовлен.'} 'reopened source preview'
    Driver close
    if(-not $process.WaitForExit(15000) -or $process.ExitCode -ne 0){throw 'NATIVE_APP_DRAIN_FAILED'}
    Observe
    $auditsAfter=(Sql $auditSql).Rows[0]
    if((Get-FileHash -LiteralPath $sourcePath).Hash -ne $sourceHash -or $auditsAfter.PrintAudit -ne $auditsBefore.PrintAudit -or $auditsAfter.DownloadAudit -ne $auditsBefore.DownloadAudit -or @(Get-PrintJob -PrinterName $queue.Name).Count -ne $jobsBefore){throw 'ORIGINAL_AUDIT_OR_JOB_CHANGED'}
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Scenario='B native selected archive Print preview';Success=$true;SourceImageId=[int]$image.Id;SourceDocumentId=[int]$fixture.DocumentId;ActualQueueCatalog=$true;NativeTiffRasterPreview=$true;PreviewReopened=$true;SubmissionEnabled=$false;SubmissionRefused=$true;PrintAuditDelta=0;DownloadAuditDelta=0;OriginalsUnchanged=$true;AppExited=$true;OwnedChildDrained=$true;PhysicalPrintAccepted=$false;OrdinaryOperatorAccepted=$false})
}catch{
    Save-CompletedDialogGuardJson (Join-Path $ArtifactDirectory 'first-failure.json') ([pscustomobject]@{Stage=$script:version;FailureType=$_.Exception.GetType().Name;FailureId=$_.FullyQualifiedErrorId;Line=$_.InvocationInfo.ScriptLineNumber;Command=$_.InvocationInfo.MyCommand.Name})
    if($process -and -not $process.HasExited -and $script:handle){try{& "$tools\Invoke-DocViewUi.ps1" -Action inspect -ProcessId $process.Id -WindowHandle $script:handle -TimeoutSeconds 3 | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $ArtifactDirectory 'failure-inspect.json') -Encoding UTF8}catch{}}
    throw 'NATIVE_PRINT_CASE_FAILED'
}finally{
    if($process){if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()}
    if($connection){$connection.Dispose()}
}
