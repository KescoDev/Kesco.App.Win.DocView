<#
.SYNOPSIS
Finite B12 DSP or ordinary stamp placement, actual SQL receipt, undo/redo and actor-owned removal.
.DESCRIPTION
Uses only unsigned synthetic PDF 125 on the guarded localhost Developer Edition stand.
The parent owns cleanup even if the supervised GUI worker stalls. It deletes only newly
created actor-1 stamp rows for this exact image, leaving original triggers/schema intact.
-RegularCatalog creates/reuses one explicitly named synthetic catalog/ACL fixture. The
original catalog trigger forbids DELETE and hard-codes absent administrator logins;
fixture-only bulk insertion skips that trigger, checks constraints and leaves the
reusable synthetic row intact. Actual placement/removal uses all original triggers.
No production integration, catalog administration or physical stamped export is claimed.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-stamps-ui-'+[guid]::NewGuid().ToString('N'))),[switch]$ScenarioWorker,[switch]$RegularCatalog)
$ErrorActionPreference='Stop'
function OpenStand {
    $connection=[Data.SqlClient.SqlConnection]::new('Server=localhost;Database=Документы;Integrated Security=true;Connect Timeout=5;ConnectRetryCount=0;Application Name=DocView.B12StampGui')
    $connection.Open();return $connection
}
function Query($Connection,[string]$Sql,$Parameters=@{},$Transaction=$null) {
    $command=$Connection.CreateCommand();$command.CommandTimeout=10;$command.CommandText=$Sql
    $command.Transaction=$Transaction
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
AND EXISTS(SELECT 1 FROM Инвентаризация.dbo.Сотрудники WHERE КодСотрудника=1 AND SID=SUSER_SID() AND Login='docview.test.operator' AND Примечания='DOCVIEW-TEST-v1')
THEN 1 ELSE 0 END AS Allowed;
'@ @{Machine=$env:COMPUTERNAME}
    if([int]$guard.Rows[0].Allowed -ne 1){throw 'Expected owned localhost synthetic Developer Edition stand'}
    $rows=Query $Connection @'
SELECT i.КодИзображенияДокумента AS ImageId,w.КодДокументаВРаботе AS WorkId,i.Размер AS Bytes
FROM dbo.Документы d JOIN dbo.ДокументыВРаботе w ON w.КодДокумента=d.КодДокумента AND w.КодСотрудника=1 AND w.КодПапкиДокументов IS NULL
JOIN dbo.ИзображенияДокументов i ON i.КодИзображенияДокумента=d.КодИзображенияДокументаОсновного
JOIN dbo.АрхивыИзображений_ИзображенияДокументов copies ON copies.КодИзображенияДокумента=i.КодИзображенияДокумента
JOIN dbo.АрхивыИзображений a ON a.КодАрхиваИзображений=copies.КодАрхиваИзображений
WHERE d.КодДокумента=125 AND d.НомерДокумента='DV-TEST-125' AND i.ТипИзображения='PDF' AND i.Страниц=3
AND a.АрхивИзображений='DOCVIEW-TEST-v1' AND a.ЛокальныйПуть IN(N'C:\docView_migration\TestArchive\v1',N'C:\docView_migration\TestArchive\v1\');
'@
    if($rows.Rows.Count -ne 1){throw 'Expected exact synthetic PDF/archive/work identity'}
    return $rows.Rows[0]
}
function EnsureCatalogFixture($Connection) {
    $null=StandFixture $Connection
    $caption='DOCVIEW-TEST-v1: GUI stamp'
    $stream=[IO.MemoryStream]::new();$writer=[IO.BinaryWriter]::new($stream)
    try {
        # Synthetic uncompressed 64x64 RGB24 BMP, 300 DPI. No GDI/native encoder or external artwork.
        $writer.Write([uint16]0x4d42);$writer.Write([int](54+64*64*3));$writer.Write([int]0);$writer.Write([int]54)
        $writer.Write([int]40);$writer.Write([int]64);$writer.Write([int]64);$writer.Write([uint16]1);$writer.Write([uint16]24)
        foreach($value in @(0,12288,11811,11811,0,0)){$writer.Write([int]$value)}
        for($y=0;$y -lt 64;$y++){for($x=0;$x -lt 64;$x++){
            if($x -lt 4 -or $x -ge 60 -or $y -lt 4 -or $y -ge 60){$writer.Write([byte[]]@(255,255,255))}
            else{$writer.Write([byte[]]@(180,[byte]($y*3),[byte]($x*3)))}
        }}
        $bytes=$stream.ToArray()
    } finally {$writer.Dispose();$stream.Dispose()}
    $transaction=$Connection.BeginTransaction()
    try {
        $rows=Query $Connection 'SELECT КодШтампа AS Id,CONVERT(varbinary(max),Изображение) AS Artwork,Удален AS Deleted,СлучайныйПоворот AS Angle,ШтампEN AS English FROM dbo.Штампы WITH(UPDLOCK,HOLDLOCK) WHERE Штамп=@Caption;' @{Caption=$caption} $transaction
        if($rows.Rows.Count -gt 1){throw 'Duplicate synthetic stamp identity; setup refused'}
        if($rows.Rows.Count -eq 0){
            $table=[Data.DataTable]::new()
            $null=$table.Columns.Add('Штамп',[string]);$null=$table.Columns.Add('ШтампEN',[string]);$null=$table.Columns.Add('Изображение',[byte[]]);$null=$table.Columns.Add('Удален',[byte]);$null=$table.Columns.Add('СлучайныйПоворот',[int])
            $null=$table.Rows.Add($caption,$caption,$bytes,[byte]0,8)
            $bulk=[Data.SqlClient.SqlBulkCopy]::new($Connection,[Data.SqlClient.SqlBulkCopyOptions]::CheckConstraints,$transaction)
            try {
                $bulk.DestinationTableName='dbo.Штампы';$bulk.BulkCopyTimeout=10;$bulk.BatchSize=1
                foreach($column in $table.Columns){$null=$bulk.ColumnMappings.Add($column.ColumnName,$column.ColumnName)}
                $bulk.WriteToServer($table)
            } finally {$bulk.Dispose();$table.Dispose()}
            $rows=Query $Connection 'SELECT КодШтампа AS Id,CONVERT(varbinary(max),Изображение) AS Artwork,Удален AS Deleted,СлучайныйПоворот AS Angle,ШтампEN AS English FROM dbo.Штампы WHERE Штамп=@Caption;' @{Caption=$caption} $transaction
        }
        if($rows.Rows.Count -ne 1 -or [int]$rows.Rows[0].Deleted -ne 0 -or [int]$rows.Rows[0].Angle -ne 8 -or [string]$rows.Rows[0].English -ne $caption -or
           [Convert]::ToBase64String([byte[]]$rows.Rows[0].Artwork) -ne [Convert]::ToBase64String($bytes)){throw 'Existing synthetic catalog fixture differs; setup refused'}
        $stamp=[int]$rows.Rows[0].Id
        $null=Query $Connection @'
IF EXISTS(SELECT 1 FROM dbo.ПраваНаУстановкуШтампов WHERE КодШтампа=@Stamp AND КодСотрудника<>1)
 BEGIN RAISERROR('Foreign synthetic stamp ACL; setup refused',16,1); RETURN; END;
IF NOT EXISTS(SELECT 1 FROM dbo.ПраваНаУстановкуШтампов WHERE КодШтампа=@Stamp AND КодСотрудника=1)
 INSERT dbo.ПраваНаУстановкуШтампов(КодШтампа,КодСотрудника) VALUES(@Stamp,1);
SELECT 1 AS Ready;
'@ @{Stamp=$stamp} $transaction
        $transaction.Commit();return [pscustomobject]@{Id=$stamp;Caption=$caption}
    } catch {if($transaction.Connection){$transaction.Rollback()};throw} finally {$transaction.Dispose()}
}
if(-not $ScenarioWorker){
    $connection=$null;$before=$null;$armed=$false;$failure=$null;$cleanupFailure=$null
    try {
        if((Test-Path -LiteralPath $ArtifactDirectory) -and @(Get-ChildItem -LiteralPath $ArtifactDirectory -Force).Count -gt 0){throw 'Use an empty artifact directory'}
        $connection=OpenStand;$before=StandFixture $connection
        $existing=Query $connection 'SELECT COUNT(*) AS Count FROM dbo.ПодписиДокументов WHERE КодДокумента=125;'
        if([int]$existing.Rows[0].Count -ne 0){throw 'Synthetic DSP scenario requires an unsigned document'}
        $last=Query $connection 'SELECT ISNULL(MAX(КодПодписиДокумента),0) AS LastId FROM dbo.ПодписиДокументов;'
        $watermark=[int]$last.Rows[0].LastId;$image=[int]$before.ImageId
        $source=Join-Path 'C:\docView_migration\TestArchive\v1' (('{0:D4}\{1:D8}.pdf' -f [int][Math]::Floor($image/10000),$image))
        if((Get-Item -LiteralPath $source).Length -ne [long]$before.Bytes){throw 'Synthetic source length mismatch'}
        $hash=(Get-FileHash -Algorithm SHA256 -LiteralPath $source).Hash
        $catalog=$null;if($RegularCatalog){$catalog=EnsureCatalogFixture $connection}
        $signatureKind=101;if($catalog){$signatureKind=100}
        $stampId=0;if($catalog){$stampId=$catalog.Id}
        [pscustomobject]@{ImageId=$image;Watermark=$watermark;Hash=$hash;StampId=$stampId;StampCaption=$catalog.Caption;SignatureKind=$signatureKind}|Export-Clixml -LiteralPath ($ArtifactDirectory+'-stand-baseline.xml')
        $armed=$true;$connection.Dispose();$connection=$null
        & "$PSScriptRoot\Invoke-DocViewUiScenario.ps1" -ScriptPath $PSCommandPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds 240 -StepTimeoutSeconds 45
    } catch {$failure=$_} finally {
        if($connection){$connection.Dispose()}
        if($armed){
            $cleanup=$null
            try {
                $cleanup=OpenStand;$current=StandFixture $cleanup
                if([int]$current.ImageId -ne $image){throw 'Synthetic image identity changed; cleanup refused'}
                $result=Query $cleanup @'
SET XACT_ABORT ON; BEGIN TRANSACTION;
IF EXISTS(SELECT 1 FROM dbo.ПодписиДокументов WHERE КодДокумента=125
 AND (КодПодписиДокумента<=@Watermark OR КодСотрудника<>1 OR КодСотрудникаЗА<>1 OR ТипПодписи<>@Kind OR КодИзображенияДокумента IS NULL OR КодИзображенияДокумента<>@Image
 OR (@Kind=100 AND (КодШтампа IS NULL OR КодШтампа<>@Stamp))))
 BEGIN ROLLBACK; RAISERROR('Unexpected non-fixture signature; cleanup refused',16,1); RETURN; END;
DELETE dbo.ПодписиДокументов WHERE КодДокумента=125 AND КодПодписиДокумента>@Watermark AND КодСотрудника=1 AND КодСотрудникаЗА=1 AND ТипПодписи=@Kind AND КодИзображенияДокумента=@Image;
COMMIT; SELECT COUNT(*) AS Remaining FROM dbo.ПодписиДокументов WHERE КодДокумента=125;
'@ @{Watermark=$watermark;Image=$image;Kind=$signatureKind;Stamp=$stampId}
                if([int]$result.Rows[0].Remaining -ne 0 -or (Get-FileHash -Algorithm SHA256 -LiteralPath $source).Hash -ne $hash){throw 'Synthetic stamp cleanup/source preservation failed'}
                if($RegularCatalog){$restoredCatalog=EnsureCatalogFixture $cleanup;if($restoredCatalog.Id -ne $stampId){throw 'Synthetic catalog identity changed during cleanup'}}
                [IO.File]::WriteAllText((Join-Path $ArtifactDirectory 'stand-cleanup.json'),'{"RemainingSignatures":0,"SourceUnchanged":true}',[Text.UTF8Encoding]::new($false))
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
function Step([string]$Action){$script:version++;Write-Host "GUI stamps B12: $Action";Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'state.json') ([pscustomobject]@{Version=$script:version;LastAction=$Action;ExpectedState=$Action;WindowHandle=$script:handle})}
function Find([string]$Id){$root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$handle);return $root.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))}
function Wait([scriptblock]$Condition,[string]$Expected,[int]$Seconds=30){Step $Expected;$watch=[Diagnostics.Stopwatch]::StartNew();do{if(& $Condition){return};if($process.HasExited){throw 'Owned DocView exited unexpectedly'};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt $Seconds);throw $Expected}
function Act([string]$Action,[string]$Id){Step "$Action $Id";$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $handle -AutomationId $Id -TimeoutSeconds 10}
function Snapshot([string]$Name){Step "checkpoint $Name";$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory ($Name+'.png')) -TimeoutSeconds 5}
function Rows {return ,(Query $connection 'SELECT КодПодписиДокумента AS Id,КодСотрудника AS Actor,КодСотрудникаЗА AS EmployeeFor,ТипПодписи AS Kind,КодШтампа AS StampId,Page,X,Y,Zoom,Rotate FROM dbo.ПодписиДокументов WHERE КодДокумента=125 ORDER BY КодПодписиДокумента;')}
function Dialog {
    $windows=[Windows.Automation.AutomationElement]::RootElement.FindAll([Windows.Automation.TreeScope]::Children,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$process.Id))
    foreach($window in $windows){if($window.Current.AutomationId -eq 'Stamp.Choice.Window'){return $window}}
    # Windows UIA may nest an owned non-modal WPF dialog beneath its owner rather than the desktop root.
    return [Windows.Automation.AutomationElement]::FromHandle([IntPtr]$handle).FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,'Stamp.Choice.Window'))
}
function BeginPlacement {
    if($baseline.StampId -eq 0){Act 'invoke' 'Preview.DSP';return}
    Act 'invoke' 'Preview.Stamp';Wait {$null -ne (Dialog)} 'ordinary stamp chooser opened'
    Wait {
        $dialog=Dialog;if($null -eq $dialog){return $false}
        $item=$dialog.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty,$baseline.StampCaption))
        return $null -ne $item
    } 'synthetic catalog metadata visible'
    $dialogHandle=[long](Dialog).Current.NativeWindowHandle
    Step 'select exact synthetic catalog stamp'
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action select -ProcessId $process.Id -WindowHandle $dialogHandle -Name $baseline.StampCaption -ControlType ListItem -TimeoutSeconds 8
    Wait {
        $dialog=Dialog;if($null -eq $dialog){return $false}
        $ok=$dialog.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,'Stamp.Choice.OK'))
        return $null -ne $ok -and $ok.Current.IsEnabled
    } 'selected-only artwork decoded and current placement rights confirmed'
    Step 'checkpoint ordinary catalog chooser'
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $dialogHandle -OutputPath (Join-Path $ArtifactDirectory ('ordinary-catalog-choice-'+$script:version+'.png')) -TimeoutSeconds 5
    Step 'accept actual ordinary stamp chooser'
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action invoke -ProcessId $process.Id -WindowHandle $dialogHandle -AutomationId 'Stamp.Choice.OK' -TimeoutSeconds 8
    Wait {$null -eq (Dialog)} 'ordinary stamp chooser actually closed'
}
function Pointer([string]$Action){
    $surface=(Find 'Stamp.Placement.Surface').Current.BoundingRectangle
    $root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$handle).Current.BoundingRectangle
    Step ('coordinate fallback on owned stamp surface: '+$Action)
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $handle -X ([int]($surface.Left-$root.Left+180)) -Y ([int]($surface.Top-$root.Top+180)) -TimeoutSeconds 8
}
try {
    Step 'verify worker stand identity';$connection=OpenStand;$fixture=StandFixture $connection
    $baseline=Import-Clixml -LiteralPath ($ArtifactDirectory+'-stand-baseline.xml');$entry='Preview.DSP'
    if($baseline.StampId -gt 0){$entry='Preview.Stamp'}
    if((Rows).Rows.Count -ne 0){throw 'Document acquired a signature before GUI start'}
    $exe=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
    $info=[Diagnostics.ProcessStartInfo]::new($exe);$info.UseShellExecute=$false
    $info.EnvironmentVariables['DOCVIEW_SQL_AUTH']='Windows';$info.EnvironmentVariables['DOCVIEW_SQL_SERVER']='localhost';$info.EnvironmentVariables['DOCVIEW_ENVIRONMENT']='Development'
    $info.EnvironmentVariables['DOCVIEW_FULL_PAGE_CACHE_ENABLED']='false';$info.EnvironmentVariables['DOCVIEW_LOG_DIRECTORY']=Join-Path $ArtifactDirectory 'logs';$info.EnvironmentVariables['DOCVIEW_LOG_LEVEL']='Debug'
    $process=[Diagnostics.Process]::Start($info);$null=$process.Handle
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-process.json') ([pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks})
    Wait {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'owned application window created' 60
    $script:handle=[long]$process.MainWindowHandle;$id='Document.'+[int]$fixture.WorkId
    Wait {$null -ne (Find $id) -and (Find $id).Current.IsEnabled} 'synthetic work row visible' 60
    Act 'select' $id
    Wait {(Find 'Preview.Status').Current.Name -match 'Страница 1 из 3' -and (Find $entry).Current.IsEnabled} 'native PDF and stamp entry ready'
    BeginPlacement;Wait {$null -ne (Find 'Stamp.Placement.Surface')} 'stamp pointer layer actually opened'
    Pointer 'move';Snapshot 'dsp-pointer-before-cancel'
    Step 'cancel captured stamp placement with Escape'
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action key -ProcessId $process.Id -WindowHandle $handle -AutomationId 'Stamp.Placement.Surface' -Key ESC -TimeoutSeconds 8
    Wait {$null -eq (Find 'Stamp.Placement.Surface') -and (Find $entry).Current.IsEnabled} 'cancel releases pointer and command'
    if((Rows).Rows.Count -ne 0){throw 'Cancelled stamp placement wrote a signature'};$checks.Add('pointer-preview-escape-no-write')
    BeginPlacement;Wait {$null -ne (Find 'Stamp.Placement.Surface')} 'fresh stamp pointer opened'
    Pointer 'click'
    Wait {(Rows).Rows.Count -eq 1 -and $null -eq (Find 'Stamp.Placement.Surface') -and (Find 'Archive.UndoWork').Current.IsEnabled} 'stamp actual SQL receipt entered history'
    $placed=(Rows).Rows[0]
    if([int]$placed.Kind -ne $baseline.SignatureKind -or [int]$placed.Actor -ne 1 -or [int]$placed.EmployeeFor -ne 1 -or [int]$placed.Page -ne 1 -or [int]$placed.Zoom -ne 100 -or [int]$placed.Id -le 0){throw 'Unexpected actual stamp receipt'}
    if($baseline.StampId -gt 0 -and ([int]$placed.StampId -ne $baseline.StampId -or [int]$placed.Rotate -lt -8 -or [int]$placed.Rotate -gt 8)){throw 'Wrong ordinary stamp identity/trigger angle'}
    Snapshot 'stamp-committed';$checks.Add('pointer-placement-actual-stamp-receipt')
    Act 'invoke' 'Archive.UndoWork';Wait {(Rows).Rows.Count -eq 0 -and (Find 'Archive.RedoWork').Current.IsEnabled} 'undo removes actual stamp signature'
    Act 'invoke' 'Archive.RedoWork';Wait {(Rows).Rows.Count -eq 1 -and (Find 'Archive.UndoWork').Current.IsEnabled} 'redo restores stamp through guarded provider'
    $restored=(Rows).Rows[0]
    foreach($field in @('Kind','Actor','EmployeeFor','Page','X','Y','Zoom')){if($restored[$field] -ne $placed[$field]){throw ('Stamp history changed '+$field)}}
    if([int]$restored.Id -eq [int]$placed.Id){throw 'Redo did not return a new actual identity'};$checks.Add('stamp-undo-redo-original-geometry-new-receipt')
    # Non-message history performs a full archive refresh, which deliberately clears the card.
    # Select the surviving synthetic row again before asking the lazy signature panel to load.
    Wait {$null -ne (Find $id) -and (Find $id).Current.IsEnabled} 'history refresh returned synthetic work row'
    Act 'select' $id
    Wait {(Find 'Preview.Status').Current.Name -match 'Страница 1 из 3'} 'restored document preview ready'
    Step 'expand actual signature rows'
    (Find 'Signatures.Panel').GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    $signature='Signatures.Row.'+[int]$restored.Id
    Wait {$null -ne (Find $signature)} 'restored actual stamp row visible'
    Act 'select' $signature;Wait {(Find 'Signatures.Remove').Current.IsEnabled} 'own stamp removal allowed'
    Act 'invoke' 'Signatures.Remove';Wait {(Rows).Rows.Count -eq 0} 'own stamp removal persisted';$checks.Add('actual-actor-owned-stamp-removal')
    Snapshot 'dsp-removed'
    if($baseline.StampId -gt 0){
        Wait {$null -ne (Find $id) -and (Find $id).Current.IsEnabled} 'removed-stamp refresh returned exact work row';Act 'select' $id
        Wait {(Find 'Preview.Status').Current.Name -match 'Страница 1 из 3' -and (Find $entry).Current.IsEnabled} 'unsigned page ready for rights race'
        BeginPlacement;Wait {$null -ne (Find 'Stamp.Placement.Surface')} 'ordinary stamp pointer captured before ACL revocation'
        Step 'revoke only synthetic stamp actor-1 placement ACL'
        $null=Query $connection 'DELETE dbo.ПраваНаУстановкуШтампов WHERE КодШтампа=@Stamp AND КодСотрудника=1; SELECT 1 AS Revoked;' @{Stamp=[int]$baseline.StampId}
        Pointer 'click'
        Wait {$null -eq (Find 'Stamp.Placement.Surface') -and (Find $entry).Current.IsEnabled} 'revoked-rights attempt completed without hanging pointer'
        if((Rows).Rows.Count -ne 0){throw 'Revoked catalog rights permitted a signature write'}
        $checks.Add('current-catalog-right-revocation-before-submit-no-write')
        Step 'restore only owned synthetic stamp ACL'
        $null=Query $connection 'IF NOT EXISTS(SELECT 1 FROM dbo.ПраваНаУстановкуШтампов WHERE КодШтампа=@Stamp AND КодСотрудника=1) INSERT dbo.ПраваНаУстановкуШтампов(КодШтампа,КодСотрудника) VALUES(@Stamp,1); SELECT 1 AS Restored;' @{Stamp=[int]$baseline.StampId}
    }
    foreach($row in @(Get-CimInstance Win32_Process -Filter ('ParentProcessId='+$process.Id))){if($row.Name -eq 'DocView.Imaging.Worker.exe'){$child=[Diagnostics.Process]::GetProcessById([int]$row.ProcessId);$null=$child.Handle;$children.Add($child)}}
    Act 'close' '';Step 'actual application and decoder shutdown'
    if(-not $process.WaitForExit(20000) -or $process.ExitCode -ne 0){throw 'Stamp application did not exit cleanly'}
    foreach($child in $children){if(-not $child.WaitForExit(5000)){throw 'Stamp decoder survived application shutdown'}};$checks.Add('actual-process-and-worker-shutdown')
    $records=@(Get-ChildItem -LiteralPath (Join-Path $ArtifactDirectory 'logs') -Filter '*.jsonl' -Recurse|ForEach-Object{Get-Content $_.FullName -Encoding UTF8|ForEach-Object{$_|ConvertFrom-Json}})
    if($records|Where-Object{$_.Level -in @('Error','Critical','Fatal')}){throw 'Unexpected Stamp application error log'}
    if($baseline.StampId -gt 0 -and -not ($records|Where-Object{$_.Properties.SourceContext -eq 'DocView.Application.DocumentStampCommitService' -and $_.Properties.Outcome -eq 'Denied'})){throw 'Missing observed denied placement completion for ACL race'}
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$true;Checks=$checks;RegularCatalog=($baseline.StampId -gt 0);ReusableSyntheticCatalogRetained=($baseline.StampId -gt 0);ProductionParity=$false;PhysicalStampedExportTested=$false})
} catch {
    $failure=$_
    if($handle -and $process -and -not $process.HasExited){try{Snapshot 'failure'}catch{}}
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$false;Checks=$checks;Failure=[string]$failure});throw $failure
} finally {
    if($connection){$connection.Dispose()}
    if($process){if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()}
    foreach($child in $children){try{if(-not $child.HasExited){$child.Kill();$null=$child.WaitForExit(5000)}}finally{$child.Dispose()}}
}
