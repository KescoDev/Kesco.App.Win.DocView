<#
.SYNOPSIS
Exercises source B08 editor composition and detached values under a finite independent supervisor.
.DESCRIPTION
Touches only its owned demo process. Captures checkpoints outside Git. Source geometry is not matched legacy visual acceptance.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-source-editors-'+[guid]::NewGuid().ToString('N'))),[switch]$ScenarioWorker)
$ErrorActionPreference='Stop'
if(-not $ScenarioWorker){& "$PSScriptRoot\Invoke-DocViewUiScenario.ps1" -ScriptPath $PSCommandPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds 360 -StepTimeoutSeconds 35;return}
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
. "$PSScriptRoot\Write-DocViewUiScenarioState.ps1"
$exe=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
$info=[Diagnostics.ProcessStartInfo]::new($exe,'--demo');$info.UseShellExecute=$false
$process=[Diagnostics.Process]::Start($info);$null=$process.Handle
$null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-process.json') ([pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks})
$checks=[Collections.Generic.List[string]]::new();$steps=[Collections.Generic.List[object]]::new();$script:version=0;$script:handle=0
function State([string]$Expected){$script:version++;Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'state.json') ([pscustomobject]@{Version=$script:version;LastAction=$script:lastAction;ExpectedState=$Expected;WindowHandle=$script:handle})}
function Step([string]$Action){$script:lastAction=$Action;$steps.Add([pscustomobject]@{Utc=[DateTime]::UtcNow.ToString('o');Action=$Action});Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'steps.json') $steps;State $Action;Write-Host "INFO: GUI — $Action"}
function Find($Scope,[string]$Id){if($null -ne $Scope){$Scope.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))}}
function Wait([scriptblock]$Condition,[string]$Expected){State $Expected;$watch=[Diagnostics.Stopwatch]::StartNew();do{if(& $Condition){return};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt 25);throw $Expected}
function Dialog([string]$Id){Wait {$script:dialog=Find $root $Id;$null -ne $dialog -and -not $dialog.Current.IsOffscreen} "Visible editor missing: $Id";$script:handle=[long]$dialog.Current.NativeWindowHandle}
function Act([string]$Action,[string]$Id,[string]$Text=''){Step "$Action $Id";$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $handle -AutomationId $Id -Text $Text -TimeoutSeconds 10}
function Toggle([string]$Id){Step "toggle $Id";(Find $dialog $Id).GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle()}
function On([string]$Id){(Find $dialog $Id).GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -eq [Windows.Automation.ToggleState]::On}
function Value([string]$Id){(Find $dialog $Id).GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value}
function Ready{Dialog 'Found.Window';Wait {(Find $dialog 'Found.Search').Current.IsEnabled} 'Source editor queue pending'}
function Checkpoint([string]$Name){Step "screenshot $Name";$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory ($Name+'.png')) -TimeoutSeconds 5}
function Begin([string]$Name,[int]$Category,[string]$Window){
    Ready;Act 'invoke' 'Found.ClearCriteria';Ready
    Act 'select' "Found.Category.$Category";Ready
    $id='Found.Option.'+$Name;Step "realize condition $Name"
    if($null -eq (Find $dialog $id)){$scroll=(Find $dialog 'Found.Options').GetCurrentPattern([Windows.Automation.ScrollPattern]::Pattern);$scroll.SetScrollPercent(-1,100)}
    Wait {$null -ne (Find $dialog $id)} "Condition missing: $Name";Toggle $id
    if($Window){Dialog $Window}else{Ready}
}
function Edit([string]$Caption,[string]$Window){
    Ready;Step "edit summary $Caption";$summary=Find $dialog 'Found.Summary'
    $buttons=$summary.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::Button))
    $matches=@($buttons|Where-Object {$_.Current.Name.StartsWith($Caption,[StringComparison]::Ordinal)})
    if($matches.Count -ne 1){throw "Expected exactly one summary link: $Caption"};$matches[0].GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke();Dialog $Window
}
function Below([string]$Upper,[string]$Lower){if((Find $dialog $Upper).Current.BoundingRectangle.Bottom -gt (Find $dialog $Lower).Current.BoundingRectangle.Top+2){throw "Source vertical placement differs: $Upper / $Lower"}}
function Cancel([string]$Id){Act 'invoke' $Id;Ready}
try{
    Step 'launch owned source editor simulator';Wait {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'Main missing'
    $script:handle=[long]$process.MainWindowHandle;$mainHandle=$handle;$root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$handle)
    Wait {(Find $root 'Archive.SearchFound').Current.IsEnabled} 'Main not ready';Act 'invoke' 'Archive.SearchFound';Ready
    Begin 'Название' 0 'Found.Text.Window';Act 'set-text' 'Found.Text.Value' '  MÖ-АВ [%]_~  ';Act 'select' 'Found.Text.Prefix';Below 'Found.Text.Value' 'Found.Text.Prefix';Checkpoint '01-literal-text';Act 'invoke' 'Found.Text.OK'
    Edit 'название документа' 'Found.Text.Window';if((Value 'Found.Text.Value') -cne '  MÖ-АВ [%]_~  ' -or -not(Find $dialog 'Found.Text.Prefix').GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected){throw 'Literal title/position did not round trip'};Cancel 'Found.Text.Cancel';$checks.Add('literal-title-and-explicit-prefix')
    Begin 'СтрокаПоиска' 0 'Found.Text.Window';Act 'set-text' 'Found.Text.Value' ' дог 2026-10-01 ';Checkpoint '02-free-text';Act 'invoke' 'Found.Text.OK';Edit 'документ:' 'Found.Text.Window';if((Value 'Found.Text.Value') -cne ' дог 2026-10-01 '){throw 'Free text changed'};Cancel 'Found.Text.Cancel';$checks.Add('free-text-source-help-and-raw-value')
    Begin 'Номер' 0 'Found.Number.Window';Act 'set-text' 'Found.Number.Value' ' АВ-1[%] ';Toggle 'Found.Number.Missing';if((Find $dialog 'Found.Number.Value').Current.IsEnabled){throw 'Missing-number checkbox did not disable retained text'};Below 'Found.Number.Value' 'Found.Number.Missing';Checkpoint '03-number';Act 'invoke' 'Found.Number.OK'
    Edit 'номер документа' 'Found.Number.Window';if(-not(On 'Found.Number.Missing') -or (Value 'Found.Number.Value') -cne ' АВ-1[%] '){throw 'Missing-number state/text lost'};Cancel 'Found.Number.Cancel';$checks.Add('missing-number-state-retains-disabled-literal')
    Begin 'Дата' 0 'Found.Interval.Window';Act 'select' 'Found.Interval.Mode.Equal';Toggle 'Found.Interval.Today.Equal';Checkpoint '04-date-today';Act 'invoke' 'Found.Interval.OK';Edit 'дата документа' 'Found.Interval.Window';if(-not(On 'Found.Interval.Today.Equal') -or (Find $dialog 'Found.Interval.Value.Equal').Current.IsEnabled){throw 'Symbolic Today changed to a literal date'};Cancel 'Found.Interval.Cancel';$checks.Add('date-symbolic-today')
    Begin 'СуммаДокумента' 2 'Found.Interval.Window';Act 'select' 'Found.Interval.Mode.Range';Act 'set-text' 'Found.Interval.Value.Minimum' '10,5';Act 'set-text' 'Found.Interval.Value.Maximum' '20,5';Checkpoint '05-numeric-range';Act 'invoke' 'Found.Interval.OK';Edit 'сумма документа' 'Found.Interval.Window';if((Value 'Found.Interval.Value.Minimum') -ne '10.5' -or (Value 'Found.Interval.Value.Maximum') -ne '20.5'){throw 'Numeric interval did not retain both bounds'};Cancel 'Found.Interval.Cancel';$checks.Add('numeric-range-source-radio-and-bounds')
    Begin 'Описание' 0 'Found.Description.Window';Act 'set-text' 'Found.Description.Input' ' [%]_~ ';Act 'invoke' 'Found.Description.Add';Act 'select' 'Found.Description.And';Below 'Found.Description.Input' 'Found.Description.List';Checkpoint '06-description-list';Act 'invoke' 'Found.Description.OK';Edit 'описание' 'Found.Description.Window';if(-not(Find $dialog 'Found.Description.And').GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected){throw 'Description AND mode lost'};Cancel 'Found.Description.Cancel';$checks.Add('description-list-explicit-add-and-mode')
    Begin 'Image.ТипФайлаИзображения' 1 'Found.Choice.Window';Toggle 'Found.Choice.1';Toggle 'Found.Choice.2';if(-not(On 'Found.Choice.1') -or (On 'Found.Choice.2')){throw 'Empty format selection did not restore the other format'};Checkpoint '07-format';Act 'invoke' 'Found.Choice.OK';Edit 'тип файла какого-либо изображения документа' 'Found.Choice.Window';if(-not(On 'Found.Choice.1') -or (On 'Found.Choice.2')){throw 'Format flags lost'};Cancel 'Found.Choice.Cancel';$checks.Add('format-at-least-one-accessible-toggle')
    Begin 'Image.SpreadOut' 1 '';Edit 'способ отправки изображения документа из архива' 'Found.Choice.Window';$before=On 'Found.Choice.8';Toggle 'Found.Choice.8';Below 'Found.Choice.1' 'Found.Choice.8';Checkpoint '08-transport';Act 'invoke' 'Found.Choice.OK';Edit 'способ отправки изображения документа из архива' 'Found.Choice.Window';if((On 'Found.Choice.8') -eq $before){throw 'Transport edit lost'};Cancel 'Found.Choice.Cancel';$checks.Add('distribution-method-flags')
    foreach($case in @(@('Transaction.ТипФиноперации',4,'тип финоперации'),@('1C.Проведен',7,'перенесен в 1С'))){
        Begin $case[0] $case[1] 'Found.SingleCatalog.Window';Wait {$null -ne (Find $dialog 'Found.SingleCatalog.Item.1') -and (Find $dialog 'Found.SingleCatalog.Items').Current.IsEnabled} 'Single catalog page missing'
        Act 'select' 'Found.SingleCatalog.Item.1';Below 'Found.SingleCatalog.Items' 'Found.SingleCatalog.OK';Checkpoint ('09-single-'+$case[1]);Act 'invoke' 'Found.SingleCatalog.OK';Edit $case[2] 'Found.SingleCatalog.Window';Wait {(Find $dialog 'Found.SingleCatalog.Item.1').GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected} 'Single identity not restored';Cancel 'Found.SingleCatalog.Cancel';$checks.Add('single-directory-'+$case[0])
    }
    Begin 'ПечатнаяФорма' 2 'Found.PrintPicker.Window';Wait {$null -ne (Find $dialog 'Found.PrintPicker.Form.1')} 'Printed forms missing';if((Find $dialog 'Found.PrintPicker.Types').Current.BoundingRectangle.Right -ge (Find $dialog 'Found.PrintPicker.Forms').Current.BoundingRectangle.Left){throw 'Printed form directory columns overlap'}
    Act 'select' 'Found.PrintPicker.Form.1';Checkpoint '10-printed-form-chooser';Act 'invoke' 'Found.PrintPicker.OK';Dialog 'Found.PrintForms.Window';Checkpoint '11-printed-form-list';Act 'invoke' 'Found.PrintForms.OK';Edit 'создана печатная форма' 'Found.PrintForms.Window';Cancel 'Found.PrintForms.Cancel';$checks.Add('printed-form-auto-child-and-detached-selection')
    Begin 'Image.Хранилище' 1 'Found.Storage.Window';Act 'invoke' 'Found.Storage.Choose';Dialog 'Found.StoragePicker.Window';Wait {$null -ne (Find $dialog 'Found.StoragePicker.Node.1')} 'Storage root missing';Act 'select' 'Found.StoragePicker.Node.1';Checkpoint '12-storage-tree';Act 'invoke' 'Found.StoragePicker.OK';Dialog 'Found.Storage.Window';if(-not(On 'Found.Storage.Subnodes')){throw 'Unexpanded parent did not report descendants'};Toggle 'Found.Storage.Subnodes';Checkpoint '13-storage-condition';Act 'invoke' 'Found.Storage.OK';Edit 'оригинал какого-либо изображения документа находится в хранилище' 'Found.Storage.Window';if(On 'Found.Storage.Subnodes'){throw 'Explicit descendant flag lost'};Cancel 'Found.Storage.Cancel';$checks.Add('storage-parent-facts-and-explicit-descendant-toggle')
    Begin 'Document.ChangedBy' 0 'Found.Employees.Window';Act 'select' 'Found.Employees.Every';Act 'invoke' 'Found.Employees.BrowseFirst';Wait {(Find $dialog 'Found.Employees.Status').Current.Name -like '*недоступен*'} 'Deferred external employee chooser failed silently';Below 'Found.Employees.InputFirst' 'Found.Employees.First';Checkpoint '14-employee-list';Act 'invoke' 'Found.Employees.OK';Edit 'документ изменен сотрудником' 'Found.Employees.Window';if(-not(Find $dialog 'Found.Employees.Every').GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected){throw 'Employee AND mode lost'};Cancel 'Found.Employees.Cancel';$checks.Add('employee-list-mode-and-explicit-deferred-external-status')
    Begin 'Message.FromTo' 3 '';Edit 'от кого и кому' 'Found.Employees.Window';Below 'Found.Employees.First' 'Found.Employees.Second';Checkpoint '15-two-employee-lists';Cancel 'Found.Employees.Cancel';$checks.Add('two-independent-employee-list-composition')
    Begin 'ЛицаКонтрагенты' 0 'Found.Persons.Window';Act 'set-text' 'Found.Persons.Input' 'контрагент';Act 'invoke' 'Found.Persons.Find';Wait {(Value 'Found.Persons.Input') -eq ''} 'Unique recent-person Find did not add and clear input';Act 'select' 'Found.Persons.Every';Checkpoint '16-person-list';Act 'invoke' 'Found.Persons.OK';Edit 'лица-контрагенты' 'Found.Persons.Window';if(-not(Find $dialog 'Found.Persons.Every').GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected){throw 'Person AND mode lost'};Cancel 'Found.Persons.Cancel';$checks.Add('recent-person-explicit-selection-and-mode')
    Act 'invoke' 'Found.Close';$script:handle=$mainHandle;Act 'close' '';State 'Owned editor scenario process must exit within 10 seconds'
    if(-not $process.WaitForExit(10000) -or $process.ExitCode -ne 0){throw 'Application failed to close after editor suite'}
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Scenario='B08 source editor families';Success=$true;Checks=$checks;UnexpectedDialogs=@();VisualParity='Source geometry checked; matched legacy baseline pending';Artifacts=$ArtifactDirectory})
}catch{
    $failure=$_;Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Scenario='B08 source editor families';Success=$false;LastAction=$script:lastAction;Error=$failure.Exception.Message;Checks=$checks;Artifacts=$ArtifactDirectory})
    if($handle -and -not $process.HasExited){try{$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory 'failure.png') -TimeoutSeconds 3}catch{}}
    throw $failure
}finally{if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()}
