<#
.SYNOPSIS
Finite private imaging benchmark under the unchanged 438ee53 session guard.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArtifactDirectory,
      [Parameter(Mandatory)][string]$WorkerExecutable,
      [ValidateSet('corpus','self-check','cache-contract','cache-session','measure','ui','ui-cache','ui-full-cache','ui-full-cache-lifecycle','ui-lifecycle','ui-navigation-fix','ui-presentation','lifecycle','pdf-meta','tiff-gray','tiff-lzw')][string]$Mode='self-check')
$ErrorActionPreference='Stop'
$repository=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..'))
$artifact=[IO.Path]::GetFullPath($ArtifactDirectory)
if(-not $artifact.StartsWith([IO.Path]::GetTempPath(),[StringComparison]::OrdinalIgnoreCase) -or $artifact.Contains('"')){throw 'Private literal TEMP required'}
$run=Join-Path $artifact ('lease-'+$Mode)
# The unchanged Guard saves JSON atomically through a GUID-suffixed temporary path.
# Windows PowerShell/.NET Framework file APIs must stay below the legacy MAX_PATH bound.
if((Join-Path $run 'known-owned-processes.json.00000000000000000000000000000000.tmp').Length -ge 260){throw 'Artifact path too long for atomic Guard receipts; choose a shorter private directory'}
$null=New-Item -ItemType Directory -Path $artifact -Force
if((Test-Path -LiteralPath $run) -and @(Get-ChildItem -LiteralPath $run).Count){throw 'Fresh mode receipt directory required'}
$memory=Get-CimInstance Win32_OperatingSystem
$disk=Get-PSDrive -Name C
$environmentIdentity=$memory.Version+'|'+$memory.LastBootUpTime.ToUniversalTime().Ticks+'|'+$memory.TotalVisibleMemorySize+'|'+[Environment]::ProcessorCount
$identityHasher=[Security.Cryptography.SHA256]::Create()
try{$environmentKey=[BitConverter]::ToString($identityHasher.ComputeHash([Text.Encoding]::UTF8.GetBytes($environmentIdentity))).Replace('-','')}finally{$identityHasher.Dispose()}
[pscustomobject]@{EnvironmentKey=$environmentKey;OsVersion=$memory.Version;BootUtc=$memory.LastBootUpTime.ToUniversalTime();TotalVisibleMemoryKiB=$memory.TotalVisibleMemorySize;
    FreePhysicalMemoryKiB=$memory.FreePhysicalMemory;LogicalProcessors=[Environment]::ProcessorCount;FreeDiskBytes=$disk.Free;MeasuredUtc=[DateTime]::UtcNow}|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $artifact ($Mode+'-environment.json')) -Encoding UTF8
