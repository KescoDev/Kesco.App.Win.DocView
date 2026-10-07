<#
.SYNOPSIS
Finite first WebOC runtime proof under the user-authorized session-scoped native guard.
.DESCRIPTION
Borrows the pinned guard unchanged. Local mutex is only for this loopback/GUI proof:
no SQL/archive access. The console supervisor borrows the existing browser job and
owns a separate native STA. First failures persist; forced cleanup never becomes PASS.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArtifactDirectory,
    [ValidateSet('Runtime','Host')][string]$ProofKind='Runtime')
$ErrorActionPreference='Stop'
$repository=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..'))
$artifact=[IO.Path]::GetFullPath($ArtifactDirectory)
if(-not $artifact.StartsWith([IO.Path]::GetTempPath(),[StringComparison]::OrdinalIgnoreCase) -or $artifact.Contains('"')){throw 'Private literal TEMP required'}
if((Test-Path -LiteralPath $artifact) -and @(Get-ChildItem -LiteralPath $artifact).Count){throw 'Use fresh empty evidence'}
$null=New-Item -ItemType Directory -Path $artifact -Force
$guard=Join-Path $repository 'tools/validation/ui-parity/CompletedDialogStandGuard.ps1'
$guardCommit='e5e900b341487aa2ff5dfb33573188902b599686'
$expectedGuardHash='449726C01B0202EB991A32115E6FC761AAF3D4BA09F340A5FC684713DAE888B5'
if((Get-FileHash -LiteralPath $guard).Hash -ne $expectedGuardHash){throw 'Pinned session guard changed'}
. $guard
$mutex=[Threading.Mutex]::new($false,'Local\DocView.AgentAB.StandLease')
$context=[pscustomobject]@{Held=$false;AcquireKind='Normal';Preflight=$null;CaseStarted=$false;CaseSucceeded=$false}
$ledger=Join-Path $artifact 'known-owned-processes.json'
$known=@();$process=$null;$stdout=$null;$stderr=$null;$failure=$null;$release=$null;$forced=$false
try{
    Enter-CompletedDialogStandLease $mutex $context
    $proofExe=if($ProofKind -eq 'Host'){
        Join-Path $PSScriptRoot 'HostProof/bin/Release/net10.0-windows/win-x64/DocView.LegacyIe.HostProof.exe'
    }else{Join-Path $PSScriptRoot 'RuntimeProof/bin/Release/net10.0-windows/win-x64/DocView.LegacyIe.RuntimeProof.exe'}
    $supervisorExe=Join-Path $PSScriptRoot 'RuntimeSupervisor/bin/Release/net10.0/win-x64/DocView.LegacyIe.RuntimeSupervisor.exe'
    if(-not(Test-Path -LiteralPath $proofExe) -or -not(Test-Path -LiteralPath $supervisorExe)){throw 'Fresh proof binaries missing'}
    $start=[Diagnostics.ProcessStartInfo]::new($supervisorExe,('"'+$proofExe+'"'))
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
        Preflight=$context.Preflight;CaseStarted=$context.CaseStarted;GuardCommit=$guardCommit;GuardSha256=$expectedGuardHash})
}finally{
    if($process -and -not $process.HasExited){
        $forced=$true
        # Kill only the retained directly launched controller. Its browser job owns its proof subtree.
        $process.Kill()
        if(-not $process.WaitForExit(5000)){ $failure='OwnedSupervisorExitUnproved' }
    }
    if($context.Held){
        try{$release=Get-CompletedDialogReleaseProof $ledger $context}catch{ $failure=$_.Exception.GetType().Name }
        $mutex.ReleaseMutex()
    }
    Save-CompletedDialogGuardJson (Join-Path $artifact 'lease-release.json') ([pscustomobject]@{
        Lease='Local\DocView.AgentAB.StandLease';Acquired=$context.Held;MutexReturned=$context.Held;
        Success=$context.CaseSucceeded -and $release.Success -and -not $forced -and -not $failure;
        Proof=$release;ForcedSupervisorCleanup=$forced;FailureType=$failure;
        ProofKind=$ProofKind;GuardCommit=$guardCommit;GuardSha256=$expectedGuardHash;SourceSha=(git -C $repository rev-parse HEAD);
        SourceTree=(git -C $repository rev-parse 'HEAD^{tree}');SchemaChecksRun=$false;SqlAccess=$false;ArchiveAccess=$false})
    if($process){$process.Dispose()}
    $mutex.Dispose()
}
if($failure -or -not $context.CaseSucceeded -or -not $release.Success){throw 'Legacy runtime proof incomplete; see typed private receipts'}
