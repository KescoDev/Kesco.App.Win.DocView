<#
.SYNOPSIS
Runs the SQL-backed PDF/TIFF preview workflow using semantic UI Automation.
.DESCRIPTION
Requires Initialize-DocViewStand and Initialize-DocViewImages. Owns its window,
captures only that window, records each checkpoint, and verifies worker shutdown.
No SQL writes or source-file modifications. Artifacts stay outside Git.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path ([IO.Path]::GetTempPath()) ('docview-preview-ui-'+[guid]::NewGuid().ToString('N'))),
      [string]$Executable=(Join-Path $PSScriptRoot '..\src\DocView.Presentation.Wpf\bin\Debug\net10.0-windows\DocView.Presentation.Wpf.exe'))
$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$connection=New-Object System.Data.SqlClient.SqlConnection 'Server=localhost;Database=Документы;Integrated Security=true;Connect Timeout=5'
$items=@{}
try{
    $connection.Open();$cmd=$connection.CreateCommand();$cmd.CommandTimeout=10
    $cmd.CommandText="SELECT d.НомерДокумента,w.КодДокументаВРаботе FROM dbo.vwДокументы d JOIN dbo.vwДокументыВРаботе w ON w.КодДокумента=d.КодДокумента WHERE d.НомерДокумента BETWEEN 'DV-TEST-120' AND 'DV-TEST-125' AND d.Описание LIKE N'DOCVIEW-TEST-v1:%'"
    $reader=$cmd.ExecuteReader();while($reader.Read()){$items[$reader.GetString(0)]=$reader.GetInt32(1)};$reader.Close()
}finally{$connection.Dispose()}
if($items.Count -ne 6){throw 'Expected six synthetic image documents.'}
$start=[Diagnostics.ProcessStartInfo]::new([IO.Path]::GetFullPath($Executable))
$start.UseShellExecute=$false
$process=[Diagnostics.Process]::Start($start)
$checks=[Collections.Generic.List[string]]::new();$workers=@()
function Wait-Condition([scriptblock]$Condition,[string]$Failure){
    $timer=[Diagnostics.Stopwatch]::StartNew()
    do{if(&$Condition){return};Start-Sleep -Milliseconds 80}while($timer.Elapsed.TotalSeconds -lt 20)
    throw $Failure
}
function Get-Control([string]$Id){return $script:root.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))}
function Status { $control=Get-Control 'Preview.Status';if($control){return $control.Current.Name};return '' }
function Select-Document([string]$Number){$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action select -ProcessId $process.Id -AutomationId ('Document.'+$items[$Number])}
function Invoke-Action([string]$Id){$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action invoke -ProcessId $process.Id -AutomationId $Id}
function Capture([string]$Name){$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -OutputPath (Join-Path $ArtifactDirectory ($Name+'.png'));$checks.Add($Name)}
try{
    Wait-Condition {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'Window did not appear.'
    $script:root=[Windows.Automation.AutomationElement]::FromHandle($process.MainWindowHandle)
    Wait-Condition {$null -ne (Get-Control ('Document.'+$items['DV-TEST-125']))} 'Work grid did not load.'
    Select-Document 'DV-TEST-125'
    Wait-Condition {(Status) -like 'Страница 1 из 3*'} 'PDF first page did not render.'
    if((Get-Control 'Preview.Previous').Current.IsEnabled){throw 'Previous page enabled on page one.'}
    Capture 'pdf-page-one'
    Invoke-Action 'Preview.Next';Wait-Condition {(Status) -like 'Страница 2 из 3*'} 'PDF next page failed.'
    Invoke-Action 'Preview.Rotate';Wait-Condition {(Status) -like '*1600 × 1200'} 'Rotation did not swap dimensions.'
    Capture 'pdf-page-two-rotated'
    Invoke-Action 'Preview.ZoomIn';Wait-Condition {(Status) -like '*2000 × 1500'} 'Zoom did not request a larger rendition.'
    Capture 'pdf-zoom'
    Select-Document 'DV-TEST-124';Wait-Condition {(Status) -like 'Страница 1 из 3*1200 × 1600'} 'Color TIFF did not render/reset view rotation.'
    Capture 'tiff-color'
    Invoke-Action 'Preview.Next';Wait-Condition {(Status) -like 'Страница 2 из 3*'} 'TIFF second page failed.'
    Select-Document 'DV-TEST-123';Wait-Condition {(Status) -like 'Страница 1 из 2*'} 'Bilevel TIFF failed.'
    Capture 'tiff-bilevel'
    Select-Document 'DV-TEST-122';Wait-Condition {(Status) -like '*1066 × 1600'} 'Large TIFF failed.'
    Capture 'tiff-large'
    Select-Document 'DV-TEST-120';Wait-Condition {(Status) -like '*повреждён*'} 'Damaged file did not show a readable error.'
    if((Get-Control 'Preview.Next').Current.IsEnabled){throw 'Failed preview retained page navigation.'}
    Capture 'damaged-file'
    Select-Document 'DV-TEST-125';Wait-Condition {(Status) -like 'Страница 1 из 3*'} 'Preview did not recover after a damaged file.'
    Capture 'recovered-pdf'
    $workers=@(Get-CimInstance Win32_Process -Filter ('ParentProcessId='+$process.Id) | Where-Object Name -eq 'DocView.Imaging.Worker.exe' | Select-Object -ExpandProperty ProcessId)
    if($workers.Count -ne 1){throw 'Expected one bounded decoder process.'}
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action close -ProcessId $process.Id
    if(-not $process.WaitForExit(10000) -or $process.ExitCode -ne 0){throw 'Normal shutdown failed.'}
    foreach($workerId in $workers){if(Get-Process -Id $workerId -ErrorAction SilentlyContinue){throw 'Decoder survived application shutdown.'}}
    $checks.Add('owned-worker-shutdown')
    $result=[pscustomobject]@{Scenario='SQL PDF/TIFF main-image preview';Success=$true;Checks=$checks.ToArray();Artifacts=$ArtifactDirectory;UnexpectedDialogs=@()}
    $result|ConvertTo-Json -Depth 4|Set-Content -LiteralPath (Join-Path $ArtifactDirectory 'scenario.json') -Encoding UTF8
    $result
}finally{if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()}
