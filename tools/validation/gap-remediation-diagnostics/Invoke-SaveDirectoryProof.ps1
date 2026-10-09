<# Runs the actual Save directory HWND proof with unique invocation ownership and finite cleanup. #>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$EvidenceDirectory,[Parameter(Mandatory)][string]$WorkerExecutable,[string]$ProofExecutable)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..'))
$probe=Join-Path $PSScriptRoot 'SaveDirectoryProof\bin\Debug\net10.0-windows\DocView.SaveDirectory.Proof.exe'
if($ProofExecutable){$probe=[IO.Path]::GetFullPath($ProofExecutable)}
$null=New-Item -ItemType Directory -Path $EvidenceDirectory -Force
$owned=@{};$process=$null;$failure=$null;$held=$false;$released=$false;$success=$false
$session=[Diagnostics.Process]::GetCurrentProcess().SessionId
$mutex=[Threading.Mutex]::new($false,('Local\DocView.Run.'+[Guid]::NewGuid().ToString('N')))
function Register-Owned([Diagnostics.Process]$candidate){
    $null=$candidate.Handle
    $owned[$candidate.Id]=[pscustomobject]@{Id=$candidate.Id;Birth=$candidate.StartTime.ToUniversalTime();Session=$candidate.SessionId;Process=$candidate}
}
function Observe-Descendants {
    $rows=@(Get-CimInstance Win32_Process -Property ProcessId,ParentProcessId,CreationDate,SessionId -OperationTimeoutSec 5)
    do{
        $added=$false
        foreach($row in $rows){
            if($row.SessionId -ne $session -or $owned.ContainsKey([int]$row.ProcessId) -or -not $owned.ContainsKey([int]$row.ParentProcessId)){continue}
            $parent=$owned[[int]$row.ParentProcessId]
            if($null -eq $row.CreationDate){throw 'OwnBirthUnavailable'}
            $birth=$row.CreationDate.ToUniversalTime()
            if($birth -lt $parent.Birth -or ($parent.Process.HasExited -and $birth -gt $parent.Process.ExitTime.ToUniversalTime())){continue}
            $candidate=Get-Process -Id $row.ProcessId -ErrorAction SilentlyContinue
            if($candidate){
                if($candidate.SessionId -eq $session -and [Math]::Floor([decimal]$candidate.StartTime.ToUniversalTime().Ticks/10) -eq [Math]::Floor([decimal]$birth.Ticks/10)){
                    Register-Owned $candidate;$added=$true
                }else{$candidate.Dispose()}
            }
        }
    }while($added)
}
try{
    $held=$mutex.WaitOne(0);if(-not $held){throw 'UniqueInvocationMutexUnavailable'}
    if(-not (Test-Path -LiteralPath $probe -PathType Leaf) -or -not (Test-Path -LiteralPath $WorkerExecutable -PathType Leaf)){throw 'ProofOrWorkerMissing'}
    $arguments=@($EvidenceDirectory,$WorkerExecutable)
    if(@($arguments|Where-Object {$_ -match '"'}).Count){throw 'UnsupportedArgumentQuote'}
    $start=[Diagnostics.ProcessStartInfo]::new($probe,(@($arguments|ForEach-Object {'"'+$_+'"'}) -join ' '))
    $start.WorkingDirectory=$root;$start.UseShellExecute=$false;$start.CreateNoWindow=$true
    $start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
    $process=[Diagnostics.Process]::new();$process.StartInfo=$start;$null=$process.Start();Register-Owned $process
    $stdout=$process.StandardOutput.ReadToEndAsync();$stderr=$process.StandardError.ReadToEndAsync()
    $deadline=[DateTime]::UtcNow.AddSeconds(120)
    do{
        Observe-Descendants
        if($process.WaitForExit(500)){break}
        if([DateTime]::UtcNow -gt $deadline){throw 'OwnedProofDeadlineExceeded'}
    }while($true)
    Observe-Descendants
    if(-not $stdout.Wait(5000) -or -not $stderr.Wait(5000)){throw 'OwnedOutputDrainDeadlineExceeded'}
    [IO.File]::WriteAllText((Join-Path $EvidenceDirectory 'proof.stdout'),$stdout.Result)
    [IO.File]::WriteAllText((Join-Path $EvidenceDirectory 'proof.stderr'),$stderr.Result)
    if($process.ExitCode -ne 0){throw 'OwnedProofFailed'}
    if(@($owned.Values|Where-Object {-not $_.Process.HasExited}).Count){throw 'OwnedDescendantsRemain'}
    $success=$true
}catch{$failure=$_.Exception.GetType().Name;throw}
finally{
    try{
        if(-not $success){
            if($process){Observe-Descendants}
            foreach($identity in @($owned.Values|Sort-Object Birth -Descending)){
                if($identity.Process.HasExited){continue}
                $candidate=Get-Process -Id $identity.Id -ErrorAction SilentlyContinue
                if($candidate){try{
                    if($candidate.SessionId -eq $identity.Session -and $candidate.StartTime.ToUniversalTime().Ticks -eq $identity.Birth.Ticks){$candidate.Kill();$null=$candidate.WaitForExit(5000)}
                }finally{$candidate.Dispose()}}
            }
        }
    }catch{if(-not $failure){$failure='OwnedCleanupUnproven'}}
    finally{if($held){try{$mutex.ReleaseMutex();$released=$true}finally{$mutex.Dispose()}}else{$mutex.Dispose()}}
    $remaining=@($owned.Values|Where-Object {-not $_.Process.HasExited})
    $receipt=[ordered]@{Success=$success;SharedLock=$false;MutexReturned=$released;OwnExitProven=$remaining.Count -eq 0;FailureType=$failure;
        Processes=@($owned.Values|ForEach-Object {[ordered]@{Id=$_.Id;StartTimeUtcTicks=[string]$_.Birth.Ticks;SessionId=$_.Session;Exited=$_.Process.HasExited}})}
    [IO.File]::WriteAllText((Join-Path $EvidenceDirectory 'supervisor.json'),($receipt|ConvertTo-Json -Depth 5))
    foreach($identity in $owned.Values){$identity.Process.Dispose()}
}
[pscustomobject]$receipt
