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
if(-not ('DocViewOwnedProbeProcessTimes' -as [type])){
    Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
public static class DocViewOwnedProbeProcessTimes {
    [DllImport("kernel32.dll", SetLastError=true)]
    private static extern bool GetProcessTimes(IntPtr process, out long creation, out long exit, out long kernel, out long user);
    [DllImport("kernel32.dll", SetLastError=true)]
    private static extern Microsoft.Win32.SafeHandles.SafeWaitHandle OpenProcess(int access, bool inherit, int id);
    public sealed class Identity : IDisposable {
        private readonly Microsoft.Win32.SafeHandles.SafeWaitHandle handle;
        public Identity(int id) {
            // Query-only rights suffice for identity; Process.Handle asks for all access and fails
            // for the restricted Windows console host even when creation/exit times are readable.
            handle = OpenProcess(0x1000, false, id);
            if (handle.IsInvalid) { int error=Marshal.GetLastWin32Error(); handle.Dispose(); throw new Win32Exception(error); }
        }
        public long[] Read() {
        long creation, exit, kernel, user;
        if (!GetProcessTimes(handle.DangerousGetHandle(), out creation, out exit, out kernel, out user)) throw new Win32Exception(Marshal.GetLastWin32Error());
        return new long[] {creation, exit};
        }
        public void Dispose() {handle.Dispose();}
    }
    public static Identity Pin(int id) {return new Identity(id);}
}
'@
}
function Register-Owned([Diagnostics.Process]$candidate,$nativeIdentity=$null){
    if($null -eq $nativeIdentity){$nativeIdentity=[DocViewOwnedProbeProcessTimes]::Pin($candidate.Id)}
    $times=$nativeIdentity.Read()
    $owned[$candidate.Id]=[pscustomobject]@{Id=$candidate.Id;Birth=[DateTime]::FromFileTimeUtc($times[0]);Session=$candidate.SessionId;Process=$candidate;NativeIdentity=$nativeIdentity}
}
function Observe-Descendants {
    $rows=@(Get-CimInstance Win32_Process -Property Name,ProcessId,ParentProcessId,CreationDate,SessionId -OperationTimeoutSec 5)
    do{
        $added=$false
        foreach($row in $rows){
            if($row.SessionId -ne $session -or $owned.ContainsKey([int]$row.ProcessId) -or -not $owned.ContainsKey([int]$row.ParentProcessId)){continue}
            $parent=$owned[[int]$row.ParentProcessId]
            if($null -eq $row.CreationDate){throw 'OwnBirthUnavailable'}
            $birth=$row.CreationDate.ToUniversalTime()
            if($birth -lt $parent.Birth){continue}
            try{$parentTimes=$parent.NativeIdentity.Read()}catch{continue}
            if($parentTimes[1] -ne 0 -and $birth -gt [DateTime]::FromFileTimeUtc($parentTimes[1])){continue}
            try{$candidate=[Diagnostics.Process]::GetProcessById([int]$row.ProcessId)}catch{continue}
            if($candidate){
                $registered=$false;$candidateIdentity=$null
                try{
                    if($candidate.HasExited){continue}
                    # Pin the actual handle and read Windows creation time directly; no PS adapted
                    # StartTime getter or late process enumeration can substitute another PID lifetime.
                    try{$candidateIdentity=[DocViewOwnedProbeProcessTimes]::Pin($candidate.Id);$candidateTimes=$candidateIdentity.Read()}
                    catch{
                        $identityError=$_.Exception
                        $candidate.Refresh();if($candidate.HasExited){continue}
                        $safeIdentityFailure=[ordered]@{Id=$row.ProcessId;Name=$row.Name;Parent=$row.ParentProcessId;Session=$row.SessionId;Type=$candidate.GetType().FullName;ExceptionType=$identityError.GetType().FullName;HResult=$identityError.HResult;InnerType=$null;InnerHResult=$null;NativeCode=$null}
                        if($identityError.InnerException){$safeIdentityFailure.InnerType=$identityError.InnerException.GetType().FullName;$safeIdentityFailure.InnerHResult=$identityError.InnerException.HResult;if($identityError.InnerException -is [ComponentModel.Win32Exception]){$safeIdentityFailure.NativeCode=$identityError.InnerException.NativeErrorCode}}
                        [IO.File]::WriteAllText((Join-Path $EvidenceDirectory 'identity-failure.json'),($safeIdentityFailure|ConvertTo-Json))
                        throw 'OwnCandidateBirthUnavailable'
                    }
                    if($candidateTimes[1] -ne 0){continue}
                    $candidateBirth=[DateTime]::FromFileTimeUtc($candidateTimes[0])
                    if($candidate.SessionId -eq $session -and [Math]::Floor([decimal]$candidateBirth.ToUniversalTime().Ticks/10) -eq [Math]::Floor([decimal]$birth.Ticks/10)){
                        Register-Owned $candidate $candidateIdentity;$registered=$true;$added=$true
                    }
                }finally{if(-not $registered){if($candidateIdentity){$candidateIdentity.Dispose()};$candidate.Dispose()}}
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
            # A failed diagnostic snapshot must never prevent cleanup of already proven owners.
            if($process){try{Observe-Descendants}catch{}}
            foreach($identity in @($owned.Values|Sort-Object Birth -Descending)){
                if($identity.Process.HasExited){continue}
                try{$candidate=[Diagnostics.Process]::GetProcessById($identity.Id)}catch{continue}
                if($candidate){try{
                    $cleanupIdentity=[DocViewOwnedProbeProcessTimes]::Pin($candidate.Id)
                    try{$candidateTimes=$cleanupIdentity.Read()}finally{$cleanupIdentity.Dispose()}
                    if($candidate.SessionId -eq $identity.Session -and [DateTime]::FromFileTimeUtc($candidateTimes[0]).Ticks -eq $identity.Birth.Ticks){$candidate.Kill();$null=$candidate.WaitForExit(5000)}
                }finally{$candidate.Dispose()}}
            }
        }
    }catch{if(-not $failure){$failure='OwnedCleanupUnproven'}}
    finally{if($held){try{$mutex.ReleaseMutex();$released=$true}finally{$mutex.Dispose()}}else{$mutex.Dispose()}}
    $remaining=@($owned.Values|Where-Object {-not $_.Process.HasExited})
    $receipt=[ordered]@{Success=$success;SharedLock=$false;MutexReturned=$released;OwnExitProven=$remaining.Count -eq 0;FailureType=$failure;
        Processes=@($owned.Values|ForEach-Object {[ordered]@{Id=$_.Id;StartTimeUtcTicks=[string]$_.Birth.Ticks;SessionId=$_.Session;Exited=$_.Process.HasExited}})}
    [IO.File]::WriteAllText((Join-Path $EvidenceDirectory 'supervisor.json'),($receipt|ConvertTo-Json -Depth 5))
    foreach($identity in $owned.Values){$identity.NativeIdentity.Dispose();$identity.Process.Dispose()}
}
[pscustomobject]$receipt
