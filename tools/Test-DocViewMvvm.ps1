<#
.SYNOPSIS
Supervised MVVM binding/command GUI: preview navigation, inline validation, folder save and owned shutdown.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-mvvm-ui-'+[guid]::NewGuid().ToString('N'))),[switch]$ScenarioWorker)
$ErrorActionPreference='Stop'
if(-not $ScenarioWorker){& "$PSScriptRoot\Invoke-DocViewUiScenario.ps1" -ScriptPath $PSCommandPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds 200 -StepTimeoutSeconds 35;return}
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
. "$PSScriptRoot\Write-DocViewUiScenarioState.ps1"
$null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
$exe=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
$info=[Diagnostics.ProcessStartInfo]::new($exe,'--demo');$info.UseShellExecute=$false
$info.EnvironmentVariables['DOCVIEW_LOG_DIRECTORY']=Join-Path $ArtifactDirectory 'logs'
$info.EnvironmentVariables['DOCVIEW_ENVIRONMENT']='Development'
$process=[Diagnostics.Process]::Start($info);$null=$process.Handle
Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-process.json') ([pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks})
$script:version=0;$script:handle=0;$checks=[Collections.Generic.List[string]]::new();$script:root=$null
function Step([string]$Action){$script:version++;Write-Host "GUI MVVM: $Action";Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'state.json') ([pscustomobject]@{Version=$script:version;LastAction=$Action;ExpectedState=$Action;WindowHandle=$script:handle})}
function Find($Scope,[string]$Id){if($null -eq $Scope){return $null};$Scope.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))}
function Wait([scriptblock]$Condition,[string]$Expected){Step $Expected;$watch=[Diagnostics.Stopwatch]::StartNew();do{if(& $Condition){return};if($process.HasExited){throw 'Application exited unexpectedly'};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt 25);throw $Expected}
function Act([string]$Action,[string]$Id,[long]$Window=$script:handle){Step "$Action $Id";$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $Window -AutomationId $Id -TimeoutSeconds 8}
function Text([string]$Id,[string]$Value,[long]$Window=$script:handle){Step "set-text $Id";$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action set-text -ProcessId $process.Id -WindowHandle $Window -AutomationId $Id -Text $Value -TimeoutSeconds 8}
function Snapshot([string]$Name,[long]$Window=$script:handle){Step "checkpoint $Name";$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $Window -OutputPath (Join-Path $ArtifactDirectory ($Name+'.png')) -TimeoutSeconds 5}
function FindOwnedPopupItem([string]$Id){
    $condition=[Windows.Automation.AndCondition]::new([Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$process.Id),[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))
    [Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Descendants,$condition)
}
try{
    Wait {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'owned maximized main window created'
    $script:handle=[long]$process.MainWindowHandle;$script:root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$handle)
    Wait {$null -ne (Find $root 'Document.1') -and (Find $root 'Archive.Refresh').Current.IsEnabled} 'initial work page ready'
    Act 'select' 'Document.1';Wait {(Find $root 'Preview.Next').Current.IsEnabled} 'portable preview commands bound'
    if((Find $root 'Preview.Previous').Current.IsEnabled){throw 'Previous enabled on first page'}
    Text 'Preview.PageNumber' '2';Act 'invoke' 'Preview.Go'
    Wait {(Find $root 'Preview.Status').Current.Name -match 'Страница 2 из 3'} 'bound page input navigates to page two'
    Text 'Preview.PageNumber' '0';Act 'invoke' 'Preview.Go';Wait {(Find $root 'Preview.Status').Current.Name -match 'от 1 до 3'} 'invalid bound page keeps image with inline validation'
    Act 'invoke' 'Preview.Last';Wait {(Find $root 'Preview.Status').Current.Name -match 'Страница 3 из 3'} 'last-page command completes'
    if((Find $root 'Preview.Next').Current.IsEnabled){throw 'Next enabled on last page'}
    Snapshot 'preview-mvvm';$checks.Add('preview-input-validation-page-bounds-and-commands')
    Act 'select' 'Folder.1.0';Wait {(Find $root 'Archive.Refresh').Current.IsEnabled} 'own root ready'
    Step 'open owned folder context menu with native Shift+F10'
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action key -ProcessId $process.Id -WindowHandle $handle -AutomationId 'Folder.1.0' -Key 'SHIFT+F10' -TimeoutSeconds 8
    Wait {$null -ne (FindOwnedPopupItem 'Folder.Create')} 'folder command popup visible'
    Step 'invoke owned Folder.Create command';(FindOwnedPopupItem 'Folder.Create').GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    Wait {$null -ne (Find $root 'FolderCreate.Window')} 'bound folder editor opened'
    $dialog=Find $root 'FolderCreate.Window';$dialogHandle=[long]$dialog.Current.NativeWindowHandle
    Text 'FolderCreate.Name' ' ' $dialogHandle;Act 'invoke' 'FolderCreate.Save' $dialogHandle
    Wait {(Find $dialog 'FolderCreate.Status').Current.Name -match 'Введите название'} 'folder validation is visible through binding'
    Text 'FolderCreate.Name' 'MVVM GUI folder' $dialogHandle;Snapshot 'folder-mvvm' $dialogHandle;Act 'invoke' 'FolderCreate.Save' $dialogHandle
    Wait {$null -eq (Find $root 'FolderCreate.Window') -and (Find $root 'Archive.Refresh').Current.IsEnabled} 'confirmed folder editor closes and owner reconciles'
    $created=Find $root 'Folder.1.12'
    if($null -eq $created -or -not $created.Current.Name.StartsWith('MVVM GUI folder')){throw 'Confirmed folder missing from tree'}
    if(-not $created.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected){throw 'Created folder selection missing'}
    $checks.Add('folder-draft-validation-save-completion-and-reconciliation')
    Act 'close' '';Wait {$process.HasExited} 'actual process exits after command and model drain'
    if($process.ExitCode -ne 0){throw ('Unexpected application exit code '+$process.ExitCode)};$checks.Add('actual-process-exit-zero')
    $records=@(Get-ChildItem -LiteralPath (Join-Path $ArtifactDirectory 'logs') -Filter '*.jsonl' -Recurse|ForEach-Object{Get-Content -LiteralPath $_.FullName -Encoding UTF8|ForEach-Object{$_|ConvertFrom-Json}})
    if($records|Where-Object{$_.Level -in @('Error','Fatal')}){throw 'Unexpected error/fatal in command lifetime'};$checks.Add('no-unexpected-error-or-fatal')
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$true;Checks=$checks;UnexpectedDialogs=0;VisualPercentageMeasured=$false;ProductionParity=$false})
}catch{
    $failure=$_;if($handle -and -not $process.HasExited){try{Snapshot 'failure'}catch{}}
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$false;Checks=$checks;Failure=[string]$failure});throw $failure
}finally{if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()}
