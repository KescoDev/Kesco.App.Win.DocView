<#
.SYNOPSIS
Native UI save using an owned synthetic source; one dispatch and retained unknown recovery.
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
        $case=& "$tools\Invoke-DocViewUiScenario.ps1" -ScriptPath $PSCommandPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds 240 -StepTimeoutSeconds 120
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
function Wait([scriptblock]$Condition,[string]$Label,[int]$Seconds=20){
    Step $Label; $watch=[Diagnostics.Stopwatch]::StartNew()
    do{if(& $Condition){return};if($process.HasExited){throw 'OWN_APP_EXITED_EARLY'};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt $Seconds)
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
function Picker{
    $condition=[Windows.Automation.AndCondition]::new([Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$process.Id),[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ClassNameProperty,'#32770'))
    $item=[Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Descendants,$condition)
    if($item){return [long]$item.Current.NativeWindowHandle};return 0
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
    $format=$env:DOCVIEW_COMPLETION_B_SAVE_FORMAT
    if([string]::IsNullOrEmpty($format)){$format='PDF'}
    if($format -cnotin @('PDF','TIF')){throw 'INVALID_NATIVE_SAVE_FIXTURE_FORMAT'}
    $saveEntry=$env:DOCVIEW_COMPLETION_B_SAVE_ENTRY
    if([string]::IsNullOrEmpty($saveEntry)){$saveEntry='New'}
    if($saveEntry -cnotin @('New','EditorSelected')){throw 'INVALID_NATIVE_SAVE_ENTRY'}
    if($saveEntry -eq 'EditorSelected' -and $format -ne 'TIF'){throw 'EDITOR_PHYSICAL_CASE_REQUIRES_TIFF'}
    $fixtureTarget=if($saveEntry -eq 'EditorSelected'){' AND w.КодДокумента=37306 '}else{''}
    $fixture=(Sql (@'
SELECT TOP(1) w.КодДокументаВРаботе WorkItemId,w.КодДокумента DocumentId,
 dbo.fn_ПраваНаОтправкуДокументаИзАрхива(w.КодДокумента) Rights
FROM dbo.vwДокументыВРаботеСообщения w JOIN Инвентаризация.dbo.Сотрудники e ON e.КодСотрудника=w.КодСотрудника
WHERE e.SID=SUSER_SID() AND e.Примечания=N'DOCVIEW-TEST-v1' AND w.КодПапкиДокументов IS NULL
'@ + $fixtureTarget + ' ORDER BY w.Сообщение DESC,w.КодДокументаВРаботе DESC;')).Rows[0]
    if($null -eq $fixture -or $fixture.Rights -ne 7){throw 'INDEPENDENT_DOWNLOAD_GATE_MISMATCH'}
    $ip=(Sql 'DECLARE @IPs varchar(160); EXEC master.dbo.sp_GetIP @IPs OUTPUT; SELECT @IPs IPs;').Rows[0].IPs
    if([string]::IsNullOrWhiteSpace($ip)){throw 'ACTUAL_GETIP_EMPTY'}
    $sourceFixtureImage=if($format -eq 'PDF'){413}else{417}
    $sourceImage=(Sql "SELECT i.КодИзображенияДокумента ImageId,i.Страниц Pages FROM dbo.ИзображенияДокументов i JOIN dbo.Документы d ON d.КодДокумента=i.КодДокумента WHERE d.Описание LIKE N'DOCVIEW-TEST-v1:%' AND i.КодИзображенияДокумента=$sourceFixtureImage AND i.ТипИзображения=N'$format' AND i.Размер>100 AND i.Страниц>0;").Rows[0]
    if($null -eq $sourceImage){throw 'OWN_VALID_NATIVE_IMAGE_MISSING'}
    $extension=$format.ToLowerInvariant()
    $sourcePath=Join-Path 'C:\docView_migration\TestArchive\v1' (('{0:D4}\{1:D8}.{2}' -f [int][Math]::Floor($sourceImage.ImageId/10000),[int]$sourceImage.ImageId,$extension))
    $sourceFile=Get-Item -LiteralPath $sourcePath
    if($sourceFile.Length -lt 100){throw 'VALID_SYNTHETIC_SOURCE_MISSING'}
    $originalHash=(Get-FileHash -LiteralPath $sourcePath).Hash
    $fixturePath=Join-Path $ArtifactDirectory ('native-source.'+$extension);Copy-Item -LiteralPath $sourcePath -Destination $fixturePath
    $sourceHash=(Get-FileHash -LiteralPath $fixturePath).Hash
    $expectedPages=if($saveEntry -eq 'EditorSelected'){1}else{[int]$sourceImage.Pages}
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
    if($saveEntry -eq 'EditorSelected'){
        Wait {$null -ne (Find "Preview.Variant.Image.$sourceFixtureImage")} 'owned TIFF variant available'
        Driver select "Preview.Variant.Image.$sourceFixtureImage"
        Wait {(Find 'Preview.Edit').Current.IsEnabled} 'owned TIFF variant authority ready'
        Driver invoke 'Preview.Edit'
        Wait {(Find 'Editor.RotateRight') -and (Find 'Editor.RotateRight').Current.IsEnabled} 'original native editor ready'
        Driver invoke 'Editor.RotateRight';Wait {(Find 'Editor.Undo').Current.IsEnabled} 'original editor dirty'
        Driver invoke 'Editor.NativeSaveSelected'
    }else{Driver key 'Menu.Document' 'DOWN';Wait {$null -ne (Find 'Menu.Save')} 'native save menu ready';Driver invoke 'Menu.Save'}
    Wait {$null -ne (Find 'Save.Native.Archive.Window')} 'native archive discovered'
    $archiveWindow=(Find 'Save.Native.Archive.Window').Current.NativeWindowHandle
    Driver invoke 'Save.Native.Archive.Accept' '' $archiveWindow
    Wait {$null -ne (Find 'Save.New.Window')} 'native requisites window'
    $saveWindow=(Find 'Save.New.Window').Current.NativeWindowHandle
    Wait {(Find 'Save.New.NoNumber').Current.IsEnabled} 'native requisites ready'
    Driver toggle 'Save.New.NoNumber' '' $saveWindow
    $people=Find 'Save.New.Persons'
    $person=$people.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.AndCondition]::new([Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::ListItem),[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty,'Тестовая организация DocView')))
    if($null -eq $person){throw 'NO_NATIVE_FIXTURE_PERSON'}
    $person.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Driver invoke 'Save.New.Accept' '' $saveWindow
    Wait {($null -ne (Find 'Save.Warnings.Window')) -or ((Find 'Save.New.Back') -and -not (Find 'Save.New.Back').Current.IsOffscreen)} 'native requisite review' 60
    if($null -ne (Find 'Save.Warnings.Window')){
        $warning=(Find 'Save.Warnings.Window').Current.NativeWindowHandle
        Driver invoke 'Save.Warnings.Accept' '' $warning
    }
    Wait { (Find 'Save.New.Back') -and -not (Find 'Save.New.Back').Current.IsOffscreen } 'native requisite review accepted'
    $marker='DOCVIEW-TEST-v1: B native '+[guid]::NewGuid().ToString('N')
    Driver set-text 'Save.New.Description' $marker $saveWindow
    # No paper-original claim: the installed original procedure uses its existing storage-zero sentinel.
    $paperOriginal=Find 'Save.New.Original'
    if($paperOriginal.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -eq [Windows.Automation.ToggleState]::On){Driver toggle 'Save.New.Original' '' $saveWindow}
    # This positive save case does not send messages to another person. Preserve
    # the independent follow-up choice explicitly before dispatch.
    $messageChoice=Find 'Save.New.Message'
    $workChoice=Find 'Save.New.Work'
    if(-not $workChoice.Current.IsEnabled){throw 'WORK_CHOICE_NOT_CONNECTED'}
    if($workChoice.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -ne [Windows.Automation.ToggleState]::On){Driver toggle 'Save.New.Work' '' $saveWindow}
    $messageChoice=Find 'Save.New.Message'
    if($messageChoice.Current.IsEnabled -and $messageChoice.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -eq [Windows.Automation.ToggleState]::On){Driver toggle 'Save.New.Message' '' $saveWindow}
    $navigateChoice=Find 'Save.New.Navigate'
    if($navigateChoice.Current.IsEnabled -and $navigateChoice.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -eq [Windows.Automation.ToggleState]::On){Driver toggle 'Save.New.Navigate' '' $saveWindow}
    $openChoice=Find 'Save.New.Open'
    if(-not $openChoice.Current.IsEnabled){throw 'OPEN_CHOICE_NOT_CONNECTED'}
    if($openChoice.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -ne [Windows.Automation.ToggleState]::On){Driver toggle 'Save.New.Open' '' $saveWindow}

    if($saveEntry -eq 'New'){
    Driver invoke 'Save.New.PickSource' '' $saveWindow
    Wait {(Picker) -ne 0} 'owned native source picker'
    $picker=Picker
    $null=& "$tools\Invoke-DocViewUi.ps1" -Action set-text -ProcessId $process.Id -WindowHandle $picker -AutomationId '1148' -ControlType Edit -Text $fixturePath -TimeoutSeconds 8
    $null=& "$tools\Invoke-DocViewUi.ps1" -Action invoke -ProcessId $process.Id -WindowHandle $picker -AutomationId '1' -ControlType Button -TimeoutSeconds 8
    Wait {(Picker) -eq 0} 'source picker closed'
    }
    Wait {(Find 'Save.New.Accept').Current.IsEnabled} 'save source accepted'
    $previousStatus=(Find 'Save.New.Status').Current.Name
    Driver invoke 'Save.New.Accept' '' $saveWindow
    Wait {
        $send=Find 'Send.Window'
        if($send){Driver invoke 'Send.Close' '' $send.Current.NativeWindowHandle;return $false}
        $state=Find 'Save.New.Status'
        $null -eq (Find 'Save.New.Window') -or ((Find 'Save.New.Recover').Current.IsEnabled) -or ($state -and $state.Current.Name -ne $previousStatus -and (Find 'Save.New.Accept').Current.IsEnabled)
    } 'native save result' 90
    $state=Find 'Save.New.Status'
    if($state){ Save-CompletedDialogGuardJson (Join-Path $ArtifactDirectory 'native-save-state.json') ([pscustomobject]@{Status=$state.Current.Name;RecoverEnabled=(Find 'Save.New.Recover').Current.IsEnabled}) }
    $rows=Sql "SELECT КодДокумента DocumentId FROM dbo.Документы WHERE Описание=N'$marker';"
    Save-CompletedDialogGuardJson (Join-Path $ArtifactDirectory 'native-save-identities.json') @($rows.Rows | ForEach-Object {[pscustomobject]@{DocumentId=$_.DocumentId}})
    $persisted=$false
    if($rows.Rows.Count -eq 1){
        $saved=(Sql "SELECT d.КодИзображенияДокументаОсновного ImageId,i.ТипИзображения Format,i.Страниц Pages FROM dbo.Документы d JOIN dbo.ИзображенияДокументов i ON i.КодИзображенияДокумента=d.КодИзображенияДокументаОсновного WHERE d.КодДокумента=$($rows.Rows[0].DocumentId)").Rows[0]
        if($saved -and $saved.Format -eq $format -and $saved.Pages -eq $expectedPages){
            $canonical=Join-Path 'C:\docView_migration\TestArchive\v1' (('{0:D4}\{1:D8}.{2}' -f [int][Math]::Floor($saved.ImageId/10000),[int]$saved.ImageId,$extension))
            $persisted=(Test-Path -LiteralPath $canonical) -and $(if($saveEntry -eq 'New'){(Get-FileHash -LiteralPath $canonical).Hash -eq $sourceHash}else{(Get-FileHash -LiteralPath $canonical).Hash -ne $sourceHash})
        }
    }
    if(-not $persisted){throw 'NATIVE_NEW_DOCUMENT_NOT_CONFIRMED'}
    $savedDocument=[int]$rows.Rows[0].DocumentId
    Wait {$null -ne (Find 'Document.Window') -and (Find 'Document.Window').Current.Name -eq "Документ $savedDocument"} 'native saved document window reopened'
    if($saveEntry -eq 'EditorSelected'){
        if(-not (Find 'Editor.Undo').Current.IsEnabled){throw 'SAVE_RESET_ORIGINAL_DIRTY_DRAFT'}
        Driver invoke 'Editor.Undo' '' $script:handle
        Driver invoke 'Editor.ReturnToPreview' '' $script:handle
        Wait {$null -eq (Find 'Editor.RotateRight')} 'original editor closed after explicit undo'
        Add-Type -AssemblyName PresentationCore
        function TiffFacts([string]$Path){
            $tiffInputStream=[IO.FileStream]::new($Path,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
            try {
                $decoder=[Windows.Media.Imaging.TiffBitmapDecoder]::new($tiffInputStream,[Windows.Media.Imaging.BitmapCreateOptions]::PreservePixelFormat,[Windows.Media.Imaging.BitmapCacheOption]::OnLoad)
                return [pscustomobject]@{Pages=$decoder.Frames.Count;Width=$decoder.Frames[0].PixelWidth;Height=$decoder.Frames[0].PixelHeight}
            } finally {$tiffInputStream.Dispose()}
        }
        $before=TiffFacts $fixturePath;$after=TiffFacts $canonical
        if($after.Pages -ne 1 -or $after.Width -ne $before.Height -or $after.Height -ne $before.Width){throw 'CAPTURED_SELECTED_ROTATION_NOT_PERSISTED'}
        Save-CompletedDialogGuardJson (Join-Path $ArtifactDirectory 'native-editor-physical.json') ([pscustomobject]@{Pages=$after.Pages;Width=$after.Width;Height=$after.Height;SourceWidth=$before.Width;SourceHeight=$before.Height;DirtyPreserved=$true;RemainderReplacementAttempted=$false})
    }
    $documentWindow=Find 'Document.Window'
    $childCondition=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,'Preview.Edit')
    Wait {$edit=$documentWindow.FindFirst([Windows.Automation.TreeScope]::Descendants,$childCondition);$edit -and $edit.Current.IsEnabled} 'reopened native image authority ready'
    Observe
    Wait {
        $edit=$documentWindow.FindFirst([Windows.Automation.TreeScope]::Descendants,$childCondition)
        if(-not $edit -or -not $edit.Current.IsEnabled){return $false}
        # Native metadata/overlay publications can revoke this read-only command
        # between IsEnabled and Invoke. Retry only UIA's explicit pre-invoke denial;
        # no Save/RPC/dispatch or successful invocation is repeated.
        try {$edit.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke();return $true}
        catch [Windows.Automation.ElementNotEnabledException] {return $false}
    } 'open exact newly saved native image editor when enabled'
    Wait {(Find 'Editor.RotateRight') -and (Find 'Editor.RotateRight').Current.IsEnabled} 'actual newly saved native image inspected'
    $editorWindow=Find 'Editor.Window'
    if($editorWindow){Driver close '' '' ([long]$editorWindow.Current.NativeWindowHandle)}
    else{Driver invoke 'Editor.ReturnToPreview' '' ([long]$documentWindow.Current.NativeWindowHandle)}
    Wait {$null -eq (Find 'Editor.RotateRight')} 'new document editor closed without changes'
    $work=(Sql "SELECT COUNT(*) N FROM vwДокументыВРаботеСообщения w JOIN Инвентаризация.dbo.Сотрудники e ON e.КодСотрудника=w.КодСотрудника WHERE e.SID=SUSER_SID() AND w.КодДокумента=$savedDocument AND w.КодПапкиДокументов IS NULL;").Rows[0].N
    if($work -ne 1){throw 'ORIGINAL_WORK_HANDOFF_NOT_CONFIRMED'}
    if($null -ne (Find 'Save.New.Window')){Driver close '' '' $saveWindow;Wait {$null -eq (Find 'Save.New.Window')} 'native save owned close'}
    Driver close
    if(-not $process.WaitForExit(15000) -or $process.ExitCode -ne 0){throw 'NATIVE_APP_DRAIN_FAILED'}
    Observe
    if((Get-FileHash -LiteralPath $fixturePath).Hash -ne $sourceHash){throw 'SOURCE_MODIFIED'}
    if((Get-FileHash -LiteralPath $sourcePath).Hash -ne $originalHash){throw 'ORIGINAL_ARCHIVE_SOURCE_MODIFIED'}
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Scenario='B native new document Save and reopen';Entry=$saveEntry;Format=$format;DocumentId=$savedDocument;ImageId=[int]$saved.ImageId;Pages=[int]$saved.Pages;Success=$true;NativeSaveAttempted=$true;MatchingDocuments=$rows.Rows.Count;NativePersistenceConfirmed=$persisted;SourceUnchanged=$true;OriginalUnchanged=$true;OriginalWorkAdded=$true;NativeReopened=$true;NativeEditorInspected=$true;MessageChoiceOff=$true;AppExited=$true;CompletedAccepted=$true;OrdinaryOperatorAccepted=$false;DirtyPreserved=($saveEntry -eq 'EditorSelected');RemainderReplacementAttempted=$false})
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
