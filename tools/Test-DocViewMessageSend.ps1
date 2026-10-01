<#
.SYNOPSIS
Checks composer validation, mailing-list selection, send/removal and owned shutdown through scoped UIA.
.DESCRIPTION
Runs only in-memory --demo. -MissingRecipient injects loss of synthetic employee 3.
No real messages/SQL writes. Screenshots and action report stay outside Git.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-send-ui-'+[guid]::NewGuid().ToString('N'))),[switch]$MissingRecipient)
$ErrorActionPreference='Stop';Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$exe=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
$arguments=if($MissingRecipient){'--demo --demo-missing-recipient'}else{'--demo'}
$info=[Diagnostics.ProcessStartInfo]::new($exe,$arguments);$info.UseShellExecute=$false
$process=[Diagnostics.Process]::Start($info);$checks=[Collections.Generic.List[string]]::new()
function Wait-For([scriptblock]$Condition,[string]$Failure){$watch=[Diagnostics.Stopwatch]::StartNew();do{if(& $Condition){return};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt 20);throw $Failure}
function Find-Control($Root,[string]$Id){return $Root.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))}
function Act([string]$Action,[string]$Id,[long]$Handle=$script:handle,[string]$Text=''){
    $script:lastAction="$Action $Id"
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $Handle -AutomationId $Id -Text $Text
}
function Open-Send([string]$Document){
    Act 'select' $Document $mainHandle
    Wait-For {(Find-Control $root 'Archive.SendMessage').Current.IsEnabled} 'Send command unavailable';Act 'invoke' 'Archive.SendMessage' $mainHandle
    Wait-For {$null -ne (Find-Control $root 'Send.Window')} 'Composer missing'
    $script:dialog=Find-Control $root 'Send.Window';$script:handle=[long]$dialog.Current.NativeWindowHandle
    Wait-For {(Find-Control $dialog 'Send.Send').Current.IsEnabled} 'Composer not initialized'
}
function Add-List{
    Act 'select' 'Send.List.1';Act 'invoke' 'Send.AddList'
    Wait-For {$null -ne (Find-Control $dialog 'Send.Recipient.2') -and $null -ne (Find-Control $dialog 'Send.Recipient.3') -and (Find-Control $dialog 'Send.Send').Current.IsEnabled} 'List recipients missing'
}
function Close-Send{
    Act 'invoke' 'Send.Close'
    Wait-For {$null -eq (Find-Control $root 'Send.Window') -and (Find-Control $root 'Archive.Refresh').Current.IsEnabled} 'Composer did not drain/refresh'
}
function Screenshot([string]$Name,[long]$Window=$script:handle){$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $Window -OutputPath (Join-Path $ArtifactDirectory $Name)}
try{
    Wait-For {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'Main missing'
    $mainHandle=[long]$process.MainWindowHandle;$root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$mainHandle)
    Wait-For {$null -ne (Find-Control $root 'Document.2')} 'Archive not loaded'
    Open-Send 'Document.2'
    Act 'invoke' 'Send.Find';Wait-For {$null -ne (Find-Control $dialog 'Send.Employee.2')} 'Employee search failed'
    Act 'select' 'Send.Employee.2';Act 'invoke' 'Send.AddEmployee';Add-List
    Act 'invoke' 'Send.CreateList'
    Wait-For {$null -ne (Find-Control $dialog 'Mailing.Editor')} 'Create-list child missing'
    $editor=Find-Control $dialog 'Mailing.Editor';$editorHandle=[long]$editor.Current.NativeWindowHandle
    if($null -eq (Find-Control $editor 'Mailing.Member.2') -or $null -eq (Find-Control $editor 'Mailing.Member.3')){throw 'Checked recipients not passed to new list'}
    Act 'invoke' 'Mailing.Cancel' $editorHandle
    Wait-For {$null -eq (Find-Control $dialog 'Mailing.Editor') -and (Find-Control $dialog 'Send.Send').Current.IsEnabled} 'Child cancel lost composer'
    $checks.Add('employee-search-deduplication-and-create-list-from-checked')
    Act 'set-text' 'Send.Common' $handle '   ';Act 'invoke' 'Send.SendRemove'
    Wait-For {(Find-Control $dialog 'Send.Status').Current.Name -like 'Введите непустой*'} 'Empty send accepted'
    Screenshot 'empty-send-rejected.png';$checks.Add('DIV-001-empty-send-and-remove-rejected')
    Act 'set-text' 'Send.Common' $handle 'Синтетическое сообщение проверки'
    if($MissingRecipient){
        Act 'invoke' 'Send.SendRemove'
        Wait-For {(Find-Control $dialog 'Send.Status').Current.Name -like 'Документ или один из адресатов*'} 'Missing recipient not rejected'
        if(-not (Find-Control $dialog 'Send.Send').Current.IsEnabled){throw 'Known pre-write refusal blocked correction'}
        Screenshot 'missing-recipient-rejected.png';Close-Send
        if($null -eq (Find-Control $root 'Document.2')){throw 'Rejected send removed work'}
        $checks.Add('DIV-003-whole-message-rejected-and-work-preserved')
    }else{
        Act 'invoke' 'Send.Send'
        Wait-For {(Find-Control $dialog 'Send.Status').Current.Name -eq 'Отправка подтверждена: 1.'} 'Send not confirmed'
        if((Find-Control $dialog 'Send.Send').Current.IsEnabled){throw 'Confirmed send can be repeated'}
        Screenshot 'send-confirmed.png';Close-Send
        if($null -eq (Find-Control $root 'Document.2')){throw 'Send-only removed work'}
        Wait-For {([Windows.Automation.SelectionItemPattern](Find-Control $root 'Document.3').GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern)).Current.IsSelected} 'GotoNext did not select captured successor'
        $checks.Add('list-recipients-send-only-confirmed-no-duplicate-and-goto-next')
        Open-Send 'Document.3';Add-List;Act 'set-text' 'Send.Common' $handle 'Синтетическое завершение отправкой';Act 'invoke' 'Send.SendRemove'
        Wait-For {(Find-Control $dialog 'Send.Status').Current.Name -like 'Отправка подтверждена: 1. Документы удалены*'} 'Send-and-remove failed'
        Screenshot 'send-remove-confirmed.png';Close-Send
        if($null -ne (Find-Control $root 'Document.3')){throw 'Root membership survived send-and-remove'}
        Act 'select' 'Folder.1.10' $mainHandle;Wait-For {$null -ne (Find-Control $root 'Document.126')} 'Other folder not loaded'
        if($null -ne (Find-Control $root 'Document.128')){throw 'Root send-and-remove left another placement'}
        $checks.Add('root-send-and-remove-all-placements-after-confirmation')
        Open-Send 'Document.126';Add-List;Act 'invoke' 'Send.CreateList'
        Wait-For {$null -ne (Find-Control $dialog 'Mailing.Editor')} 'Shutdown child missing'
    }
    Act 'close' '' $mainHandle
    if(-not $process.WaitForExit(10000) -or $process.ExitCode -ne 0){throw 'Owner/composer shutdown failed'}
    $checks.Add('owned-composer-shutdown')
    $report=[pscustomobject]@{Scenario='Message composer';Success=$true;Checks=$checks.ToArray();MissingRecipient=[bool]$MissingRecipient;UnexpectedDialogs=@();Artifacts=$ArtifactDirectory}
    $report | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $ArtifactDirectory 'scenario.json') -Encoding UTF8;$report
}catch{Write-Output "Failed after: $script:lastAction";throw}finally{if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()}
