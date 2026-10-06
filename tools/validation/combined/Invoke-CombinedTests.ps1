<#
.SYNOPSIS
Runs existing combined tests with an owned process, finite deadline and actual native-exit evidence.
.DESCRIPTION
Full mode has no filter. Targeted filters supplement the full run. Raw artifacts remain in a private TEMP directory.
Both documented synthetic SQL/save opt-ins are enabled; no fixture preparation or schema verification is performed.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ArtifactDirectory,
    [ValidatePattern('^[a-zA-Z0-9-]+$')][string]$RunName='combined-full-1',
    [string]$Filter,
    [ValidateRange(300,3600)][int]$DeadlineSeconds=1860
)
$ErrorActionPreference='Stop'
$repository=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..'))
$evidence=[IO.Path]::GetFullPath($ArtifactDirectory)
$temporary=[IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')+'\'
if(-not $evidence.StartsWith($temporary,[StringComparison]::OrdinalIgnoreCase) -or $evidence.Contains('"') -or
    $Filter -match '["\r\n]'){throw 'Use a private TEMP evidence directory and a plain test filter.'}
$null=New-Item -ItemType Directory -Path $evidence -Force
$trxPath=Join-Path $evidence ($RunName+'.trx')
if(Test-Path -LiteralPath $trxPath){throw 'Refusing to overwrite previous test evidence.'}
$info=[Diagnostics.ProcessStartInfo]::new('dotnet')
$info.WorkingDirectory=$repository
$info.UseShellExecute=$false;$info.CreateNoWindow=$true
$info.RedirectStandardOutput=$true;$info.RedirectStandardError=$true
$info.EnvironmentVariables['DOCVIEW_TEST_SQL']='1'
$info.EnvironmentVariables['DOCVIEW_TEST_SAVE_STAND']='1'
$info.Arguments='test tests/DocView.Tests/DocView.Tests.csproj -c Release --no-build --no-restore -v:q --blame-hang-timeout 300s --blame-hang-dump-type mini --logger "trx;LogFileName='+$RunName+'.trx" --results-directory "'+$evidence+'"'
if($Filter){$info.Arguments+=' --filter "'+$Filter+'"'}
$info.Arguments+=' -- RunConfiguration.TreatNoTestsAsError=true RunConfiguration.TestSessionTimeout=1800000'
$process=[Diagnostics.Process]::new();$process.StartInfo=$info
$startedUtc=[DateTime]::UtcNow;$watch=[Diagnostics.Stopwatch]::StartNew();$heartbeat=0
$normal=$false;$nativeExit=$null;$supervisorFailure=$null;$stdout=$null;$stderr=$null;$processStarted=$false
try{
    $null=$process.Start();$processStarted=$true;$null=$process.Handle
    $ticks=$process.StartTime.ToUniversalTime().Ticks
    $stdout=$process.StandardOutput.ReadToEndAsync();$stderr=$process.StandardError.ReadToEndAsync()
    while(-not $process.WaitForExit(1000)){
        if($watch.Elapsed.TotalSeconds -gt $DeadlineSeconds){
            $actual=[Diagnostics.Process]::GetProcessById($process.Id)
            try{
                if($actual.StartTime.ToUniversalTime().Ticks -eq $ticks){
                    & taskkill.exe /PID $process.Id /T /F > $null
                }
            }finally{$actual.Dispose()}
            throw 'Combined test deadline exceeded; forced cleanup is not PASS.'
        }
        if([int]$watch.Elapsed.TotalSeconds -ge $heartbeat+30){
            $heartbeat=[int]$watch.Elapsed.TotalSeconds
            Write-Host ($RunName+' running: '+$heartbeat+'s')
        }
    }
    $nativeExit=[int]$process.ExitCode;$normal=$true
}catch{$supervisorFailure=$_.Exception.GetType().Name}
finally{
    $watch.Stop()
    # Even an unexpected supervisor failure must not leave the owned test tree running.
    if($processStarted -and -not $process.HasExited){
        try{
            $actual=[Diagnostics.Process]::GetProcessById($process.Id)
            try{if($actual.StartTime.ToUniversalTime().Ticks -eq $ticks){& taskkill.exe /PID $process.Id /T /F > $null}}
            finally{$actual.Dispose()}
            $null=$process.WaitForExit(5000)
        }catch{$supervisorFailure=$_.Exception.GetType().Name}
    }
    if($processStarted -and $process.HasExited){
        [IO.File]::WriteAllText((Join-Path $evidence ($RunName+'.stdout.txt')),$stdout.GetAwaiter().GetResult(),[Text.UTF8Encoding]::new($false))
        [IO.File]::WriteAllText((Join-Path $evidence ($RunName+'.stderr.txt')),$stderr.GetAwaiter().GetResult(),[Text.UTF8Encoding]::new($false))
    }
    $counters=$null
    if(Test-Path -LiteralPath $trxPath){
        try{
            [xml]$trx=[IO.File]::ReadAllText($trxPath)
            $counters=$trx.SelectSingleNode("//*[local-name()='Counters']")
        }catch{$normal=$false;$supervisorFailure=$_.Exception.GetType().Name}
    }
    $result=[pscustomobject]@{
        Run=$RunName;NativeExitCode=$nativeExit;NormalExit=$normal;SupervisorFailure=$supervisorFailure
        FullUnfiltered=[string]::IsNullOrEmpty($Filter);SqlOptIn=$true;SaveOptIn=$true
        Total=[int]$counters.total;Executed=[int]$counters.executed;Passed=[int]$counters.passed
        Failed=[int]$counters.failed;NotExecuted=[int]$counters.notExecuted
        ElapsedSeconds=[math]::Round($watch.Elapsed.TotalSeconds,2);StartedUtc=$startedUtc.ToString('o')
        FinishedUtc=[DateTime]::UtcNow.ToString('o');Pid=$(if($processStarted){$process.Id}else{$null})
        StartTimeUtcTicks=$(if($processStarted){$ticks}else{$null});Command=$info.Arguments
        SourceSha=(& git -C $repository rev-parse HEAD)
    }
    [IO.File]::WriteAllText((Join-Path $evidence ($RunName+'-supervisor.json')),($result|ConvertTo-Json),[Text.UTF8Encoding]::new($false))
    $process.Dispose()
    $result | Select-Object Run,NativeExitCode,NormalExit,FullUnfiltered,Total,Executed,Passed,Failed,NotExecuted,ElapsedSeconds | ConvertTo-Json -Compress
}
if(-not $normal -or $nativeExit -ne 0 -or $result.Total -le 0 -or $result.Failed -ne 0 -or $result.NotExecuted -ne 0){exit 1}
