<#
.SYNOPSIS
Supervises an opted-in DocView GUI scenario with an independent finite deadline.
.DESCRIPTION
The child scenario accepts -ScenarioWorker and -ArtifactDirectory and records
owned-process.json (Id/StartTimeUtcTicks) immediately after launching its application.
State/steps/result files stay in TEMP. Direct UIA calls may block: the supervisor
owns the worker tree and terminates it on timeout, even when its finally cannot run.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ScriptPath,
    [Parameter(Mandatory)][string]$ArtifactDirectory,
    [ValidateRange(1,3600)][int]$TimeoutSeconds=240,
    [ValidateRange(1,120)][int]$StepTimeoutSeconds=65,
    [string]$Executable
)
$ErrorActionPreference='Stop'
$expectedExe=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.exe'))
if($Executable){
    $candidateExe=[IO.Path]::GetFullPath($Executable)
    $candidateFolder=Get-Item -LiteralPath ([IO.Path]::GetDirectoryName($candidateExe))
    $publishRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\publish'))
    if($candidateFolder.Parent.FullName -ne $publishRoot -or $candidateFolder.Name -notlike 'DocView-win-x64-*' -or
       [IO.Path]::GetFileName($candidateExe) -notin @('DocView.exe','DocView.Presentation.Wpf.exe') -or
       ($candidateFolder.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
       ((Get-Item -LiteralPath $publishRoot).Attributes -band [IO.FileAttributes]::ReparsePoint)) {throw 'Executable is outside the dedicated stand publication scope.'}
    $receiptFile=Join-Path $candidateFolder.FullName 'publish-receipt.json'
    if((Get-Item -LiteralPath $receiptFile).Length -gt 4096){throw 'Invalid publication receipt.'}
    $receipt=Get-Content -LiteralPath $receiptFile -Raw -Encoding UTF8 | ConvertFrom-Json
    $runtimeSupplied=$receipt.MainSelfContained -or ($receipt.PrivateSharedRuntime -and (Test-Path -LiteralPath (Join-Path $candidateFolder.FullName 'Runtime\docview-private-runtime.json') -PathType Leaf))
    if($receipt.RuntimeIdentifier -ne 'win-x64' -or -not $runtimeSupplied -or -not $receipt.MainSingleFile -or
       $receipt.MainExecutable -ne [IO.Path]::GetFileName($candidateExe) -or $receipt.MainBytes -ne (Get-Item -LiteralPath $candidateExe).Length){throw 'Publication receipt does not match the executable.'}
    $expectedExe=$candidateExe
}
$scenarioPath=[IO.Path]::GetFullPath($ScriptPath)
$toolsRoot=[IO.Path]::GetFullPath($PSScriptRoot).TrimEnd('\')+'\'
if(-not $scenarioPath.StartsWith($toolsRoot,[StringComparison]::OrdinalIgnoreCase) -or -not (Test-Path -LiteralPath $scenarioPath -PathType Leaf)){
    throw 'Scenario must be a script inside this checkout tools directory.'
}
$artifactPath=[IO.Path]::GetFullPath($ArtifactDirectory)
if($scenarioPath.Contains('"') -or $artifactPath.Contains('"')){throw 'Invalid path quoting.'}
if((Test-Path -LiteralPath $artifactPath) -and @(Get-ChildItem -LiteralPath $artifactPath -Force).Count -gt 0){throw 'Use a fresh empty scenario artifact directory.'}
$null=New-Item -ItemType Directory -Path $artifactPath -Force
$stdout=Join-Path $artifactPath 'worker.stdout.log'
$stderr=Join-Path $artifactPath 'worker.stderr.log'
$ownedPath=Join-Path $artifactPath 'owned-process.json'
$statePath=Join-Path $artifactPath 'state.json'
$resultPath=Join-Path $artifactPath 'result.json'
$worker=$null;$application=$null;$failure=$null;$outputTask=$null;$errorTask=$null
$watch=[Diagnostics.Stopwatch]::StartNew()
function Read-Json([string]$Path){
    $stream=$null;$reader=$null
    try{
        # Monitoring must never lock the worker out of publishing its next state.
        $stream=[IO.FileStream]::new($Path,[IO.FileMode]::Open,[IO.FileAccess]::Read,([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
        $reader=[IO.StreamReader]::new($stream,[Text.Encoding]::UTF8,$true)
        $reader.ReadToEnd() | ConvertFrom-Json
    }catch{}finally{if($reader){$reader.Dispose()}elseif($stream){$stream.Dispose()}}
}
function Get-OwnedApplication{
    $identity=Read-Json $ownedPath
    if($null -eq $identity){return $null}
    $candidate=Get-Process -Id $identity.Id -ErrorAction SilentlyContinue
    if($null -eq $candidate){return $null}
    try{
        if($candidate.StartTime.ToUniversalTime().Ticks -eq [long]$identity.StartTimeUtcTicks -and $candidate.Path -eq $expectedExe){return $candidate}
    }catch{}
    $candidate.Dispose()
    return $null
}
try{
    $arguments='-NoProfile -ExecutionPolicy Bypass -File "'+$scenarioPath+'" -ScenarioWorker -ArtifactDirectory "'+$artifactPath+'"'
    # Suppress only the helper console. SW_HIDE on the helper startup may be
    # inherited by its WPF child and prevents genuine rendering/normal close.
    $start=[Diagnostics.ProcessStartInfo]::new((Join-Path $PSHOME 'powershell.exe'),$arguments)
    $start.UseShellExecute=$false;$start.CreateNoWindow=$true
    $start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
    $start.EnvironmentVariables['DOCVIEW_TEST_EXECUTABLE']=$expectedExe
    $worker=[Diagnostics.Process]::Start($start)
    # Drain both pipes concurrently so progress output cannot block the scenario.
    $outputTask=$worker.StandardOutput.ReadToEndAsync();$errorTask=$worker.StandardError.ReadToEndAsync()
    $null=$worker.Handle
    $lastAction='';$lastReport=0
    $phase=$null;$stepWatch=[Diagnostics.Stopwatch]::StartNew()
    while(-not $worker.WaitForExit(250)){
        $state=Read-Json $statePath
        if($null -ne $state -and ($state.Version -ne $phase -or $state.LastAction -ne $lastAction)){$phase=$state.Version;$stepWatch.Restart()}
        if($state.LastAction -ne $lastAction -or $watch.Elapsed.TotalSeconds-$lastReport -ge 30){
            $lastAction=$state.LastAction;$lastReport=$watch.Elapsed.TotalSeconds
            Write-Host ("INFO: GUI {0:n1}s — {1}" -f $watch.Elapsed.TotalSeconds,$lastAction)
        }
        if($watch.Elapsed.TotalSeconds -ge $TimeoutSeconds){$failure="Scenario exceeded its $TimeoutSeconds-second overall deadline.";break}
        if($stepWatch.Elapsed.TotalSeconds -ge $StepTimeoutSeconds){$failure="Scenario exceeded its $StepTimeoutSeconds-second step deadline.";break}
    }
    if($null -eq $failure){
        $worker.WaitForExit()
        if($worker.ExitCode -ne 0){$failure="Scenario worker failed with exit code $($worker.ExitCode)."}
        elseif($null -eq (Read-Json $resultPath) -or (Read-Json $resultPath).Success -ne $true){$failure='Scenario ended without an explicit successful result.'}
        else{
            $application=Get-OwnedApplication
            if($null -ne $application){$failure='Scenario reported success but left its application open.'}
        }
    }
    if($null -ne $failure){
        if($application){$application.Dispose();$application=$null}
        $application=Get-OwnedApplication
        $state=Read-Json $statePath
        $applicationHandle=if($application){$application.Refresh();if($state.WindowHandle){[long]$state.WindowHandle}else{[long]$application.MainWindowHandle}}else{0}
        $report=[pscustomobject]@{Scenario=[IO.Path]::GetFileName($scenarioPath);Success=$false;Error=$failure;LastAction=$state.LastAction;ExpectedState=$state.ExpectedState;ElapsedSeconds=$watch.Elapsed.TotalSeconds;WorkerId=$worker.Id;ApplicationId=if($application){$application.Id}else{$null};WindowHandle=$applicationHandle;Responding=if($application){$application.Responding}else{$null};Artifacts=$artifactPath}
        $report | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $artifactPath 'supervisor-failure.json') -Encoding UTF8
        Write-Warning "$failure Last action: $($state.LastAction). Artifacts: $artifactPath"
        if($applicationHandle -ne 0){
            foreach($action in @('screenshot','inspect','close')){
                try{
                    if($action -eq 'screenshot'){$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $application.Id -WindowHandle $applicationHandle -OutputPath (Join-Path $artifactPath 'supervisor-failure.png') -TimeoutSeconds 3}
                    elseif($action -eq 'inspect'){& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action inspect -ProcessId $application.Id -WindowHandle $applicationHandle -TimeoutSeconds 3 | ConvertTo-Json -Depth 8 | Set-Content -Encoding UTF8 (Join-Path $artifactPath 'supervisor-inspect.json')}
                    else{$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action close -ProcessId $application.Id -WindowHandle $applicationHandle -TimeoutSeconds 3}
                }catch{Write-Warning "Bounded $action failed: $($_.Exception.Message)"}
            }
        }
        throw $failure
    }
    Read-Json $resultPath
}finally{
    if($worker){
        if(-not $worker.HasExited){& taskkill.exe /PID $worker.Id /T /F | Out-Null}
        $null=$worker.WaitForExit(5000)
    }
    # Creation-time and executable checks prevent killing a reused PID or an unrelated window.
    if($application){$application.Dispose();$application=$null}
    $application=Get-OwnedApplication
    if($application){try{if(-not $application.HasExited){$application.Kill();$null=$application.WaitForExit(5000)}}finally{$application.Dispose()}}
    foreach($capture in @(@($outputTask,$stdout),@($errorTask,$stderr))){
        if($capture[0]){try{
            if(-not $capture[0].IsCompleted){$null=$capture[0].Wait(3000)}
            if($capture[0].IsCompleted){[IO.File]::WriteAllText($capture[1],$capture[0].GetAwaiter().GetResult(),[Text.UTF8Encoding]::new($false))}
            else{Write-Warning 'Worker diagnostic pipe did not drain within its deadline.'}
        }catch{Write-Warning "Worker diagnostic capture failed: $($_.Exception.Message)"}}
    }
    if($worker){$worker.Dispose()}
}
