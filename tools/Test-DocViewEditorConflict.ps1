<#
.SYNOPSIS
Finite B12 real SQL revision-conflict, frozen dirty draft and Cancel/Discard GUI scenario.
.DESCRIPTION
Uses only synthetic PDF 125 on the guarded localhost Developer Edition stand.
The parent restores only its captured description after the worker exits or times out;
original metadata audit triggers remain enabled, so audit timestamps may legitimately advance.
No content file, permissions, production object, trigger or schema is changed.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-editor-conflict-ui-'+[guid]::NewGuid().ToString('N'))),[switch]$ScenarioWorker)
$ErrorActionPreference='Stop'
function OpenStand {
    $connection=[Data.SqlClient.SqlConnection]::new('Server=localhost;Database=Документы;Integrated Security=true;Connect Timeout=5;ConnectRetryCount=0;Application Name=DocView.B12ConflictGui')
    $connection.Open();return $connection
}
function Query($Connection,[string]$Sql,$Parameters=@{}) {
    $command=$Connection.CreateCommand();$command.CommandTimeout=10;$command.CommandText=$Sql
    try {
        foreach($key in $Parameters.Keys){$null=$command.Parameters.AddWithValue($key,$Parameters[$key])}
        $table=[Data.DataTable]::new();$reader=$command.ExecuteReader()
        try{$table.Load($reader)}finally{$reader.Dispose()};return ,$table
    } finally {$command.Dispose()}
}
function StandFixture($Connection) {
    $guard=Query $Connection @'
SELECT CASE WHEN CONVERT(nvarchar(128),SERVERPROPERTY('MachineName'))=@Machine
AND CONVERT(nvarchar(128),SERVERPROPERTY('Edition')) LIKE '%Developer%'
AND (SELECT COUNT(*) FROM dbo.Документы)=140
AND NOT EXISTS(SELECT 1 FROM dbo.Документы WHERE Описание NOT LIKE N'DOCVIEW-TEST-v1:%')
AND EXISTS(SELECT 1 FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID() AND Login IN('docview.test.operator','docview.test.admin') AND Примечания='DOCVIEW-TEST-v1')
THEN 1 ELSE 0 END AS Allowed;
'@ @{Machine=$env:COMPUTERNAME}
    if([int]$guard.Rows[0].Allowed -ne 1){throw 'Expected owned localhost synthetic Developer Edition stand'}
    $rows=Query $Connection @'
SELECT i.КодИзображенияДокумента AS ImageId,w.КодДокументаВРаботе AS WorkId,i.Размер AS Bytes,d.Описание AS Description
FROM dbo.Документы d JOIN dbo.ДокументыВРаботе w ON w.КодДокумента=d.КодДокумента AND w.КодСотрудника=(SELECT КодСотрудника FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID()) AND w.КодПапкиДокументов IS NULL
JOIN dbo.ИзображенияДокументов i ON i.КодИзображенияДокумента=d.КодИзображенияДокументаОсновного
JOIN dbo.АрхивыИзображений_ИзображенияДокументов copies ON copies.КодИзображенияДокумента=i.КодИзображенияДокумента
JOIN dbo.АрхивыИзображений a ON a.КодАрхиваИзображений=copies.КодАрхиваИзображений
WHERE d.КодДокумента=125 AND d.НомерДокумента='DV-TEST-125' AND i.ТипИзображения='PDF' AND i.Страниц=3
AND a.АрхивИзображений='DOCVIEW-TEST-v1' AND a.ЛокальныйПуть IN(N'C:\docView_migration\TestArchive\v1',N'C:\docView_migration\TestArchive\v1\')
AND NOT EXISTS(SELECT 1 FROM dbo.ПодписиДокументов WHERE КодДокумента=125);
'@
    if($rows.Rows.Count -ne 1){throw 'Expected unsigned exact synthetic PDF/archive/work identity'}
    return $rows.Rows[0]
}
if(-not $ScenarioWorker){
    $connection=$null;$armed=$false;$failure=$null;$cleanupFailure=$null
    try {
        if((Test-Path -LiteralPath $ArtifactDirectory) -and @(Get-ChildItem -LiteralPath $ArtifactDirectory -Force).Count -gt 0){throw 'Use an empty artifact directory'}
        $connection=OpenStand;$fixture=StandFixture $connection;$image=[int]$fixture.ImageId
        $description=[string]$fixture.Description;$changed=$description+' B12-CONFLICT-'+[guid]::NewGuid().ToString('N')
        if($changed.Length -gt 500){throw 'Fixture description cannot fit an isolated conflict marker'}
        $source=Join-Path 'C:\docView_migration\TestArchive\v1' (('{0:D4}\{1:D8}.pdf' -f [int][Math]::Floor($image/10000),$image))
        if((Get-Item -LiteralPath $source).Length -ne [long]$fixture.Bytes){throw 'Synthetic source length mismatch'}
        $hash=(Get-FileHash -Algorithm SHA256 -LiteralPath $source).Hash
        [pscustomobject]@{ImageId=$image;Original=$description;Changed=$changed;Hash=$hash}|Export-Clixml -LiteralPath ($ArtifactDirectory+'-stand-baseline.xml')
        $armed=$true;$connection.Dispose();$connection=$null
        & "$PSScriptRoot\Invoke-DocViewUiScenario.ps1" -ScriptPath $PSCommandPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds 180 -StepTimeoutSeconds 45
    } catch {$failure=$_} finally {
        if($connection){$connection.Dispose()}
        if($armed){
            $cleanup=$null
            try {
                $cleanup=OpenStand;$current=StandFixture $cleanup
                if([int]$current.ImageId -ne $image -or [string]$current.Description -notin @($description,$changed)){throw 'Foreign image/description change; cleanup refused'}
                $result=Query $cleanup @'
SET XACT_ABORT ON;BEGIN TRANSACTION;
IF NOT EXISTS(SELECT 1 FROM dbo.Документы WITH(UPDLOCK,HOLDLOCK) WHERE КодДокумента=125 AND НомерДокумента='DV-TEST-125'
 AND КодИзображенияДокументаОсновного=@Image AND Описание IN(@Original,@Changed))
 BEGIN ROLLBACK;RAISERROR('Foreign fixture revision; cleanup refused',16,1);RETURN;END;
UPDATE dbo.Документы SET Описание=@Original WHERE КодДокумента=125 AND Описание=@Changed;
COMMIT;SELECT Описание AS Description FROM dbo.Документы WHERE КодДокумента=125;
'@ @{Image=$image;Original=$description;Changed=$changed}
                if([string]$result.Rows[0].Description -ne $description -or (Get-FileHash -Algorithm SHA256 -LiteralPath $source).Hash -ne $hash){throw 'Conflict fixture cleanup/source preservation failed'}
                [IO.File]::WriteAllText((Join-Path $ArtifactDirectory 'stand-cleanup.json'),'{"DescriptionRestored":true,"SourceUnchanged":true,"OriginalAuditTriggersEnabled":true}',[Text.UTF8Encoding]::new($false))
            } catch {$cleanupFailure=$_} finally {if($cleanup){$cleanup.Dispose()}}
        }
    }
    if($cleanupFailure){throw $cleanupFailure};if($failure){throw $failure};return
}
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
. "$PSScriptRoot\Write-DocViewUiScenarioState.ps1"
$null=New-Item -ItemType Directory -Force -Path $ArtifactDirectory
$process=$null;$connection=$null;$script:handle=0;$script:version=0;$checks=[Collections.Generic.List[string]]::new()
$children=[Collections.Generic.List[Diagnostics.Process]]::new()
function Step([string]$Action){$script:version++;Write-Host "GUI conflict B12: $Action";Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'state.json') ([pscustomobject]@{Version=$script:version;LastAction=$Action;ExpectedState=$Action;WindowHandle=$script:handle})}
function Find([string]$Id){$root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$handle);return $root.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))}
function Wait([scriptblock]$Condition,[string]$Expected,[int]$Seconds=30){Step $Expected;$watch=[Diagnostics.Stopwatch]::StartNew();do{if(& $Condition){return};if($process.HasExited){throw 'Owned DocView exited unexpectedly'};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt $Seconds);throw $Expected}
function Act([string]$Action,[string]$Id,[long]$Window=$script:handle){Step "$Action $Id";$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $Window -AutomationId $Id -TimeoutSeconds 8}
function Snapshot([string]$Name){Step "checkpoint $Name";$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory ($Name+'.png')) -TimeoutSeconds 5}
function Dialog {
    $windows=[Windows.Automation.AutomationElement]::RootElement.FindAll([Windows.Automation.TreeScope]::Children,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$process.Id))
    foreach($window in $windows){if($window.Current.AutomationId -eq 'Editor.Draft.Window'){return $window}}
    return Find 'Editor.Draft.Window'
}
function Resolve([string]$Id){Wait {$null -ne (Dialog)} 'captured dirty-draft prompt opened';Act 'invoke' $Id ([long](Dialog).Current.NativeWindowHandle);Wait {$null -eq (Dialog)} 'dirty-draft prompt actually closed'}
try {
    Step 'verify immutable conflict fixture';$connection=OpenStand;$fixture=StandFixture $connection
    $baseline=Import-Clixml -LiteralPath ($ArtifactDirectory+'-stand-baseline.xml')
    if([int]$fixture.ImageId -ne $baseline.ImageId -or [string]$fixture.Description -ne $baseline.Original){throw 'Conflict fixture changed before admission'}
    $exe=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
    $info=[Diagnostics.ProcessStartInfo]::new($exe);$info.UseShellExecute=$false
    $info.EnvironmentVariables['DOCVIEW_SQL_AUTH']='Windows';$info.EnvironmentVariables['DOCVIEW_SQL_SERVER']='localhost';$info.EnvironmentVariables['DOCVIEW_ENVIRONMENT']='Development'
    $info.EnvironmentVariables['DOCVIEW_FULL_PAGE_CACHE_ENABLED']='false';$info.EnvironmentVariables['DOCVIEW_LOG_DIRECTORY']=Join-Path $ArtifactDirectory 'logs';$info.EnvironmentVariables['DOCVIEW_LOG_LEVEL']='Debug'
    $process=[Diagnostics.Process]::Start($info);$null=$process.Handle
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-process.json') ([pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks})
    Wait {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'owned application window created' 60
    $script:handle=[long]$process.MainWindowHandle;$id='Document.'+[int]$fixture.WorkId
    Wait {$null -ne (Find $id) -and (Find $id).Current.IsEnabled} 'synthetic work row visible' 60;Act 'select' $id
    Wait {(Find 'Preview.Status').Current.Name -match 'Страница 1 из 3' -and (Find 'Preview.Edit').Current.IsEnabled} 'unsigned native PDF editor entry ready'
    Act 'invoke' 'Preview.Edit';Wait {$null -ne (Find 'Editor.RotateRight') -and (Find 'Editor.RotateRight').Current.IsEnabled} 'source-shaped inline editor loaded'
    Act 'invoke' 'Editor.RotateRight';Wait {(Find 'Editor.Undo').Current.IsEnabled -and (Find 'Editor.RotateRight').Current.IsEnabled} 'one dirty action accepted before external update'
    Step 'change only captured synthetic description through original SQL triggers'
    $null=Query $connection @'
SET XACT_ABORT ON;BEGIN TRANSACTION;
IF NOT EXISTS(SELECT 1 FROM dbo.Документы WITH(UPDLOCK,HOLDLOCK) WHERE КодДокумента=125 AND НомерДокумента='DV-TEST-125'
 AND КодИзображенияДокументаОсновного=@Image AND Описание=@Original)
 BEGIN ROLLBACK;RAISERROR('Foreign fixture revision; mutation refused',16,1);RETURN;END;
UPDATE dbo.Документы SET Описание=@Changed WHERE КодДокумента=125;
COMMIT;SELECT 1 AS Updated;
'@ @{Image=[int]$baseline.ImageId;Original=[string]$baseline.Original;Changed=[string]$baseline.Changed}
    # Event reconciliation may already freeze the editor before this command is reached.
    # If still admitted, the command's fresh check must discover the same revision conflict.
    if((Find 'Editor.FlipHorizontal').Current.IsEnabled){Act 'invoke' 'Editor.FlipHorizontal'}
    # The queued state projection and the command completion both report the same
    # frozen baseline. Either may publish last; accept only their exact safe messages.
    $conflictMessages=@('Исходное изображение изменилось или стало недоступно. Черновик сохранён.',
        'Исходный документ или изображение изменились. Черновик сохранён; требуется разрешить конфликт.')
    Wait {(Find 'Editor.Status').Current.Name -in $conflictMessages -and -not (Find 'Editor.RotateRight').Current.IsEnabled -and -not (Find 'Editor.Undo').Current.IsEnabled} 'current SQL revision conflict freezes mutations and retains dirty draft'
    $conflictStatus=(Find 'Editor.Status').Current.Name
    Snapshot 'conflict-dirty-retained';$checks.Add('real-sql-revision-conflict-freezes-dirty-draft')
    Act 'invoke' 'Editor.ReturnToPreview';Resolve 'Editor.Draft.Cancel'
    Wait {$null -ne (Find 'Editor.ReturnToPreview') -and -not (Find 'Editor.RotateRight').Current.IsEnabled} 'Cancel keeps the same frozen editor rather than discarding or unfreezing it'
    $checks.Add('conflict-leave-cancel-retains-frozen-draft')
    Act 'invoke' 'Editor.ReturnToPreview';Resolve 'Editor.Draft.Discard'
    Wait {$null -eq (Find 'Editor.ReturnToPreview') -and (Find 'Preview.Edit').Current.IsEnabled} 'explicit Discard drains dirty owner and returns to current preview'
    $checks.Add('conflict-explicit-discard-drains-owner')
    Act 'invoke' 'Preview.Edit';Wait {(Find 'Editor.RotateRight').Current.IsEnabled -and -not (Find 'Editor.Undo').Current.IsEnabled} 'new editor captures current revision with a clean history'
    $checks.Add('fresh-editor-after-conflict-discard-is-clean')
    Act 'invoke' 'Editor.ReturnToPreview';Wait {$null -eq (Find 'Editor.ReturnToPreview')} 'clean replacement editor closed without dirty prompt'
    foreach($row in @(Get-CimInstance Win32_Process -Filter ('ParentProcessId='+$process.Id))){if($row.Name -eq 'DocView.Imaging.Worker.exe'){$child=[Diagnostics.Process]::GetProcessById([int]$row.ProcessId);$null=$child.Handle;$children.Add($child)}}
    Act 'close' '';Step 'actual application and decoder shutdown'
    if(-not $process.WaitForExit(20000) -or $process.ExitCode -ne 0){throw 'Conflict application did not exit cleanly'}
    foreach($child in $children){if(-not $child.WaitForExit(5000)){throw 'Conflict decoder survived shutdown'}};$checks.Add('actual-process-and-worker-shutdown')
    $records=@(Get-ChildItem -LiteralPath (Join-Path $ArtifactDirectory 'logs') -Filter '*.jsonl' -Recurse|ForEach-Object{Get-Content $_.FullName -Encoding UTF8|ForEach-Object{$_|ConvertFrom-Json}})
    if($records|Where-Object{$_.Level -in @('Error','Critical','Fatal')}){throw 'Unexpected conflict application error log'}
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$true;Checks=$checks;ConflictStatus=$conflictStatus;ActualSqlConflict=$true;ProductionParity=$false})
} catch {
    $failure=$_;if($handle -and $process -and -not $process.HasExited){try{Snapshot 'failure'}catch{}}
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$false;Checks=$checks;Failure=[string]$failure});throw $failure
} finally {
    if($connection){$connection.Dispose()}
    if($process){if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()}
    foreach($child in $children){try{if(-not $child.HasExited){$child.Kill();$null=$child.WaitForExit(5000)}}finally{$child.Dispose()}}
}
