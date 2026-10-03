<#
.SYNOPSIS
Supervised B11 requisites, rights, confirmations, full-revision conflict and image signing on the local synthetic SQL stand.
.DESCRIPTION
The parent validates stand ownership and retains original metadata/audit of both relation endpoints. It initializes persistent synthetic
persons 1/2 idempotently, then restores metadata and all owned signature rows in its finally even if the supervisor kills a stuck
worker. No DDL, production connection, invented web forms or disabled triggers. Every UI action has a finite deadline.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-properties-ui-'+[guid]::NewGuid().ToString('N'))),[switch]$ScenarioWorker)
$ErrorActionPreference='Stop'
function OpenStand {
    $connection=[Data.SqlClient.SqlConnection]::new('Server=localhost;Database=Документы;Integrated Security=true;Connect Timeout=5;ConnectRetryCount=0;Application Name=DocView.B11Gui')
    $connection.Open();return $connection
}
function Query($Connection,[string]$Sql,$Parameters=@{}) {
    $command=$Connection.CreateCommand();$command.CommandTimeout=10;$command.CommandText=$Sql
    try{foreach($key in $Parameters.Keys){$null=$command.Parameters.AddWithValue($key,$Parameters[$key])};$table=[Data.DataTable]::new();$reader=$command.ExecuteReader();try{$table.Load($reader)}finally{$reader.Dispose()};return ,$table}finally{$command.Dispose()}
}
if(-not $ScenarioWorker){
    $connection=$null;$before=$null;$cards=$null;$seeded=$false;$scenarioError=$null;$cleanupError=$null
    try{
        if((Test-Path -LiteralPath $ArtifactDirectory) -and @(Get-ChildItem -LiteralPath $ArtifactDirectory -Force).Count -gt 0){throw 'Use an empty artifact directory'}
        $connection=OpenStand
        $guard=Query $connection @'
SELECT CASE WHEN CONVERT(nvarchar(128),SERVERPROPERTY('MachineName'))=@Machine
AND CONVERT(nvarchar(128),SERVERPROPERTY('Edition')) LIKE '%Developer%'
AND (SELECT COUNT(*) FROM dbo.Документы)=140
AND NOT EXISTS(SELECT 1 FROM dbo.Документы WHERE Описание NOT LIKE N'DOCVIEW-TEST-v1:%')
AND EXISTS(SELECT 1 FROM Инвентаризация.dbo.Сотрудники WHERE КодСотрудника=1 AND SID=SUSER_SID() AND Login='docview.test.operator' AND Примечания='DOCVIEW-TEST-v1')
THEN 1 ELSE 0 END AS Allowed
'@ @{Machine=$env:COMPUTERNAME}
        if([int]$guard.Rows[0].Allowed -ne 1){throw 'Expected only the owned local synthetic Developer Edition stand'}
        $baseline=Query $connection @'
SELECT d.Описание,d.Изменил,d.Изменено,d.Сохранил,d.Сохранено,d.КодИзображенияДокументаОсновного AS ImageId,w.КодДокументаВРаботе AS WorkId
FROM dbo.Документы d JOIN dbo.ДокументыВРаботе w ON w.КодДокумента=d.КодДокумента AND w.КодСотрудника=1 AND w.КодПапкиДокументов IS NULL
WHERE d.КодДокумента=125 AND d.НомерДокумента='DV-TEST-125'
AND NOT EXISTS(SELECT 1 FROM dbo.ЛицаДокументов WHERE КодДокумента=125 AND (КодЛица NOT IN(1,2) OR Положение<>0))
AND NOT EXISTS(SELECT 1 FROM dbo.ПодписиДокументов WHERE КодДокумента=125)
'@
        if($baseline.Rows.Count -ne 1){throw 'Expected owned synthetic document 125 without signatures or unexpected people'}
        $before=$baseline.Rows[0]
        $cards=Query $connection @'
SELECT КодДокумента AS Id,КодТипаДокумента AS TypeId,НазваниеДокумента AS Name,НомерДокумента AS Number,ДатаДокумента AS Date,
Защищен AS Protected,Описание AS Description,Изменил AS Editor,Изменено AS Edited,Сохранил AS Creator,Сохранено AS Saved
FROM dbo.Документы WHERE КодДокумента IN(125,126) AND НомерДокумента='DV-TEST-'+CONVERT(varchar(8),КодДокумента);
'@
        $edges=Query $connection @'
SELECT COUNT(*) AS Count FROM dbo.СвязиДокументов WHERE
(КодДокументаОснования=125 AND КодДокументаВытекающего=126) OR (КодДокументаОснования=126 AND КодДокументаВытекающего=125);
'@
        if($cards.Rows.Count -ne 2 -or [int]$edges.Rows[0].Count -ne 0){throw 'Expected two owned relation endpoints with no existing pair'}
        # The supervisor requires an empty scenario directory; retain recovery state in an adjacent owned TEMP file.
        $cards | Export-Clixml -LiteralPath ($ArtifactDirectory+'-stand-baseline.xml')
        $seeded=$true
        $null=Query $connection 'INSERT dbo.ЛицаДокументов(КодДокумента,КодЛица) SELECT 125,Id FROM(SELECT 1 AS Id UNION ALL SELECT 2) fixture WHERE NOT EXISTS(SELECT 1 FROM dbo.ЛицаДокументов existing WHERE existing.КодДокумента=125 AND existing.КодЛица=fixture.Id);'
        # Close before launching the worker; never retain locks across independent GUI connections.
        $connection.Dispose();$connection=$null
        & "$PSScriptRoot\Invoke-DocViewUiScenario.ps1" -ScriptPath $PSCommandPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds 360 -StepTimeoutSeconds 50
    }catch{$scenarioError=$_}finally{
        if($connection){$connection.Dispose()}
        if($seeded){
            $cleanup=$null
            try{
                $cleanup=OpenStand
                $restore=@{ImageId=[int]$before.ImageId}
                $updates=[Text.StringBuilder]::new()
                for($index=0;$index -lt $cards.Rows.Count;$index++){
                    foreach($column in @('Id','TypeId','Name','Number','Date','Protected','Description','Editor','Edited','Creator','Saved')){$restore[$column+$index]=$cards.Rows[$index][$column]}
                    $null=$updates.AppendLine(('UPDATE dbo.Документы SET КодТипаДокумента=@TypeId{0},НазваниеДокумента=@Name{0},НомерДокумента=@Number{0},ДатаДокумента=@Date{0},Защищен=@Protected{0},Описание=@Description{0},Изменил=@Editor{0},Изменено=@Edited{0},Сохранил=@Creator{0},Сохранено=@Saved{0} WHERE КодДокумента=@Id{0};' -f $index))
                }
                $cleanupSql=@'
SET XACT_ABORT ON; BEGIN TRANSACTION;
IF EXISTS(SELECT 1 FROM dbo.ПодписиДокументов WHERE КодДокумента=125 AND (КодСотрудника<>1 OR КодСотрудникаЗА<>1 OR КодИзображенияДокумента IS NULL OR КодИзображенияДокумента<>@ImageId OR ТипПодписи NOT IN(0,2)))
 OR EXISTS(SELECT 1 FROM dbo.ЛицаДокументов WHERE КодДокумента=125 AND (КодЛица NOT IN(1,2) OR Положение<>0))
 OR EXISTS(SELECT 1 FROM dbo.СвязиДокументов WHERE ((КодДокументаОснования=125 AND КодДокументаВытекающего=126) OR (КодДокументаОснования=126 AND КодДокументаВытекающего=125)) AND (КодПоляДокумента IS NOT NULL OR Изменил<>1))
 BEGIN ROLLBACK; RAISERROR('Unexpected non-fixture rows: cleanup refused',16,1); RETURN; END;
DELETE dbo.ПодписиДокументов WHERE КодДокумента=125;
DELETE dbo.vwСвязиДокументовПорядок WHERE КодСвязиДокументов IN(SELECT КодСвязиДокументов FROM dbo.СвязиДокументов WHERE (КодДокументаОснования=125 AND КодДокументаВытекающего=126) OR (КодДокументаОснования=126 AND КодДокументаВытекающего=125));
'@
                $cleanupSql+=$updates.ToString()+@'
COMMIT;
SELECT COUNT(*) AS Remaining FROM dbo.ПодписиДокументов WHERE КодДокумента=125;
'@
                $null=Query $cleanup $cleanupSql $restore
                if(Test-Path -LiteralPath $ArtifactDirectory){[IO.File]::WriteAllText((Join-Path $ArtifactDirectory 'stand-cleanup.json'),'{"Restored":true,"DocumentIds":[125,126]}',[Text.UTF8Encoding]::new($false))}
            }catch{$cleanupError=$_;Write-Warning ('Stand cleanup failed; recovery baseline: '+$ArtifactDirectory+'-stand-baseline.xml')}finally{if($cleanup){$cleanup.Dispose()}}
        }
    }
    # Cleanup failure must never replace the original scenario failure.
    if($scenarioError){throw $scenarioError};if($cleanupError){throw $cleanupError}
    return
}
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
. "$PSScriptRoot\Write-DocViewUiScenarioState.ps1"
$script:version=0;$script:handle=0;$process=$null;$checks=[Collections.Generic.List[string]]::new();$connection=$null
function Step([string]$Action){$script:version++;Write-Host "GUI B11: $Action";Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'state.json') ([pscustomobject]@{Version=$script:version;LastAction=$Action;ExpectedState=$Action;WindowHandle=$script:handle})}
function Find($Scope,[string]$Id){if($null -eq $Scope){return $null};$Scope.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))}
function Wait([scriptblock]$Condition,[string]$Expected,[int]$Seconds=30){Step $Expected;$watch=[Diagnostics.Stopwatch]::StartNew();do{if(& $Condition){return};if($process -and $process.HasExited){throw 'Application exited unexpectedly'};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt $Seconds);throw $Expected}
function Act([string]$Action,[string]$Id,[long]$Window=$script:mainHandle){Step "$Action $Id";$script:handle=$Window;$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $Window -AutomationId $Id -TimeoutSeconds 8}
function Text([string]$Id,[string]$Value,[long]$Window){Step "set-text $Id";$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action set-text -ProcessId $process.Id -WindowHandle $Window -AutomationId $Id -Text $Value -TimeoutSeconds 8}
function Snapshot([string]$Name,[long]$Window){Step "checkpoint $Name";$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $Window -OutputPath (Join-Path $ArtifactDirectory ($Name+'.png')) -TimeoutSeconds 5}
function Value($Scope,[string]$Id){(Find $Scope $Id).GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value}
function Dialog([string]$Id){Wait {$script:dialog=Find $root $Id;$null -ne $dialog} "owned dialog $Id";$script:dialogHandle=[long]$dialog.Current.NativeWindowHandle;$script:handle=$dialogHandle}
function Ready {Wait {(Find $root 'Archive.Refresh').Current.IsEnabled} 'workspace command queue idle';$script:handle=$mainHandle}
function OpenProperties {
    Ready;Act 'select' $documentRow
    Step 'document context properties';$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action key -ProcessId $process.Id -WindowHandle $mainHandle -AutomationId 'Archive.Documents' -Key 'SHIFT+F10' -TimeoutSeconds 8
    Wait {$null -ne (Find $root 'Document.Properties')} 'properties context command available'
    (Find $root 'Document.Properties').GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    Dialog 'Properties.Window';Wait {(Find $dialog 'Properties.Edit').Current.IsEnabled} 'authorized property baseline loaded'
}
function CloseProperties {Act 'invoke' 'Properties.Close' $dialogHandle;Wait {$null -eq (Find $root 'Properties.Window')} 'property owner actually closed';Ready}
function AcceptSimilarIfPresent {
    $candidate=Find $root 'Properties.Similar.Window'
    if($candidate){Act 'invoke' 'Properties.Similar.KeepOwn' ([long]$candidate.Current.NativeWindowHandle)}
}
try{
    Step 'read only owned fixture work identity';$connection=OpenStand
    $fixture=Query $connection 'SELECT КодДокументаВРаботе AS WorkId FROM dbo.ДокументыВРаботе WHERE КодДокумента=125 AND КодСотрудника=1 AND КодПапкиДокументов IS NULL'
    $documentRow='Document.{0}' -f ([int]$fixture.Rows[0]['WorkId'])
    Step ('fixture row identity '+$documentRow)
    $exe=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
    $info=[Diagnostics.ProcessStartInfo]::new($exe);$info.UseShellExecute=$false
    $info.EnvironmentVariables['DOCVIEW_SQL_AUTH']='Windows';$info.EnvironmentVariables['DOCVIEW_SQL_SERVER']='localhost';$info.EnvironmentVariables['DOCVIEW_ENVIRONMENT']='Development';$info.EnvironmentVariables['DOCVIEW_LOG_DIRECTORY']=Join-Path $ArtifactDirectory 'logs'
    $info.EnvironmentVariables.Remove('DOCVIEW_WEB_FORM_FALLBACK');$info.EnvironmentVariables.Remove('DOCVIEW_WEB_ALLOWED_ORIGINS')
    $process=[Diagnostics.Process]::Start($info);$null=$process.Handle
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-process.json') ([pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks})
    Wait {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'owned SQL-backed main window' 60
    $script:mainHandle=[long]$process.MainWindowHandle;$script:handle=$mainHandle;$root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$mainHandle)
    Wait {$null -ne (Find $root $documentRow) -and (Find $root 'Archive.Refresh').Current.IsEnabled} 'synthetic work row visible' 60
    Act 'select' $documentRow;Wait {(Find $root 'Preview.Status').Current.Name -match '^Страница 1 из 3'} 'actual PDF content ready'
    Snapshot 'main-b11' $mainHandle
    OpenProperties;$originalDescription=Value $dialog 'Properties.Description';Snapshot 'properties-view' $dialogHandle
    Act 'invoke' 'Properties.Rights.Open' $dialogHandle;Dialog 'Properties.Rights.Window';Snapshot 'document-rights' $dialogHandle
    Act 'invoke' 'Properties.Rights.Close' $dialogHandle;Dialog 'Properties.Window';Wait {(Find $dialog 'Properties.Edit').Current.IsEnabled} 'rights owner drained and property editing available'
    Act 'invoke' 'Properties.Edit' $dialogHandle;Wait {(Find $dialog 'Properties.Description').Current.IsEnabled} 'detached editor enabled'
    Text 'Properties.Description' 'DOCVIEW-TEST-v1:B11 GUI cancelled' $dialogHandle;Snapshot 'properties-edit' $dialogHandle;CloseProperties
    OpenProperties;if((Value $dialog 'Properties.Description') -ne $originalDescription){throw 'Cancel wrote detached draft'};$checks.Add('view-edit-cancel-preserves-db')
    Act 'invoke' 'Properties.Edit' $dialogHandle;Text 'Properties.Number' '' $dialogHandle;Act 'invoke' 'Properties.Save' $dialogHandle
    Wait {AcceptSimilarIfPresent;$null -ne (Find $root 'Properties.Confirm.Window')} 'explicit missing-number warning';Dialog 'Properties.Confirm.Window';Snapshot 'number-warning' $dialogHandle
    Act 'invoke' 'Properties.Confirm.Cancel' $dialogHandle;Dialog 'Properties.Window';Wait {(Find $dialog 'Properties.Save').Current.IsEnabled} 'cancelled warning returns to draft';CloseProperties;$checks.Add('missing-number-warning-cancel-no-write')
    OpenProperties;Act 'invoke' 'Properties.Edit' $dialogHandle;Text 'Properties.Description' 'DOCVIEW-TEST-v1:B11 GUI saved' $dialogHandle;Act 'invoke' 'Properties.Save' $dialogHandle
    Wait {AcceptSimilarIfPresent;$null -eq (Find $root 'Properties.Window')} 'successful save closes source property dialog';Ready;Snapshot 'properties-saved' $mainHandle
    $saved=Query $connection 'SELECT Описание FROM dbo.Документы WHERE КодДокумента=125';if($saved.Rows[0].Описание -ne 'DOCVIEW-TEST-v1:B11 GUI saved'){throw 'Save had no actual database result'};$checks.Add('review-save-canonical-db-receipt')
    OpenProperties;Act 'invoke' 'Properties.Edit' $dialogHandle;Text 'Properties.Description' 'DOCVIEW-TEST-v1:B11 GUI draft' $dialogHandle
    Step 'inject same-timestamp synthetic concurrent edit';$null=Query $connection "UPDATE dbo.Документы SET Описание=N'DOCVIEW-TEST-v1:B11 GUI concurrent' WHERE КодДокумента=125"
    Act 'invoke' 'Properties.Save' $dialogHandle;Wait {AcceptSimilarIfPresent;(Find $dialog 'Properties.Status').Current.Name -match 'изменён другим'} 'full revision conflict retains draft'
    if((Value $dialog 'Properties.Description') -ne 'DOCVIEW-TEST-v1:B11 GUI draft'){throw 'Conflict discarded input'};Snapshot 'properties-conflict' $dialogHandle
    Act 'invoke' 'Properties.Reload' $dialogHandle;Wait {(Value $dialog 'Properties.Description') -eq 'DOCVIEW-TEST-v1:B11 GUI concurrent'} 'explicit reconcile installs actual DB values';CloseProperties;$checks.Add('same-timestamp-conflict-explicit-reload')
    Ready;Act 'select' $documentRow;Wait {(Find $root 'Preview.Status').Current.Name -match '^Страница 1 из 3' -and (Find $root $documentRow).GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected} 'reselect exact PDF document after workspace refresh'
    Step 'expand lazy signatures';$expander=Find $root 'Signatures.Panel';$expander.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    Wait {(Find $root 'Signatures.Add.Annul').Current.IsEnabled} 'actual image signing capabilities loaded';Snapshot 'signature-panel' $mainHandle
    if((Find $root 'Signatures.Add.Final').Current.IsEnabled){throw 'Image incorrectly allows final form signature'}
    Act 'invoke' 'Signatures.Add.Annul';Dialog 'Signatures.Choose.Window';Snapshot 'annul-chooser' $dialogHandle
    $send=Find $dialog 'Signatures.Choose.Message';$toggle=$send.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern);if($toggle.Current.ToggleState -eq [Windows.Automation.ToggleState]::On){$toggle.Toggle()}
    Act 'invoke' 'Signatures.Choose.1.Sign' $dialogHandle
    Wait {$result=Query $connection 'SELECT COUNT(*) AS Count FROM dbo.ПодписиДокументов WHERE КодДокумента=125 AND ТипПодписи=2';[int]$result.Rows[0].Count -eq 1 -and $null -eq (Find $root 'Signatures.Choose.Window')} 'annul signature committed without implicit message'
    $signed=Query $connection 'SELECT КодПодписиДокумента AS Id FROM dbo.ПодписиДокументов WHERE КодДокумента=125 AND КодСотрудника=1 AND КодСотрудникаЗА=1 AND ТипПодписи=2'
    if($signed.Rows.Count -ne 1){throw 'Expected one actual annul signature'};$signatureRow='Signatures.Row.{0}' -f ([int]$signed.Rows[0]['Id'])
    OpenProperties;Act 'invoke' 'Properties.Edit' $dialogHandle;Wait {(Find $dialog 'Properties.Description').Current.IsEnabled} 'signed card allows description editing'
    foreach($locked in @('Properties.Type.Choose','Properties.Name','Properties.Number','Properties.Date')){if((Find $dialog $locked).Current.IsEnabled){throw ('Signed requisite incorrectly editable: '+$locked)}}
    Snapshot 'signed-requisites-locked' $dialogHandle;CloseProperties;$checks.Add('actual-signature-locks-requisites-preserves-description')
    Wait {$null -ne (Find $root $signatureRow)} 'actual signature row realized';Act 'select' $signatureRow;Wait {(Find $root 'Signatures.Remove').Current.IsEnabled} 'own exact signature removal available'
    Snapshot 'annulled-image' $mainHandle;Act 'invoke' 'Signatures.Remove';Wait {$result=Query $connection 'SELECT COUNT(*) AS Count FROM dbo.ПодписиДокументов WHERE КодДокумента=125';[int]$result.Rows[0].Count -eq 0} 'own signature removed'
    $remaining=Query $connection 'SELECT COUNT(*) AS Count FROM dbo.ПодписиДокументов WHERE КодДокумента=125';if([int]$remaining.Rows[0].Count -ne 0){throw 'Signature deletion did not persist'};$checks.Add('image-annul-choose-actual-id-own-remove')
    Ready;Act 'select' $documentRow
    Step 'source links menu';(Find $root 'Menu.Link').GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    Wait {$null -ne (Find $root 'Menu.LinkDocument')} 'expanded source link command visible'
    # WPF exposes this menu through a separate popup; the HWND-scoped helper excludes that child window.
    # The supervised worker invokes the already captured owned menu element without broadening driver selectors.
    Step 'invoke active menu link command';(Find $root 'Menu.LinkDocument').GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke();Dialog 'Found.Window'
    Wait {(Find $dialog 'Found.Search').Current.IsEnabled} 'read-only source search ready'
    Step 'enable exact document code criterion';(Find $dialog 'Found.Option.КодДокумента').GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle()
    Dialog 'Found.DocumentIds.Window';Text 'Found.DocumentIds.Input' '126' $dialogHandle;Act 'invoke' 'Found.DocumentIds.Add' $dialogHandle;Act 'invoke' 'Found.DocumentIds.OK' $dialogHandle
    Dialog 'Found.Window';Wait {(Find $dialog 'Found.Search').Current.IsEnabled} 'accepted document code query ready';Snapshot 'link-search-query' $dialogHandle;Act 'invoke' 'Found.Search' $dialogHandle
    Dialog 'Found.DocumentPicker.Window';Wait {$null -ne (Find $dialog 'Found.DocumentPicker.Document.126')} 'authorized target card 126 realized'
    Act 'select' 'Found.DocumentPicker.Document.126' $dialogHandle;Wait {(Find $dialog 'Found.DocumentPicker.OK').Current.IsEnabled} 'selected actual target ready';Snapshot 'link-document-picker' $dialogHandle;Act 'invoke' 'Found.DocumentPicker.OK' $dialogHandle
    Dialog 'Links.Role.Window';Snapshot 'link-source-role' $dialogHandle
    $direction=if((Find $dialog 'Links.Role.Results').Current.IsEnabled){'Results'}else{'Bases'}
    Act 'invoke' ('Links.Role.'+$direction) $dialogHandle;Dialog 'Found.Decision.Window';Snapshot 'link-final-review' $dialogHandle;Act 'invoke' 'Found.Decision.Yes' $dialogHandle
    Dialog 'Links.Window';Wait {(Find $dialog 'Links.Create').Current.IsEnabled} 'committed link popup refreshed'
    $links=Query $connection 'SELECT КодСвязиДокументов AS Id FROM dbo.СвязиДокументов WHERE КодДокументаОснования IN(125,126) AND КодДокументаВытекающего IN(125,126) AND КодПоляДокумента IS NULL'
    if($links.Rows.Count -ne 1){throw 'Expected one actual committed general relation'}
    $leaf='Links.Node.{0}.Document.{1}' -f $direction,([int]$links.Rows[0]['Id'])
    Step 'expand actual relation direction';(Find $dialog ('Links.Node.'+$direction+'.Root.0')).GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    Wait {$null -ne (Find $dialog $leaf)} 'actual relation leaf realized';Act 'select' $leaf $dialogHandle;Snapshot 'link-committed-popup' $dialogHandle
    Step 'exact relation context delete';$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action key -ProcessId $process.Id -WindowHandle $dialogHandle -AutomationId $leaf -Key 'SHIFT+F10' -TimeoutSeconds 8
    Wait {$null -ne (Find $root 'Links.Delete')} 'selected relation delete command available';(Find $root 'Links.Delete').GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    Dialog 'Found.Decision.Window';Act 'invoke' 'Found.Decision.Yes' $dialogHandle;Dialog 'Links.Window';Wait {(Find $dialog 'Links.Create').Current.IsEnabled} 'link deletion completed'
    $links=Query $connection 'SELECT COUNT(*) AS Count FROM dbo.СвязиДокументов WHERE КодДокументаОснования IN(125,126) AND КодДокументаВытекающего IN(125,126)'
    if([int]$links.Rows[0].Count -ne 0){throw 'Exact link deletion did not persist'};$checks.Add('read-only-picker-role-review-actual-link-delete')
    Act 'close' '' $dialogHandle;Wait {$null -eq (Find $root 'Links.Window')} 'link popup owner actually closed';Ready
    Act 'select' $documentRow
    Step 'source add electronic form menu';(Find $root 'Menu.Document').GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    Wait {$null -ne (Find $root 'Menu.AddForm')} 'active source add-form command visible';(Find $root 'Menu.AddForm').GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    Dialog 'EForm.Workflow.Window';Wait {(Find $dialog 'EForm.Status').Current.Name -match 'не настроен или не разрешён'} 'deferred production editor URL reported explicitly'
    Snapshot 'electronic-form-deferred-gate' $dialogHandle;Act 'invoke' 'EForm.Close' $dialogHandle
    Wait {$null -eq (Find $root 'EForm.Workflow.Window')} 'form owner and browser tasks actually closed';Ready
    $data=Query $connection 'SELECT COUNT(*) AS Count FROM dbo.ДокументыДанные WHERE КодДокумента=125';if([int]$data.Rows[0].Count -ne 0){throw 'Deferred editor invented persisted form data'};$checks.Add('deferred-editor-gate-no-fake-save-owned-close')
    Snapshot 'b11-complete' $mainHandle;Act 'close' '';Step 'actual process exit after owned task drain';if(-not $process.WaitForExit(20000)){throw 'Application failed to exit'};if($process.ExitCode -ne 0){throw 'Nonzero application exit'}
    $process.Dispose();$process=$null
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$true;Checks=$checks;MetadataSimulated=$false;FixtureData=$true;ProductionParity=$false;VisualPercentageMeasured=$false})
}catch{
    $originalFailure=$_
    if($process -and -not $process.HasExited -and $script:handle){
        try{$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $script:handle -OutputPath (Join-Path $ArtifactDirectory 'worker-failure.png') -TimeoutSeconds 3}catch{}
        try{$inspection=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action inspect -ProcessId $process.Id -WindowHandle $script:handle -TimeoutSeconds 3;Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'worker-failure-ui.json') $inspection}catch{}
    }
    throw $originalFailure
}finally{
    if($connection){$connection.Dispose()}
    if($process){try{if(-not $process.HasExited){try{$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action close -ProcessId $process.Id -WindowHandle $mainHandle -TimeoutSeconds 3}catch{};if(-not $process.WaitForExit(5000)){& taskkill.exe /PID $process.Id /T /F | Out-Null;$null=$process.WaitForExit(5000)}}}finally{$process.Dispose()}}
}
