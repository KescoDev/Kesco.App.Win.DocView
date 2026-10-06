<#
.SYNOPSIS
Tests the archive window with an explicit synthetic provider or the populated SQL fixture.
.DESCRIPTION
Owns only the launched DocView process. Uses semantic UIA selection/invocation and
window-scoped screenshots. No production data or database writes. Artifacts remain outside Git.
#>
[CmdletBinding()]
param([switch]$SqlStand, [switch]$SqlNotifications, [ValidateSet('Debug','Release')][string]$Configuration='Debug', [string]$ArtifactDirectory = (Join-Path ([IO.Path]::GetTempPath()) ('docview-archive-ui-' + [guid]::NewGuid().ToString('N'))))
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$executable = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..\src\DocView.Presentation.Wpf\bin\$Configuration\net10.0-windows\DocView.Presentation.Wpf.exe"))
$start = [Diagnostics.ProcessStartInfo]::new($executable)
$start.UseShellExecute = $false
$logDirectory=Join-Path $ArtifactDirectory 'logs'
$start.EnvironmentVariables['DOCVIEW_LOG_DIRECTORY']=$logDirectory
$start.EnvironmentVariables['DOCVIEW_ENVIRONMENT']='Development'
if ($SqlNotifications) {
    $SqlStand=$true; $start.Arguments='--sql-notifications'
    $start.EnvironmentVariables['DOCVIEW_NOTIFICATION_LOCAL_IPV4']='127.0.0.1'
    $start.EnvironmentVariables['DOCVIEW_NOTIFICATION_SERVER_IPV4']='127.0.0.1'
}
elseif (-not $SqlStand) { $start.Arguments = '--demo' }
$employeeId=1; $workItemId=1; $documentId=1001; $emptyFolderId=11; $contractsFolderId=10; $contractsStatus='Документы 1–100'
if ($SqlStand) {
    # Test-only fixture discovery; production window still reads through Application/DataAccess.
    $connection=New-Object System.Data.SqlClient.SqlConnection 'Server=localhost;Database=Документы;Integrated Security=true;Connect Timeout=5'
    try {
        $connection.Open(); $command=$connection.CreateCommand(); $command.CommandTimeout=10
        $command.CommandText=@'
SELECT TOP(1) e.КодСотрудника,w.КодДокументаВРаботе,w.КодДокумента,
 (SELECT КодПапкиДокументов FROM dbo.ПапкиДокументов WHERE КодСотрудника=e.КодСотрудника AND ПапкаДокументов='Пустая тестовая папка'),
 (SELECT КодПапкиДокументов FROM dbo.ПапкиДокументов WHERE КодСотрудника=e.КодСотрудника AND ПапкаДокументов='Тестовые договоры')
FROM Инвентаризация.dbo.Сотрудники e JOIN dbo.vwДокументыВРаботеСообщения w ON w.КодСотрудника=e.КодСотрудника
WHERE e.SID=SUSER_SID() AND e.Примечания=N'DOCVIEW-TEST-v1' AND w.КодПапкиДокументов IS NULL
ORDER BY w.Сообщение DESC,w.КодДокументаВРаботе DESC;
'@
        $reader=$command.ExecuteReader()
        if(-not $reader.Read()){throw 'Run Initialize-DocViewStand.ps1 before the populated SQL UI scenario.'}
        $employeeId=$reader.GetInt32(0); $workItemId=$reader.GetInt32(1); $documentId=$reader.GetInt32(2)
        $emptyFolderId=$reader.GetInt32(3); $contractsFolderId=$reader.GetInt32(4); $contractsStatus='Документы 1–10'
        $reader.Close()
        if($SqlNotifications){
            $command.CommandText="SELECT CASE WHEN OBJECT_ID(N'master.dbo.xp_SendIpMessage') IS NULL AND NOT EXISTS(SELECT 1 FROM dbo.РегистрацияРассылки) THEN 1 ELSE 0 END"
            if([int]$command.ExecuteScalar() -ne 1){throw 'Notification GUI guard requires absent native sender and no registration rows.'}
        }
    } finally { $connection.Dispose() }
}
$process = [Diagnostics.Process]::Start($start)
$checks = [Collections.Generic.List[string]]::new()
function Wait-Condition([scriptblock]$Condition, [string]$Failure) {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    do { if (& $Condition) { return }; Start-Sleep -Milliseconds 80 } while ($timer.Elapsed.TotalSeconds -lt 15)
    throw $Failure
}
function Get-Control([string]$AutomationId) {
    $condition = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$AutomationId)
    return $script:root.FindFirst([Windows.Automation.TreeScope]::Descendants,$condition)
}
function Read-Label([string]$AutomationId) {
    $element = Get-Control $AutomationId
    if ($null -eq $element) { return '' }
    return $element.Current.Name
}
try {
    Wait-Condition { $process.Refresh(); $process.MainWindowHandle -ne [IntPtr]::Zero } 'Main window did not appear.'
    $script:root = [Windows.Automation.AutomationElement]::FromHandle($process.MainWindowHandle)
    & {
        Wait-Condition { (Read-Label 'Archive.Status') -eq 'Документы 1–100' } 'First page did not load.'
        $null = & "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action select -ProcessId $process.Id -AutomationId "Document.$workItemId"
        # Source-style layout displays the document card inline; the former metadata tab no longer exists.
        Wait-Condition { (Read-Label 'Archive.DocumentCard') -like "*#$documentId*" } 'Selected document metadata did not load.'
        $checks.Add('first-page-and-document-card')
        $null = & "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -OutputPath (Join-Path $ArtifactDirectory 'document-card.png')
        $null = & "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action invoke -ProcessId $process.Id -AutomationId 'Archive.NextPage'
        Wait-Condition { (Read-Label 'Archive.Status') -like 'Документы 101–125*' } 'Next page did not load.'
        if ((Get-Control 'Archive.NextPage').Current.IsEnabled) { throw 'Next page remained enabled past the last row.' }
        $checks.Add('last-page-boundary')
        $null = & "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action select -ProcessId $process.Id -AutomationId "Folder.$employeeId.$emptyFolderId"
        Wait-Condition { (Read-Label 'Archive.Status') -eq 'В папке нет документов.' } 'Empty folder did not clear the work list.'
        if ((Read-Label 'Archive.DocumentCard') -like "*#$documentId*") { throw 'Previous metadata leaked into the empty folder.' }
        $checks.Add('folder-switch-clears-card')
        $null = & "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action select -ProcessId $process.Id -AutomationId "Folder.$employeeId.$contractsFolderId"
        Wait-Condition { (Read-Label 'Archive.Status') -like ($contractsStatus+'*') } 'Selecting another folder did not reset paging.'
        $checks.Add('folder-navigation-resets-page')
        if (Read-Label 'Archive.Error') { throw 'Archive displayed an unexpected error.' }
    }
    $capture = & "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -OutputPath (Join-Path $ArtifactDirectory 'final.png')
    $null = & "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action close -ProcessId $process.Id
    if (-not $process.WaitForExit(10000)) { throw 'Application did not complete its asynchronous shutdown.' }
    if ($process.ExitCode -ne 0) { throw ('Unexpected exit code: ' + $process.ExitCode) }
    $checks.Add('normal-shutdown')
    if($SqlNotifications){
        $connection=New-Object System.Data.SqlClient.SqlConnection 'Server=localhost;Database=Документы;Integrated Security=true;Connect Timeout=5'
        try{
            $connection.Open();$command=$connection.CreateCommand();$command.CommandText='SELECT COUNT(*) FROM dbo.РегистрацияРассылки'
            if([int]$command.ExecuteScalar() -ne 0){throw 'Unavailable sender produced registration rows.'}
        }finally{$connection.Dispose()}
        $newLogs=@(Get-ChildItem -LiteralPath $logDirectory -Filter '*.jsonl' -Recurse)
        # Status is deliberately redacted. With the guarded absent sender, verify the
        # owned degraded-subscription warning and zero registrations without demanding raw text.
        $records=@($newLogs|ForEach-Object{Get-Content $_.FullName -Encoding UTF8|ForEach-Object{$_|ConvertFrom-Json}})
        $warnings=@($records|Where-Object{$_.Level -eq 'Warning' -and $_.Properties.SourceContext -eq 'DocView.Application.NotificationSubscriptionSession' -and $_.MessageTemplate -eq 'Notification session: {Status}'})
        if($warnings.Count -eq 0 -or @($warnings|Where-Object{$_.Properties.Status -ne '[REDACTED]'}).Count){throw 'Owned degraded subscription warning missing or unredacted.'}
        $checks.Add('native-sender-unavailable-no-registration-and-observed-session')
    }
    [pscustomobject]@{ Scenario = if($SqlStand){'SQL stand archive'}else{'Synthetic archive workflow'}; Success=$true; Checks=$checks.ToArray(); Artifacts=$ArtifactDirectory; UnexpectedDialogs=@() }
}
finally {
    if (-not $process.HasExited) { $process.Kill(); $null=$process.WaitForExit(5000) }
    $process.Dispose()
}
