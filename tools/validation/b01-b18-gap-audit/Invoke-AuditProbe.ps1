<#
.SYNOPSIS
Builds pinned actual types and executes constructor/parser observations, with no SQL or delivery.
.DESCRIPTION
Uses a unique Local mutex, finite waits and only its PID/starttime/SessionId descendants.
Receipts and compiler output stay in a private evidence directory. Does not show product windows.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$EvidenceDirectory)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..'))
$guard=Join-Path $root 'tools\validation\workspace-composition\StandLeaseGuard.ps1'
. $guard
$null=New-Item -ItemType Directory -Path $EvidenceDirectory -Force
& (Join-Path $PSScriptRoot 'Collect-AuditInventory.ps1') -EvidenceDirectory $EvidenceDirectory | Out-Null
$mutex=[Threading.Mutex]::new($false,('Local\DocView.Run.'+[Guid]::NewGuid().ToString('N')))
$held=$false;$failure=$null;$returned=$false;$exited=$false
$processes=[Collections.Generic.List[object]]::new()
function Invoke-Owned([string]$file,[string[]]$arguments,[string]$name,[int]$seconds){
    if(@($arguments|Where-Object {$_ -match '"'}).Count){throw 'Argument contains unsupported quote'}
    $quoted=@($arguments|ForEach-Object {'"'+$_+'"'})
    $start=[Diagnostics.ProcessStartInfo]::new($file,($quoted -join ' '))
    $start.WorkingDirectory=$root;$start.UseShellExecute=$false;$start.CreateNoWindow=$true
    $start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
    $process=[Diagnostics.Process]::new();$process.StartInfo=$start;$null=$process.Start()
    $stdout=$process.StandardOutput.ReadToEndAsync();$stderr=$process.StandardError.ReadToEndAsync()
    $identity=[pscustomobject]@{Kind=$name;Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks;
        SessionId=$process.SessionId;Executable=$process.Path;Process=$process;Exited=$false;ExitCode=$null}
    $processes.Add($identity)
    $deadline=[DateTime]::UtcNow.AddSeconds($seconds)
    while(-not $process.WaitForExit(1000)){if([DateTime]::UtcNow -ge $deadline){throw 'OwnedDeadlineExceeded'}}
    if(-not $stdout.Wait(5000) -or -not $stderr.Wait(5000)){throw 'OwnedOutputDrainDeadlineExceeded'}
    [IO.File]::WriteAllText((Join-Path $EvidenceDirectory ($name+'.stdout')),$stdout.Result,(New-Object Text.UTF8Encoding($false)))
    [IO.File]::WriteAllText((Join-Path $EvidenceDirectory ($name+'.stderr')),$stderr.Result,(New-Object Text.UTF8Encoding($false)))
    $identity.Exited=$process.HasExited;$identity.ExitCode=$process.ExitCode
    if(-not $identity.Exited -or $process.ExitCode -ne 0){throw ('OwnedCommandFailed:'+ $name)}
}
try{
    $held=$mutex.WaitOne(0)
    if(-not $held){throw 'UniqueInvocationMutexUnavailable'}
    $dotnet=(Get-Command dotnet -CommandType Application).Source
    $project=Join-Path $PSScriptRoot 'Probe\DocView.GapAudit.Probe.csproj'
    Invoke-Owned $dotnet @('build',$project,'-c','Release','--disable-build-servers','-m:1','-nr:false',
        '-p:DocViewSkipPublishedWorkers=true','--verbosity','quiet') 'build' 300
    $probe=Join-Path $PSScriptRoot 'Probe\bin\Release\net10.0-windows\DocView.GapAudit.Probe.exe'
    Invoke-Owned $probe @((Join-Path $EvidenceDirectory 'probe.json')) 'probe' 30
    $remaining=@(Get-DocViewStandProcessFacts)
    if($remaining.Count){throw 'OwnedDescendantsStillLive'}
    $exited=$true
}catch{$failure=$_.Exception.GetType().Name;throw}
finally{
    try{
        # Snapshot ancestry and exact birth time, then independently recheck the actual instance before kill.
        if(-not $exited){
            $rows=@(Get-CimInstance Win32_Process -Property ProcessId,ParentProcessId,CreationDate,SessionId -OperationTimeoutSec 5)
            $own=@{};$own[$PID]=$true;$birth=@{};foreach($row in $rows){$birth[[int]$row.ProcessId]=$row.CreationDate.ToUniversalTime()}
            do{$added=$false;foreach($row in $rows){
                if($row.SessionId -eq [Diagnostics.Process]::GetCurrentProcess().SessionId -and
                    -not $own.ContainsKey([int]$row.ProcessId) -and $own.ContainsKey([int]$row.ParentProcessId) -and
                    $row.CreationDate.ToUniversalTime() -ge $birth[[int]$row.ParentProcessId]){
                    $own[[int]$row.ProcessId]=$true;$added=$true
                }
            }}while($added)
            foreach($row in $rows){
                if($row.ProcessId -eq $PID -or -not $own.ContainsKey([int]$row.ProcessId)){continue}
                $candidate=Get-Process -Id $row.ProcessId -ErrorAction SilentlyContinue
                if($candidate){try{
                    if($candidate.SessionId -eq [Diagnostics.Process]::GetCurrentProcess().SessionId -and
                        [Math]::Floor([decimal]$candidate.StartTime.ToUniversalTime().Ticks / 10) -eq
                            [Math]::Floor([decimal]$row.CreationDate.ToUniversalTime().Ticks / 10)){
                        $candidate.Kill();$null=$candidate.WaitForExit(5000)
                    }
                }finally{$candidate.Dispose()}}
            }
        }
    }catch{if(-not $failure){$failure='CleanupIdentityUnproven'}}
    finally{if($held){try{$mutex.ReleaseMutex();$returned=$true}finally{$mutex.Dispose()}}else{$mutex.Dispose()}}
    try{$remaining=@(Get-DocViewStandProcessFacts);$ownExitProven=$remaining.Count -eq 0}catch{$ownExitProven=$false}
    $receipt=[ordered]@{ProductSource='0c9df0a4fbce1d2b2d5b133edc0ca259cd100c40';SharedLock=$false;MutexReturned=$returned;
        OwnExitProven=$ownExitProven;Commands=@($processes|Select-Object Kind,Id,StartTimeUtcTicks,SessionId,Exited,ExitCode);
        FailureType=$failure;RuntimeScope='Constructor/parser only; no native SQL, GUI, save, print or send'}
    [IO.File]::WriteAllText((Join-Path $EvidenceDirectory 'supervisor.json'),($receipt|ConvertTo-Json -Depth 6),(New-Object Text.UTF8Encoding($false)))
    foreach($identity in $processes){$identity.Process.Dispose()}
}
[pscustomobject]@{Success=$true;OwnExitProven=$receipt.OwnExitProven;MutexReturned=$returned}
