<#
.SYNOPSIS
Finite synthetic B15-B18 actual WPF window proof under the session-scoped stand guard.
.DESCRIPTION
Borrows the accepted 438ee53 guard unchanged. Local mutex is only for this GUI proof:
no SQL/archive access. The console supervisor borrows the existing browser job and
owns a separate native STA. First failures persist; forced cleanup never becomes PASS.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArtifactDirectory,[switch]$ReviewFixes,[switch]$CompletionNative,[switch]$CompletionNetwork,[switch]$CompletionDevices)
$ErrorActionPreference='Stop'
if(([int]$ReviewFixes.IsPresent+[int]$CompletionNative.IsPresent+[int]$CompletionNetwork.IsPresent+[int]$CompletionDevices.IsPresent) -gt 1){throw 'Select one scoped proof'}
$repository=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..'))
$artifact=[IO.Path]::GetFullPath($ArtifactDirectory)
if(-not $artifact.StartsWith([IO.Path]::GetTempPath(),[StringComparison]::OrdinalIgnoreCase) -or $artifact.Contains('"')){throw 'Private literal TEMP required'}
if((Test-Path -LiteralPath $artifact) -and @(Get-ChildItem -LiteralPath $artifact).Count){throw 'Use fresh empty evidence'}
$null=New-Item -ItemType Directory -Path $artifact -Force
$guard=Join-Path $repository 'tools/validation/ui-parity/CompletedDialogStandGuard.ps1'
$guardCommit='438ee53'
$expectedBlob=git -C $repository rev-parse '438ee53:tools/validation/ui-parity/CompletedDialogStandGuard.ps1'
$actualBlob=git -C $repository hash-object --path=tools/validation/ui-parity/CompletedDialogStandGuard.ps1 $guard
if($LASTEXITCODE -ne 0 -or $actualBlob -ne $expectedBlob){throw 'GUARD_SOURCE_PIN_MISMATCH'}
$expectedGuardHash=(Get-FileHash -LiteralPath $guard -Algorithm SHA256).Hash
$pin=[pscustomobject]@{GitBlob=$actualBlob}
. $guard
$mutex=[Threading.Mutex]::new($false,('Local\DocView.Run.'+[guid]::NewGuid().ToString('N')))
$context=[pscustomobject]@{Held=$false;AcquireKind='Normal';Preflight=$null;CaseStarted=$false;CaseSucceeded=$false}
$ledger=Join-Path $artifact 'known-owned-processes.json'
$known=@();$process=$null;$stdout=$null;$stderr=$null;$failure=$null;$release=$null;$forced=$false
try{
    Enter-CompletedDialogStandLease $mutex $context
    $proofExe=Join-Path $PSScriptRoot 'GuiProof/bin/Release/net10.0-windows/win-x64/DocView.B15B18.GuiProof.exe'
    $supervisorExe=Join-Path $PSScriptRoot 'Supervisor/bin/Release/net10.0/win-x64/DocView.B15B18.Supervisor.exe'
    if(-not(Test-Path -LiteralPath $proofExe) -or -not(Test-Path -LiteralPath $supervisorExe)){throw 'Fresh proof binaries missing'}
    $start=[Diagnostics.ProcessStartInfo]::new($supervisorExe,('"'+$proofExe+'" "'+$artifact+'"'))
    if($ReviewFixes){$start.Arguments+=' --review-fixes'}
    if($CompletionNative){$start.Arguments+=' --completion-native'}
    if($CompletionNetwork){$start.Arguments+=' --completion-network'}
    if($CompletionDevices){$start.Arguments+=' --completion-devices'}
    $start.UseShellExecute=$false;$start.CreateNoWindow=$true
    $start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
    $process=[Diagnostics.Process]::Start($start);$null=$process.Handle
    $known=@((Get-CompletedDialogOwnIdentity $process.Id 'runtime-supervisor'))
    Save-CompletedDialogGuardJson $ledger ([pscustomobject]@{Version=1;Known=$known})
    $context.CaseStarted=$true
    $stdout=$process.StandardOutput.ReadToEndAsync();$stderr=$process.StandardError.ReadToEndAsync()
    $watch=[Diagnostics.Stopwatch]::StartNew()
    while(-not $process.WaitForExit(500)){
        if($watch.Elapsed.TotalSeconds -gt 90){throw 'Independent proof deadline exceeded'}
        $known=Update-CompletedDialogKnownProcesses $ledger $known
    }
    $known=Update-CompletedDialogKnownProcesses $ledger $known
    if(-not $stdout.IsCompleted -or -not $stderr.IsCompleted){
        if(-not [Threading.Tasks.Task]::WaitAll(@($stdout,$stderr),5000)){throw 'Proof pipes incomplete'}
    }
    $text=$stdout.GetAwaiter().GetResult()
    if($text.Length -gt 16384){throw 'Proof receipt exceeded bound'}
    $result=$text|ConvertFrom-Json
    Save-CompletedDialogGuardJson (Join-Path $artifact 'runtime-result.json') $result
    if($process.ExitCode -ne 0 -or $result.Success -ne $true){throw 'Runtime proof failed'}
    $context.CaseSucceeded=$true
}catch{
    $failure=$_.Exception.GetType().Name
    Save-CompletedDialogGuardJson (Join-Path $artifact 'first-failure.json') ([pscustomobject]@{
        FailureType=$failure;Category=$_.Exception.Data['Category'];ProcessId=$_.Exception.Data['ProcessId'];
        AdmissionCode=if(-not $context.Held){'STAND_LEASE_BUSY'}elseif($context.Preflight -and -not $context.Preflight.Reusable){'POST_ACQUIRE_STAND_BUSY'}else{$null};
        Preflight=$context.Preflight;CaseStarted=$context.CaseStarted;GuardCommit=$guardCommit;GuardSha256=$expectedGuardHash;GuardGitBlob=$pin.GitBlob})
}finally{
    $mutexReturned=$false
    try{
        try{
            if($process -and -not $process.HasExited){
                $forced=$true
                # Kill only the retained directly launched controller. Its browser job owns its proof subtree.
                $process.Kill()
                if(-not $process.WaitForExit(5000)){ $failure='OwnedSupervisorExitUnproved' }
            }
        }catch{ $failure=$_.Exception.GetType().Name }
        if($context.Held){
            try{$release=Get-CompletedDialogReleaseProof $ledger $context}catch{ $failure=$_.Exception.GetType().Name }
        }
    }finally{
        # Neither process cleanup nor evidence I/O may skip returning this thread's lease.
        try{
            if($context.Held){$mutex.ReleaseMutex();$mutexReturned=$true}
        }finally{
            try{if($process){$process.Dispose()}}finally{$mutex.Dispose()}
        }
    }
    Save-CompletedDialogGuardJson (Join-Path $artifact 'lease-release.json') ([pscustomobject]@{
        Lease='Local\DocView.AgentAB.StandLease';Acquired=$context.Held;MutexReturned=$mutexReturned;
        Success=$context.CaseSucceeded -and $release.Success -and -not $forced -and -not $failure;
        Proof=$release;ForcedSupervisorCleanup=$forced;FailureType=$failure;
        ProofKind='B15B18';GuardCommit=$guardCommit;GuardSha256=$expectedGuardHash;GuardGitBlob=$pin.GitBlob;SourceSha=(git -C $repository rev-parse HEAD);
        SourceTree=(git -C $repository rev-parse 'HEAD^{tree}');SchemaChecksRun=$false;SqlAccess=$false;ArchiveAccess=$false})
}
if($failure -or -not $context.CaseSucceeded -or -not $release.Success){throw 'B15-B18 GUI proof incomplete; see typed private receipts'}
