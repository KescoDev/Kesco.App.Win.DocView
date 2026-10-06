<#
.SYNOPSIS
Supervised SQL stand plus real native PDF/TIFF viewer and recycled 200-page thumbnail lane.
.DESCRIPTION
Uses only the guarded local synthetic Developer Edition database/archive; no DDL or schema checks.
Records semantic navigation, realized thumbnails, source hashes and actual native-worker shutdown.
The window may perform normal authorized read-mark behavior. Production data and cold-disk performance are not tested.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-native-content-ui-'+[guid]::NewGuid().ToString('N'))),[switch]$ScenarioWorker,[string]$Executable)
$ErrorActionPreference='Stop'
if(-not $ScenarioWorker){& "$PSScriptRoot\Invoke-DocViewUiScenario.ps1" -ScriptPath $PSCommandPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds 240 -StepTimeoutSeconds 70 -Executable $Executable;return}
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
. "$PSScriptRoot\Write-DocViewUiScenarioState.ps1"
. "$PSScriptRoot\Test-DocViewPublishedRuntime.ps1"
$null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
$script:version=0;$script:handle=0;$process=$null;$children=[Collections.Generic.List[Diagnostics.Process]]::new();$checks=[Collections.Generic.List[string]]::new()
function Step([string]$Action){$script:version++;Write-Host "GUI native B10: $Action";Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'state.json') ([pscustomobject]@{Version=$script:version;LastAction=$Action;ExpectedState=$Action;WindowHandle=$script:handle})}
function Find([string]$Id){$root.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))}
function Wait([scriptblock]$Condition,[string]$Expected,[int]$DeadlineSeconds=30){Step $Expected;$watch=[Diagnostics.Stopwatch]::StartNew();do{if(& $Condition){return};if($process -and $process.HasExited){throw 'Application exited unexpectedly'};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt $DeadlineSeconds);throw $Expected}
function Act([string]$Action,[string]$Id){Step "$Action $Id";$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $handle -AutomationId $Id -TimeoutSeconds 8}
function Text([string]$Value){Step "set page $Value";$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action set-text -ProcessId $process.Id -WindowHandle $handle -AutomationId 'Preview.PageNumber' -Text $Value -TimeoutSeconds 8;Act 'invoke' 'Preview.Go'}
function Snapshot([string]$Name){Step "checkpoint $Name";$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory ($Name+'.png')) -TimeoutSeconds 5}
function CaptureWorkers{
    Step 'capture owned native decoder identities';foreach($row in @(Get-CimInstance Win32_Process -Filter ('ParentProcessId='+$process.Id))){
        if($row.Name -eq 'DocView.Imaging.Worker.exe'){$child=[Diagnostics.Process]::GetProcessById([int]$row.ProcessId);$null=$child.Handle;$children.Add($child);if($Executable -or $env:DOCVIEW_TEST_EXECUTABLE -like '*\publish\DocView-win-x64-*'){Assert-DocViewPublishedRuntime $child $exe}}
    }
}
try{
    Step 'verify local synthetic stand and bounded fixture metadata'
    $connection=[Data.SqlClient.SqlConnection]::new('Server=localhost;Database=Документы;Integrated Security=true;Connect Timeout=5;Application Name=DocView.NativeGui')
    try{
        $connection.Open();$command=$connection.CreateCommand();$command.CommandTimeout=10
        $command.CommandText="SELECT CASE WHEN CONVERT(nvarchar(128),SERVERPROPERTY('MachineName'))=@Machine AND CONVERT(nvarchar(128),SERVERPROPERTY('Edition')) LIKE '%Developer%' AND (SELECT COUNT(*) FROM dbo.Документы)=140 AND NOT EXISTS(SELECT 1 FROM dbo.Документы WHERE Описание NOT LIKE N'DOCVIEW-TEST-v1:%') THEN 1 ELSE 0 END"
        $null=$command.Parameters.AddWithValue('@Machine',$env:COMPUTERNAME);if([int]$command.ExecuteScalar() -ne 1){throw 'Expected the local synthetic Developer Edition stand'}
        $command.Parameters.Clear();$command.CommandText="SELECT d.НомерДокумента,w.КодДокументаВРаботе,i.КодИзображенияДокумента,RTRIM(i.ТипИзображения) AS Format,i.Страниц AS Pages,i.Размер AS Bytes,a.ЛокальныйПуть AS Root FROM dbo.vwДокументы d JOIN dbo.vwДокументыВРаботе w ON w.КодДокумента=d.КодДокумента JOIN dbo.vwИзображенияДокументов i ON i.КодИзображенияДокумента=d.КодИзображенияДокументаОсновного JOIN dbo.АрхивыИзображений_ИзображенияДокументов copies ON copies.КодИзображенияДокумента=i.КодИзображенияДокумента JOIN dbo.АрхивыИзображений a ON a.КодАрхиваИзображений=copies.КодАрхиваИзображений WHERE d.НомерДокумента IN('DV-TEST-119','DV-TEST-124','DV-TEST-125') AND w.КодСотрудника=(SELECT КодСотрудника FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID()) AND w.КодПапкиДокументов IS NULL AND a.АрхивИзображений='DOCVIEW-TEST-v1'"
        $table=[Data.DataTable]::new();$table.Load($command.ExecuteReader());if($table.Rows.Count -ne 3){throw 'Expected three unique visible synthetic renditions'}
        $fixtures=@{};foreach($row in $table.Rows){
            $archive=[IO.Path]::GetFullPath([string]$row.Root).TrimEnd('\')+'\';$expectedArchive=[IO.Path]::GetFullPath('C:\docView_migration\TestArchive\v1').TrimEnd('\')+'\'
            if($archive -ne $expectedArchive){throw 'Unexpected synthetic archive root'}
            $image=[int]$row.КодИзображенияДокумента;$extension=if($row.Format -eq 'TIF'){'.tif'}elseif($row.Format -eq 'PDF'){'.pdf'}else{throw 'Unsupported fixture format'}
            $path=Join-Path $archive (('{0:D4}\{1:D8}' -f [int][Math]::Floor($image/10000),$image)+$extension)
            if((Get-Item -LiteralPath $path).Length -ne [long]$row.Bytes){throw 'Synthetic bytes do not match metadata'}
            $fixtures[[string]$row.НомерДокумента]=[pscustomobject]@{WorkId=[int]$row.КодДокументаВРаботе;Path=$path;Hash=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash;Pages=[int]$row.Pages;Bytes=[long]$row.Bytes}
        }
        if($fixtures['DV-TEST-119'].Pages -ne 200 -or $fixtures['DV-TEST-119'].Bytes -lt 100000000){throw 'Expected compressed 100 MB/200 pages'}
    }finally{$connection.Dispose()}
    $exe=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
    if($env:DOCVIEW_TEST_EXECUTABLE){$exe=$env:DOCVIEW_TEST_EXECUTABLE}
    $info=[Diagnostics.ProcessStartInfo]::new($exe);$info.UseShellExecute=$false;$info.EnvironmentVariables['DOCVIEW_SQL_AUTH']='Windows';$info.EnvironmentVariables['DOCVIEW_SQL_SERVER']='localhost';$info.EnvironmentVariables['DOCVIEW_ENVIRONMENT']='Development';$info.EnvironmentVariables['DOCVIEW_LOG_DIRECTORY']=Join-Path $ArtifactDirectory 'logs';$info.EnvironmentVariables['DOCVIEW_LOG_LEVEL']='Debug'
    $cacheEnabled=$env:DOCVIEW_FULL_PAGE_CACHE_ENABLED -eq 'true'
    $process=[Diagnostics.Process]::Start($info);$null=$process.Handle
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-process.json') ([pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks})
    Wait {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'owned SQL-backed window created' 60
    $script:handle=[long]$process.MainWindowHandle;$root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$handle)
    if($env:DOCVIEW_TEST_EXECUTABLE -like '*\publish\DocView-win-x64-*'){Assert-DocViewPublishedRuntime $process $exe;$checks.Add('main-packaged-runtime-origin')}
    $pdfId='Document.'+$fixtures['DV-TEST-125'].WorkId;$stressId='Document.'+$fixtures['DV-TEST-119'].WorkId;$colorId='Document.'+$fixtures['DV-TEST-124'].WorkId
    Step ('expected synthetic work rows '+$pdfId+', '+$stressId+', '+$colorId)
    try{Wait {$null -ne (Find $pdfId) -and (Find 'Archive.Refresh').Current.IsEnabled} 'authorized SQL work page ready' 60}catch{
        $initialFailure=$_
        try{$inspection=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action inspect -ProcessId $process.Id -WindowHandle $handle -TimeoutSeconds 5;Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'initial-ui.json') $inspection}catch{}
        throw $initialFailure
    }
    Act 'select' $pdfId;Wait {(Find 'Preview.Status').Current.Name -match '^Страница 1 из 3'} 'real SQL/PDF first page';Snapshot 'native-pdf';CaptureWorkers;$checks.Add('sql-pdf-native-codec-and-pixels')
    Wait {$null -ne (Find 'Preview.Thumbnail.3')} 'PDF thumbnail targets realized'
    Act 'select' 'Preview.Thumbnail.3';Wait {(Find 'Preview.Status').Current.Name -match '^Страница 3 из 3'} 'PDF third page selected by thumbnail'
    Act 'select' 'Preview.Thumbnail.1';Wait {(Find 'Preview.Status').Current.Name -match '^Страница 1 из 3'} 'PDF first page reopened by thumbnail'
    Act 'select' 'Preview.Thumbnail.3';Wait {(Find 'Preview.Status').Current.Name -match '^Страница 3 из 3'} 'PDF third page reopened by thumbnail'
    Snapshot 'native-pdf-repeat-thumbnail';$checks.Add('repeat-full-page-opening-by-real-thumbnail')
    Act 'select' $stressId;Wait {(Find 'Preview.Status').Current.Name -match '^Страница 1 из 200'} 'real compressed TIFF first page';CaptureWorkers
    $lane=Find 'Preview.Thumbnails';Wait {$null -ne (Find 'Preview.Thumbnail.1')} 'lazy thumbnail lane realized'
    Wait {(Find 'Preview.ThumbnailImage.1').Current.Name -eq 'Миниатюра страницы 1 загружена'} 'actual native thumbnail pixels published'
    $realized=@($lane.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.Condition]::TrueCondition)|Where-Object{$_.Current.AutomationId -match '^Preview\.Thumbnail\.\d+$'})
    if($realized.Count -eq 0 -or $realized.Count -gt 32){throw ('Unbounded or absent realized thumbnail containers: '+$realized.Count)}
    $checks.Add('two-hundred-pages-have-bounded-realized-visuals')
    Text '200';Wait {(Find 'Preview.Status').Current.Name -match '^Страница 200 из 200'} 'direct last-page native rendition'
    Wait {$current=(Find 'Preview.Thumbnails').GetCurrentPattern([Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection();$current.Count -eq 1 -and $current[0].Current.AutomationId -eq 'Preview.Thumbnail.200' -and -not $current[0].Current.IsOffscreen} 'committed last page has the matching visible selected thumbnail'
    $checks.Add('page-number-navigation-synchronizes-lazy-thumbnail-selection')
    if((Find 'Preview.Next').Current.IsEnabled){throw 'Next enabled after last native page'};Snapshot 'native-tiff-page-200';$checks.Add('native-tiff-last-page-and-navigation-bounds')
    Act 'invoke' 'Preview.Rotate';Wait {(Find 'Preview.Status').Current.Name -match '1600 × 1200'} 'native TIFF rotation';Text '1';Wait {(Find 'Preview.Status').Current.Name -match '^Страница 1 из 200'} 'return to first native page'
    Act 'select' $colorId;Wait {(Find 'Preview.Status').Current.Name -match '^Страница 1 из 3.*1200 × 1600'} 'color TIFF has independent orientation';Snapshot 'native-color-tiff';CaptureWorkers
    Act 'select' $stressId;Wait {(Find 'Preview.Status').Current.Name -match '^Страница 1 из 200.*1600 × 1200'} 'native TIFF viewport restored';$checks.Add('native-color-tiff-and-per-image-restoration')
    Act 'close' '';Step 'actual application and decoder exit';if(-not $process.WaitForExit(20000) -or $process.ExitCode -ne 0){throw 'Native viewer owner did not exit cleanly'}
    foreach($child in $children){if(-not $child.WaitForExit(5000)){throw 'Owned native decoder survived close'}};$checks.Add('actual-process-and-worker-shutdown')
    foreach($fixtureRow in $fixtures.Values){if((Get-FileHash -LiteralPath $fixtureRow.Path -Algorithm SHA256).Hash -ne $fixtureRow.Hash){throw 'Source document changed'}};$checks.Add('all-native-fixture-sources-unchanged')
    $records=@(Get-ChildItem -LiteralPath (Join-Path $ArtifactDirectory 'logs') -Filter '*.jsonl' -Recurse|ForEach-Object{Get-Content $_.FullName -Encoding UTF8|ForEach-Object{$_|ConvertFrom-Json}})
    if($records|Where-Object{$_.Level -in @('Error','Fatal')}){throw 'Unexpected native viewer error/fatal'};$checks.Add('no-unexpected-error-or-fatal')
    $hits=@($records|Where-Object{$_.Properties.CacheOutcome -eq 'Hit'}).Count
    if($cacheEnabled -and $hits -lt 2){throw 'Enabled full-page cache did not validate and reuse the repeated native PDF pages'}
    if(-not $cacheEnabled -and $hits -ne 0){throw 'Disabled full-page cache reported a hit'}
    if(-not ($records|Where-Object{$_.MessageTemplate -like 'Full-page cache configuration:*' -and $_.Properties.Enabled -eq $cacheEnabled})){throw 'Internal cache startup policy was not observed'}
    $checks.Add('internal-full-page-cache-policy-and-observed-reuse')
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$true;Checks=$checks;FullPageCacheEnabled=$cacheEnabled;FullPageCacheHits=$hits;RealizedThumbnailContainers=$realized.Count;CompressedTiffBytes=$fixtures['DV-TEST-119'].Bytes;Pages=200;CodecSimulated=$false;MetadataSimulated=$false;ProductionParity=$false;VisualPercentageMeasured=$false})
}catch{
    $failure=$_;if($handle -and $process -and -not $process.HasExited){try{Snapshot 'failure'}catch{}}
    if($handle -and $process -and -not $process.HasExited){try{$inspection=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action inspect -ProcessId $process.Id -WindowHandle $handle -TimeoutSeconds 5;Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'failure-ui.json') $inspection}catch{}}
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$false;Checks=$checks;Failure=[string]$failure});throw $failure
}finally{
    if($process){if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()}
    foreach($child in $children){try{if(-not $child.HasExited){$child.Kill();$null=$child.WaitForExit(5000)}}finally{$child.Dispose()}}
}
