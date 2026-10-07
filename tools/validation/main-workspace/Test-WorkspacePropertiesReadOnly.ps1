<#
.SYNOPSIS
Read-only existing synthetic SQL guard and Properties menu/toolbar admission, cancel and reopen.
.DESCRIPTION
Uses the existing fixture's exact guard. Performs SELECT only; never reseeds, edits properties or relaxes rights.
The independent supervisor bounds the worker; guard and unchanged-card comparison remain outside UI assertions.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArtifactDirectory,[switch]$ScenarioWorker)
$ErrorActionPreference='Stop'
$tools=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
if(-not $ScenarioWorker){& "$tools\Invoke-DocViewUiScenario.ps1" -ScriptPath $PSCommandPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds 240 -StepTimeoutSeconds 35;return}
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
. "$tools\Write-DocViewUiScenarioState.ps1"
$null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
$script:process=$null;$script:handle=0;$script:version=0;$connection=$null;$checks=[Collections.Generic.List[string]]::new();$children=[Collections.Generic.List[Diagnostics.Process]]::new()
function Step([string]$name){$script:version++;Write-Host $name;Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'state.json') ([pscustomobject]@{Version=$version;LastAction=$name;ExpectedState=$name;WindowHandle=$handle})}
function Query([string]$sql,$parameters=@{}){
 $command=$connection.CreateCommand();$command.CommandTimeout=10;$command.CommandText=$sql
 try{foreach($key in $parameters.Keys){$null=$command.Parameters.AddWithValue($key,$parameters[$key])};$table=[Data.DataTable]::new();$reader=$command.ExecuteReader();try{$table.Load($reader)}finally{$reader.Dispose()};return ,$table}finally{$command.Dispose()}
}
function Find([string]$id,$scope=$script:root){if($null -eq $scope){return $null};$scope.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$id))}
function Wait([scriptblock]$condition,[string]$expected){Step $expected;$watch=[Diagnostics.Stopwatch]::StartNew();do{if(& $condition){return};if($process -and $process.HasExited){throw 'Owned application exited unexpectedly'};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt 25);throw $expected}
function Act([string]$action,[string]$id,[long]$window=$script:handle){Step "$action $id";$null=& "$tools\Invoke-DocViewUi.ps1" -Action $action -ProcessId $process.Id -WindowHandle $window -AutomationId $id -TimeoutSeconds 8}
function Capture([string]$name,[long]$window=$script:handle){Step "checkpoint $name";$null=& "$tools\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $window -OutputPath (Join-Path $ArtifactDirectory ($name+'.png')) -TimeoutSeconds 8}
function Menu([string]$id){
 Act 'focus' 'Menu.Document';(Find 'Menu.Document').GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
 Wait {$item=Find $id;$item -and -not $item.Current.IsOffscreen} "visible menu $id"
 if(-not (Find $id).Current.IsEnabled){throw "Disabled menu $id"};(Find $id).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
}
function CloseProperties{
 $dialog=Find 'Properties.Window';Act 'invoke' 'Properties.Close' ([long]$dialog.Current.NativeWindowHandle)
 Wait {$null -eq (Find 'Properties.Window') -and (Find 'Archive.Refresh').Current.IsEnabled} 'property owner drained'
}
try{
 Step 'exact read-only existing synthetic SQL guard'
 $connection=[Data.SqlClient.SqlConnection]::new('Server=localhost;Database=Документы;Integrated Security=true;Connect Timeout=5;ConnectRetryCount=0;Application Name=DocView.WorkspaceReadOnlyGui');$connection.Open()
 $guard=Query @'
SELECT CASE WHEN CONVERT(nvarchar(128),SERVERPROPERTY('MachineName'))=@Machine
AND CONVERT(nvarchar(128),SERVERPROPERTY('Edition')) LIKE '%Developer%'
AND (SELECT COUNT(*) FROM dbo.Документы)=140
AND NOT EXISTS(SELECT 1 FROM dbo.Документы WHERE Описание NOT LIKE N'DOCVIEW-TEST-v1:%')
AND EXISTS(SELECT 1 FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID() AND Login IN('docview.test.operator','docview.test.admin') AND Примечания='DOCVIEW-TEST-v1')
THEN 1 ELSE 0 END AS Allowed
'@ @{Machine=$env:COMPUTERNAME}
 if([int]$guard.Rows[0].Allowed -ne 1){throw 'Existing synthetic SQL guard refused this session'}
 Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'guard.json') ([pscustomobject]@{Allowed=$true;ReadOnly=$true;GuardModified=$false})
 $fixture=Query "SELECT w.КодДокументаВРаботе AS WorkId FROM dbo.Документы d JOIN dbo.ДокументыВРаботе w ON w.КодДокумента=d.КодДокумента AND w.КодСотрудника=(SELECT КодСотрудника FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID()) AND w.КодПапкиДокументов IS NULL WHERE d.КодДокумента=125 AND d.НомерДокумента='DV-TEST-125'"
 if($fixture.Rows.Count -ne 1){throw 'Existing document fixture unavailable'};$row='Document.'+[int]$fixture.Rows[0].WorkId
 $snapshotSql='SELECT * FROM dbo.Документы WHERE КодДокумента=125'
 $before=Query $snapshotSql
 $exe=[IO.Path]::GetFullPath((Join-Path $tools '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
 $start=[Diagnostics.ProcessStartInfo]::new($exe);$start.UseShellExecute=$false
 $start.EnvironmentVariables['DOCVIEW_SQL_AUTH']='Windows';$start.EnvironmentVariables['DOCVIEW_SQL_SERVER']='localhost';$start.EnvironmentVariables['DOCVIEW_ENVIRONMENT']='Development';$start.EnvironmentVariables['DOCVIEW_LOG_DIRECTORY']=Join-Path $ArtifactDirectory 'logs'
 $start.EnvironmentVariables.Remove('DOCVIEW_WEB_FORM_FALLBACK');$start.EnvironmentVariables.Remove('DOCVIEW_WEB_ALLOWED_ORIGINS')
 Step 'launch own read-only SQL-backed workspace';$script:process=[Diagnostics.Process]::Start($start);$null=$process.Handle
 Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-process.json') ([pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks})
 Wait {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'owned SQL main HWND'
 $script:handle=[long]$process.MainWindowHandle;$script:root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$handle)
 Wait {$null -ne (Find $row) -and (Find 'Archive.Refresh').Current.IsEnabled} 'initial SQL workspace ready'
 if((Find 'Toolbar.Properties').Current.IsEnabled){throw 'Empty card enabled properties'}
 Act 'select' $row;Wait {(Find 'Toolbar.Properties').Current.IsEnabled -and (Find 'Preview.Status').Current.Name -match '^Страница 1 из 3'} 'current SQL selection and properties ready'
 Step 'capture actual owned native decoder identities'
 foreach($entry in @(Get-CimInstance Win32_Process -Filter ('ParentProcessId='+$process.Id))){if($entry.Name -eq 'DocView.Imaging.Worker.exe'){$child=[Diagnostics.Process]::GetProcessById([int]$entry.ProcessId);$null=$child.Handle;$children.Add($child)}}
 if($children.Count -ne 1){throw 'Expected one actual owned decoder'}
 $signature=Find 'Signatures.Panel';if($null -eq $signature){throw 'Existing SQL signature surface missing'}
 $signature.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
 Wait {$null -ne (Find 'Signatures.Rows') -and (Find 'Signatures.Reload').Current.IsEnabled} 'existing signature list composed';Capture '00-signatures-readonly'
 $signature.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse()
 Wait {(Find 'Preview.Edit').Current.IsEnabled} 'existing image edit admission'
 Act 'invoke' 'Preview.Edit';Wait {$null -ne (Find 'Editor.ReturnToPreview') -and (Find 'Editor.RotateRight').Current.IsEnabled} 'actual inline editor ready'
 Capture '00-inline-editor-clean';Act 'invoke' 'Editor.ReturnToPreview';Wait {$null -eq (Find 'Editor.ReturnToPreview') -and (Find 'Preview.Edit').Current.IsEnabled} 'clean editor returns without draft loss or prompt'
 foreach($entry in @(Get-CimInstance Win32_Process -Filter ('ParentProcessId='+$process.Id))){if($entry.Name -eq 'DocView.Imaging.Worker.exe' -and -not @($children|Where-Object {$_.Id -eq [int]$entry.ProcessId}).Count){$child=[Diagnostics.Process]::GetProcessById([int]$entry.ProcessId);$null=$child.Handle;$children.Add($child)}}
 $checks.Add('existing-signature-surface-and-clean-inline-editor-command-readonly')
 Menu 'Menu.Properties';Wait {$null -ne (Find 'Properties.Window')} 'menu opens existing properties'
 $dialog=Find 'Properties.Window';Wait {(Find 'Properties.Edit' $dialog).Current.IsEnabled} 'existing provider permits card actions'
 Capture '01-properties-menu' ([long]$dialog.Current.NativeWindowHandle)
 if((Find 'Toolbar.Properties').Current.IsEnabled){throw 'Open card failed conflicting command exclusion'}
 CloseProperties;Wait {(Find 'Toolbar.Properties').Current.IsEnabled} 'cancel restores command readiness'
 Act 'invoke' 'Toolbar.Properties';Wait {$null -ne (Find 'Properties.Window')} 'toolbar opens same current properties'
 $dialog=Find 'Properties.Window';Wait {(Find 'Properties.Edit' $dialog).Current.IsEnabled} 'reopened authorized baseline'
 Capture '02-properties-toolbar' ([long]$dialog.Current.NativeWindowHandle);CloseProperties
 if(-not (Find $row).GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected){throw 'Property cancel lost current selection'}
 $checks.Add('menu-toolbar-current-authorized-card-open-cancel-reopen-preserves-selection')
 Act 'focus' 'Menu.View';(Find 'Menu.View').GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand();(Find 'Menu.ClearSelection').GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
 Wait {-not (Find 'Toolbar.Properties').Current.IsEnabled} 'cleared card disables shared property command'
 Act 'close' '';Step 'normal owned SQL root exit'
 if(-not $process.WaitForExit(15000) -or $process.ExitCode -ne 0){throw 'Read-only SQL workspace failed normal exit'}
 foreach($child in $children){if(-not $child.WaitForExit(5000) -or $child.ExitCode -ne 0){throw 'Owned native decoder did not exit normally'}}
 $after=Query $snapshotSql
 foreach($column in $before.Columns){if(-not [Collections.StructuralComparisons]::StructuralEqualityComparer.Equals($before.Rows[0][$column.ColumnName],$after.Rows[0][$column.ColumnName])){throw 'Read-only properties changed document row'}}
 $checks.Add('exact-existing-guard-admitted-no-reseed-no-metadata-change-native-zero-exit')
 Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$true;Checks=$checks;NativeExitCode=[int]$process.ExitCode;WorkerExitCodes=@($children|ForEach-Object {$_.ExitCode});Guard='ADMITTED';ReadOnly=$true})
}catch{
 $failure=$_;if($process -and -not $process.HasExited -and $handle){try{Capture 'failure';$null=& "$tools\Invoke-DocViewUi.ps1" -Action inspect -ProcessId $process.Id -WindowHandle $handle -TimeoutSeconds 3|ConvertTo-Json -Depth 8|Set-Content -Encoding UTF8 (Join-Path $ArtifactDirectory 'failure-tree.json')}catch{}}
 Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$false;Checks=$checks;Failure=[string]$failure});throw $failure
}finally{foreach($child in $children){$child.Dispose()};if($process){if(-not $process.HasExited){& taskkill.exe /PID $process.Id /T /F|Out-Null};$process.Dispose()};if($connection){$connection.Dispose()}}
