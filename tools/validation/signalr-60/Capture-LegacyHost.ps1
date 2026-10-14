#requires -Version 5.1
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$PackageDirectory,
    [ValidateRange(5,300)][int]$DurationSeconds=180,
    [string]$ProcDumpPath,
    [switch]$FirstChanceAccessViolation
)
$ErrorActionPreference='Stop'
$package=(Resolve-Path -LiteralPath $PackageDirectory).Path
$hostPath=Join-Path $package 'LegacyBrowserHost/DocView.Browser.LegacyHost.exe'
if(-not (Test-Path -LiteralPath $hostPath -PathType Leaf)){throw 'LegacyBrowserHost executable missing from specified package.'}
if(Get-Process -Name procdump,procdump64,procdump64a -ErrorAction SilentlyContinue){throw 'Another ProcDump session is running. Finish it before this capture.'}
$output=Join-Path $package ('logs/signalr-native-'+(Get-Date -Format 'yyyyMMdd-HHmmss')+'-'+[guid]::NewGuid().ToString('N').Substring(0,8))
$null=New-Item -ItemType Directory -Path $output
if(-not $ProcDumpPath){
    $beside=Join-Path $PSScriptRoot 'procdump64.exe'
    $installed=Get-Command procdump64.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if(Test-Path -LiteralPath $beside -PathType Leaf){$ProcDumpPath=$beside}
    elseif($installed){$ProcDumpPath=$installed.Source}
    else {$ProcDumpPath=(Read-Host 'Enter the full path to installed procdump64.exe').Trim().Trim('"')}
}
$ProcDumpPath=(Resolve-Path -LiteralPath $ProcDumpPath).Path
# Use the operator's installed tool; offline capture must not require certificate network checks.
$procDumpHash=(Get-FileHash -LiteralPath $ProcDumpPath -Algorithm SHA256).Hash
if([Console]::IsInputRedirected){throw 'Run in an interactive PowerShell or cmd console: Enter is required to start and stop capture.'}
$null=Read-Host 'Ready. Press ENTER to START capture'
$started=Get-Date
$stopReason='TimeLimit'
$monitors=New-Object 'System.Collections.Generic.List[object]'
$seen=New-Object 'System.Collections.Generic.HashSet[string]'
Write-Host "CAPTURING. Open the form now. Press ENTER again to STOP (automatic limit: $DurationSeconds seconds)."
Write-Host "Output: $output"
Write-Host 'ProcDump accepts the Microsoft Sysinternals EULA. Dumps stay local; do not publish them to Git.'
try {
    while(((Get-Date)-$started).TotalSeconds -lt $DurationSeconds){
        $stopRequested=$false
        while([Console]::KeyAvailable){
            if([Console]::ReadKey($true).Key -eq [ConsoleKey]::Enter){$stopRequested=$true;break}
        }
        if($stopRequested){$stopReason='UserEnter';break}
        foreach($candidate in @(Get-Process -Name 'DocView.Browser.LegacyHost' -ErrorAction SilentlyContinue)){
            try {
                if(-not [string]::Equals($candidate.Path,$hostPath,[StringComparison]::OrdinalIgnoreCase)){continue}
                $key="$($candidate.Id):$($candidate.StartTime.ToUniversalTime().Ticks)"
                if($seen.Contains($key) -or $monitors.Count -ge 4){continue}
                $null=$seen.Add($key)
                $targetId=$candidate.Id
                $targetStart=$candidate.StartTime.ToUniversalTime().Ticks
                $targetRoot=Join-Path $output ('host-'+$targetId)
                $null=New-Item -ItemType Directory -Path $targetRoot
                $triggers=if($FirstChanceAccessViolation){'-e 1 -f C0000005 -t'}else{'-e -t'}
                $arguments='-accepteula -ma -g '+$triggers+' -n 1 '+$targetId+' "'+$targetRoot+'"'
                $monitor=Start-Process -FilePath $ProcDumpPath -ArgumentList $arguments -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $targetRoot 'procdump.txt') -RedirectStandardError (Join-Path $targetRoot 'stderr.txt')
                $null=$monitor.Handle
                $monitors.Add([pscustomobject]@{Process=$monitor;TargetId=$targetId;TargetStart=$targetStart;MonitorStart=$monitor.StartTime.ToUniversalTime().Ticks;Directory=$targetRoot})
                Write-Host "Attached capture to exact package host PID $targetId."
            } catch [System.InvalidOperationException] { } # Host may exit between enumeration and identity read.
            finally {$candidate.Dispose()}
        }
        Start-Sleep -Milliseconds 200
    }
} finally {
    foreach($entry in $monitors){
        $monitor=$entry.Process
        if(-not $monitor.HasExited){
            # Documented graceful cancellation: detach debugger and resume target; never kill the form.
            $cancel=Start-Process -FilePath $ProcDumpPath -ArgumentList ('-cancel '+$entry.TargetId) -WindowStyle Hidden -PassThru
            $null=$cancel.WaitForExit(5000)
            $cancel.Dispose()
            if(-not $monitor.WaitForExit(10000)){Write-Warning "ProcDump PID $($monitor.Id) has not detached yet; inspect its log before closing it."}
        }
        @{TargetPid=$entry.TargetId;TargetStartUtcTicks=$entry.TargetStart;MonitorPid=$monitor.Id;MonitorStartUtcTicks=$entry.MonitorStart;MonitorExited=$monitor.HasExited} |
            ConvertTo-Json | Set-Content -LiteralPath (Join-Path $entry.Directory 'identity.json') -Encoding UTF8
        $monitor.Dispose()
    }
    $eventErrors=@()
    @(Get-WinEvent -FilterHashtable @{LogName='Application';StartTime=$started.AddMinutes(-1);Id=1000,1001,1023,1026} -MaxEvents 100 -ErrorAction SilentlyContinue -ErrorVariable eventErrors |
        Where-Object {$_.Message -match 'DocView.Browser.LegacyHost|DocView.Browser'} |
        Select-Object TimeCreated,Id,ProviderName,Message) | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $output 'windows-events.json') -Encoding UTF8
    @{Package=$package;HostSha256=(Get-FileHash -LiteralPath $hostPath).Hash;ProcDumpPath=$ProcDumpPath;ProcDumpSha256=$procDumpHash;FirstChanceAccessViolation=[bool]$FirstChanceAccessViolation;Started=$started.ToUniversalTime();Finished=(Get-Date).ToUniversalTime();StopReason=$stopReason;ObservedHosts=$monitors.Count;
      Dumps=@(Get-ChildItem -LiteralPath $output -Filter '*.dmp' -Recurse).Count;EventQueryErrors=@($eventErrors | ForEach-Object {$_.Exception.Message})} |
        ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $output 'capture.json') -Encoding UTF8
}
Write-Host "Finished. Copy this folder and the application's logs: $output"
