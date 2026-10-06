<#
.SYNOPSIS
Runs existing GUI checks serially against the combined Release build, with an independent finite parent.
.DESCRIPTION
Evidence remains in a private TEMP directory. Each child must exit normally and publish success.
Only a verified owned child tree may be terminated on deadline. No fixture preparation or schema tools run.
Native and SQL scenarios use the existing guarded stand; screenshots require separate visual inspection.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArtifactDirectory,[string[]]$Only)
$ErrorActionPreference='Stop'
$repository=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..'))
$evidence=[IO.Path]::GetFullPath($ArtifactDirectory)
$temporary=[IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')+'\'
if(-not $evidence.StartsWith($temporary,[StringComparison]::OrdinalIgnoreCase)){throw 'Evidence must remain in private TEMP.'}
$null=New-Item -ItemType Directory -Path $evidence -Force
$release=Join-Path $repository 'src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'
$cases=[Collections.Generic.List[object]]::new()
function Case([string]$Name,[string]$Script,[hashtable]$Parameters=@{},[int]$Deadline=600,[bool]$RequireSuccess=$true){
    $cases.Add([pscustomobject]@{Name=$Name;Script=$Script;Parameters=$Parameters;Deadline=$Deadline;RequireSuccess=$RequireSuccess})
}
Case 'ui-self-test' 'Invoke-DocViewUi.ps1' @{Action='self-test';TimeoutSeconds=60} 90 $false
Case 'state-publication' 'Test-DocViewUiScenarioState.ps1' @{} 60 $false
Case 'migration-plan' 'Test-DocViewMigrationPlan.ps1' @{} 60
Case 'timeout-overall' 'Test-DocViewUiScenarioTimeout.ps1' @{DeadlineKind='Overall'} 90
Case 'timeout-step' 'Test-DocViewUiScenarioTimeout.ps1' @{DeadlineKind='Step'} 90
Case 'shell' 'Test-DocViewShell.ps1' @{Configuration='Release'} 120
Case 'archive-demo' 'Test-DocViewArchive.ps1' @{Configuration='Release'} 180
Case 'archive-sql' 'Test-DocViewArchive.ps1' @{Configuration='Release';SqlStand=$true} 180
Case 'archive-sql-notifications' 'Test-DocViewArchive.ps1' @{Configuration='Release';SqlNotifications=$true} 180
foreach($name in @('Catalog','TypeLookup','SourceEditors','SourceSearch','SavedQueryTree','DocumentWork','FolderCreate','FolderDelete','FolderRename','FolderMove','FolderRules','SharedFolders','Substitution','Properties','MailingLists','MessageRead','Messages','MessageSend','Notifications','WorkBatch','WorkHistory','Mvvm','UiIcons','WorkspaceDisplay','Logging','Content','NativeContent','Editor','EditorConflict','Stamps','Save','SaveRecovery')){
    Case $name ('Test-DocView'+$name+'.ps1')
}
Case 'message-read-automatic' 'Test-DocViewMessageRead.ps1' @{Automatic=$true}
Case 'message-send-missing-recipient' 'Test-DocViewMessageSend.ps1' @{MissingRecipient=$true}
Case 'preview' 'Test-DocViewPreview.ps1' @{Executable=$release} 240
Case 'preview-stress' 'Test-DocViewPreview.ps1' @{Executable=$release;Stress=$true} 300
Case 'save-unc' 'Test-DocViewSave.ps1' @{Unc=$true}
Case 'save-fax-simulator' 'Test-DocViewSave.ps1' @{Fax=$true}
Case 'recovery-close-prompt' 'Test-DocViewSaveRecovery.ps1' @{CloseDuringPrompt='Recovery'}
Case 'recovery-close-root' 'Test-DocViewSaveRecovery.ps1' @{CloseDuringPrompt='Root'}
Case 'recovery-unc' 'Test-DocViewSaveRecovery.ps1' @{Unc=$true}
Case 'stamps-regular-catalog' 'Test-DocViewStamps.ps1' @{RegularCatalog=$true}
Case 'web-selection-http' 'validation\combined\Test-CombinedWebSelection.ps1' @{Transport='http'} 240
Case 'web-selection-stdio' 'validation\combined\Test-CombinedWebSelection.ps1' @{Transport='embedded-stdio'} 240
if($Only){foreach($name in $Only){if($name -notin $cases.Name){throw 'Unknown scenario name.'}}}
$results=[Collections.Generic.List[object]]::new()
foreach($case in $cases){
    if($Only -and $case.Name -notin $Only){continue}
    $directory=Join-Path $evidence $case.Name
    if(Test-Path -LiteralPath $directory){throw 'Refusing to overwrite scenario evidence.'}
    $null=New-Item -ItemType Directory -Path $directory
    $parameters=$case.Parameters.Clone()
    $script=Join-Path $repository ('tools\'+$case.Script)
    $metadata=Get-Command -Name $script
    $scriptHash=(Get-FileHash -LiteralPath $script -Algorithm SHA256).Hash
    if($metadata.Parameters.ContainsKey('ArtifactDirectory')){$parameters.ArtifactDirectory=Join-Path $directory 'artifacts'}
    if($case.Name -eq 'shell'){$parameters.ScreenshotPath=Join-Path $directory 'shell.png'}
    $request=Join-Path $directory 'request.json'
    [IO.File]::WriteAllText($request,([pscustomobject]@{Script=$script;Parameters=$parameters;RequireSuccess=$case.RequireSuccess}|ConvertTo-Json -Depth 5))
    # Structured parameters, encoded script, and literal path prevent shell interpolation of values.
    $literal=$request.Replace("'","''")
    $child="`$ErrorActionPreference='Stop';try{`$r=Get-Content -LiteralPath '$literal' -Raw|ConvertFrom-Json;`$p=@{};foreach(`$v in `$r.Parameters.PSObject.Properties){`$p[`$v.Name]=`$v.Value};`$output=@(& `$r.Script @p);if(`$r.RequireSuccess -and -not @(`$output|Where-Object {`$_.Success -eq `$true}).Count){throw 'Scenario did not publish explicit success.'};`$output|ConvertTo-Json -Depth 8|Set-Content -LiteralPath '$($directory.Replace("'","''"))\completion.json' -Encoding UTF8;exit 0}catch{`$_.Exception.GetType().Name|Set-Content -LiteralPath '$($directory.Replace("'","''"))\failure-type.txt';`$_|Out-String|Write-Error -ErrorAction Continue;exit 1}"
    $info=[Diagnostics.ProcessStartInfo]::new('powershell.exe')
    $info.UseShellExecute=$false;$info.CreateNoWindow=$true;$info.WorkingDirectory=$repository
    $info.RedirectStandardOutput=$true;$info.RedirectStandardError=$true
    $info.Arguments='-NoProfile -NonInteractive -EncodedCommand '+[Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($child))
    $process=[Diagnostics.Process]::new();$process.StartInfo=$info
    $watch=[Diagnostics.Stopwatch]::StartNew();$normal=$false;$nativeExit=$null;$ownedStarted=$false;$ticks=$null
    Write-Host ('GUI start: '+$case.Name)
    try{
        $null=$process.Start();$ownedStarted=$true;$ticks=$process.StartTime.ToUniversalTime().Ticks
        $stdout=$process.StandardOutput.ReadToEndAsync();$stderr=$process.StandardError.ReadToEndAsync()
        while(-not $process.WaitForExit(1000)){if($watch.Elapsed.TotalSeconds -gt $case.Deadline){break}}
        if($process.HasExited){$normal=$true;$nativeExit=[int]$process.ExitCode}
    }finally{
        if($ownedStarted -and -not $process.HasExited){
            $actual=[Diagnostics.Process]::GetProcessById($process.Id)
            try{if($actual.StartTime.ToUniversalTime().Ticks -eq $ticks){& taskkill.exe /PID $process.Id /T /F > $null}}
            finally{$actual.Dispose()}
            $null=$process.WaitForExit(5000)
        }
        if($ownedStarted -and $process.HasExited){
            [IO.File]::WriteAllText((Join-Path $directory 'stdout.txt'),$stdout.GetAwaiter().GetResult())
            [IO.File]::WriteAllText((Join-Path $directory 'stderr.txt'),$stderr.GetAwaiter().GetResult())
        }
        $watch.Stop();$process.Dispose()
    }
    $result=[pscustomobject]@{Name=$case.Name;Script=$case.Script;ScriptSha256=$scriptHash;Parameters=$parameters;NativeExitCode=$nativeExit;NormalExit=$normal;Success=($normal -and $nativeExit -eq 0);ElapsedSeconds=[math]::Round($watch.Elapsed.TotalSeconds,2);DeadlineSeconds=$case.Deadline;StartedUtcTicks=$ticks;SourceSha=(& git -C $repository rev-parse HEAD)}
    $results.Add($result)
    $results|ConvertTo-Json -Depth 8|Set-Content -LiteralPath (Join-Path $evidence 'gui-results.json') -Encoding UTF8
    $result|Select-Object Name,NativeExitCode,NormalExit,Success,ElapsedSeconds|ConvertTo-Json -Compress
}
if(@($results|Where-Object {-not $_.Success}).Count){exit 1}