# Outer native job caps this entire owned subtree to 1 GiB commit. Leave >= 2.5 GiB free before admission.
if($memory.FreePhysicalMemory -lt 2621440 -or $disk.Free -lt 10GB){
    [pscustomobject]@{Mode=$Mode;Utc=[DateTime]::UtcNow;FreePhysicalMemoryKiB=$memory.FreePhysicalMemory;FreeDiskBytes=$disk.Free;Admitted=$false}|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $artifact ('headroom-rejection-'+[DateTime]::UtcNow.Ticks+'.json')) -Encoding UTF8
    throw 'Insufficient VM headroom: >=2.5 GiB free RAM and >=10 GiB disk required'
}
$null=New-Item -ItemType Directory -Path $run -Force
$guard=Join-Path $repository 'tools/validation/ui-parity/CompletedDialogStandGuard.ps1'
$expectedBlob=git -C $repository rev-parse '438ee53:tools/validation/ui-parity/CompletedDialogStandGuard.ps1'
$actualBlob=git -C $repository hash-object --path=tools/validation/ui-parity/CompletedDialogStandGuard.ps1 $guard
if($LASTEXITCODE -ne 0 -or $actualBlob -ne $expectedBlob){throw 'GUARD_SOURCE_PIN_MISMATCH'}
$guardHash=(Get-FileHash -LiteralPath $guard -Algorithm SHA256).Hash
. $guard
$mutex=[Threading.Mutex]::new($false,('Local\DocView.Run.'+[guid]::NewGuid().ToString('N')))
$context=[pscustomobject]@{Held=$false;AcquireKind='Normal';Preflight=$null;CaseStarted=$false;CaseSucceeded=$false}
$ledger=Join-Path $run 'known-owned-processes.json'
$known=@();$process=$null;$failure=$null;$release=$null;$forced=$false;$phase='Admission'
try{
    Enter-CompletedDialogStandLease $mutex $context
    $child=Join-Path $PSScriptRoot 'Measurement/bin/Release/net10.0-windows/win-x64/DocView.EditorPerf.Measurement.exe'
    $supervisor=Join-Path $PSScriptRoot 'Supervisor/bin/Release/net10.0/win-x64/DocView.EditorPerf.Supervisor.exe'
    foreach($path in @($child,$supervisor,$WorkerExecutable)){if(-not(Test-Path -LiteralPath $path)){throw 'Required binary missing'}}
    $binaryRows=@(foreach($role in @('Measurement','Supervisor','Worker')){
        $executable=switch($role){'Measurement'{$child};'Supervisor'{$supervisor};'Worker'{$WorkerExecutable}}
        $binaryDirectory=[IO.Path]::GetDirectoryName($executable)
        $binaries=@($executable)+@(Get-ChildItem -LiteralPath $binaryDirectory -Filter '*.dll' -Recurse -File|ForEach-Object FullName)
        foreach($binary in $binaries){[pscustomobject]@{Role=$role;Name=$binary.Substring($binaryDirectory.Length+1).Replace('\','/');Sha256=(Get-FileHash -LiteralPath $binary -Algorithm SHA256).Hash}}
    })
    Save-CompletedDialogGuardJson (Join-Path $run 'binary-hashes.json') $binaryRows
    $start=[Diagnostics.ProcessStartInfo]::new($supervisor,('"'+$child+'" "'+$artifact+'" "'+[IO.Path]::GetFullPath($WorkerExecutable)+'" '+$Mode))
    $start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
    $phase='StartSupervisor'
    $process=[Diagnostics.Process]::Start($start);$null=$process.Handle
    $phase='CaptureSupervisorIdentity'
    $known=@((Get-CompletedDialogOwnIdentity $process.Id 'runtime-supervisor'))
    Save-CompletedDialogGuardJson $ledger ([pscustomobject]@{Version=1;Known=$known})
    $context.CaseStarted=$true;$phase='Measure'
    $stdout=$process.StandardOutput.ReadToEndAsync();$stderr=$process.StandardError.ReadToEndAsync()
    $watch=[Diagnostics.Stopwatch]::StartNew()
    while(-not $process.WaitForExit(500)){
        if($watch.Elapsed.TotalSeconds -gt 960){throw 'Independent wrapper deadline exceeded'}
    }
    # Guard inventories are admission/release gates. The retained supervisor job proves every live
    # measurement descendant and actual empty membership. Do not mix global CIM snapshots with
    # 20-ms cancelled native workers: transient missing identities must remain guard denials.
    if(-not [Threading.Tasks.Task]::WaitAll(@($stdout,$stderr),5000)){throw 'Receipt pipes incomplete'}
    $text=$stdout.GetAwaiter().GetResult()
    if($text.Length -gt 16384){throw 'Receipt bound exceeded'}
    $result=$text|ConvertFrom-Json
    Save-CompletedDialogGuardJson (Join-Path $run 'runtime-result.json') $result
    if($process.ExitCode -ne 0 -or $result.Success -ne $true){throw 'Runtime measurement failed'}
    $context.CaseSucceeded=$true
}catch{
    $failure=$_.Exception.GetType().Name
    $fixedCode=if($_.Exception.Message -in @('OWNERSHIP_UNREADABLE','OWN_IDENTITY_UNREADABLE','STAND_INVENTORY_UNREADABLE','POST_ACQUIRE_STAND_BUSY','STAND_LEASE_BUSY')){$_.Exception.Message}else{$null}
    $inner=$_.Exception.InnerException
    Save-CompletedDialogGuardJson (Join-Path $run 'first-failure.json') ([pscustomobject]@{FailureType=$failure;Phase=$phase;HResult=$_.Exception.HResult;InnerType=if($inner){$inner.GetType().Name}else{$null};InnerHResult=if($inner){$inner.HResult}else{$null};NativeErrorCode=if($inner -is [ComponentModel.Win32Exception]){$inner.NativeErrorCode}else{$null};FixedCode=$fixedCode;Category=$_.Exception.Data['Category'];ProcessId=$_.Exception.Data['ProcessId'];Preflight=$context.Preflight;CaseStarted=$context.CaseStarted})
}finally{
    if($process -and -not $process.HasExited){$forced=$true;$process.Kill();if(-not $process.WaitForExit(5000)){$failure='OwnedSupervisorExitUnproved'}}
    if($context.Held){try{$release=Get-CompletedDialogReleaseProof $ledger $context}catch{$failure=$_.Exception.GetType().Name};$mutex.ReleaseMutex()}
    Save-CompletedDialogGuardJson (Join-Path $run 'lease-release.json') ([pscustomobject]@{
        Lease='Local\DocView.AgentAB.StandLease';Acquired=$context.Held;MutexReturned=$context.Held;
        Success=$context.CaseSucceeded -and $release.Success -and -not $forced -and -not $failure;
        Proof=$release;ForcedSupervisorCleanup=$forced;FailureType=$failure;Mode=$Mode;
        GuardCommit='438ee53';GuardSha256=$guardHash;GuardGitBlob=$actualBlob;
        FreePhysicalMemoryKiB=$memory.FreePhysicalMemory;FreeDiskBytes=$disk.Free;
        OuterJobCommitBytes=1GB;SchemaChecksRun=$false;SqlAccess=$false;SharedArchiveAccess=$false})
    if($process){$process.Dispose()};$mutex.Dispose()
}
if($failure -or -not $context.CaseSucceeded -or -not $release.Success){throw 'Measurement incomplete; see typed private receipts'}
Get-Content (Join-Path $run 'runtime-result.json')
