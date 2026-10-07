<#
.SYNOPSIS
Copies only safe counts/states/hashes from explicitly named private evidence into the A-IE-01 receipt.
.DESCRIPTION
No GUI/CIM/SQL/registry writes or process control. Raw artifacts stay outside Git;
the caller supplies already completed evidence. The receipt never certifies real activation.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$RuntimeEvidence,
    [Parameter(Mandatory)][string]$HostEvidence,[Parameter(Mandatory)][string]$GuardEvidence,
    [Parameter(Mandatory)][string]$SessionEvidence,[Parameter(Mandatory)][string]$ContractEvidence,
    [Parameter(Mandatory)][string]$PublishEvidence,[string]$GuardPinEvidence)
$ErrorActionPreference='Stop'
$repository=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..'))
function PrivatePath([string]$Path){
    $full=[IO.Path]::GetFullPath($Path)
    $temp=[IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')+'\'
    if(-not $full.StartsWith($temp,[StringComparison]::OrdinalIgnoreCase)){throw 'Private TEMP evidence required'}
    return $full
}
function ReadReceipt([string]$Root,[string]$Name){Get-Content -LiteralPath (Join-Path (PrivatePath $Root) $Name) -Raw -Encoding UTF8|ConvertFrom-Json}
function EvidenceHash([string]$Root,[string]$Name){(Get-FileHash -LiteralPath (Join-Path (PrivatePath $Root) $Name)).Hash}
$runtime=ReadReceipt $RuntimeEvidence 'runtime-result.json';$runtimeLease=ReadReceipt $RuntimeEvidence 'lease-release.json'
$nativeProof=ReadReceipt $HostEvidence 'runtime-result.json';$hostLease=ReadReceipt $HostEvidence 'lease-release.json'
$guard=ReadReceipt $GuardEvidence 'result.json';$session=ReadReceipt $SessionEvidence 'session-scope-regression.json'
$publish=ReadReceipt $PublishEvidence 'publish-result.json'
[xml]$trx=Get-Content -LiteralPath (Join-Path (PrivatePath $ContractEvidence) 'browser-contracts.trx') -Raw -Encoding UTF8
$counts=$trx.TestRun.ResultSummary.Counters
if(-not $runtime.Success -or -not $runtimeLease.Success -or -not $nativeProof.Success -or -not $hostLease.Success -or
    $nativeProof.Proof.MshtmlLoadedInOwnedHost -ne $true -or $nativeProof.Proof.MainMshtmlLoaded -ne $false -or
    $nativeProof.Proof.ForcedCleanupCount -ne 0 -or $guard.Failed -ne 0 -or $guard.Passed -ne 19 -or
    -not $session.Success -or $session.Passed -ne 20 -or [int]$counts.passed -ne 84 -or
    [int]$counts.failed -ne 0 -or -not $publish.Success -or $publish.RootLegacyAssets -ne 0){throw 'Delivery evidence incomplete'}
if($runtime.Proof.ResourceBoundaryValidated -ne $false -or $nativeProof.Proof.RealFormValidated -ne $false){throw 'POC gates were incorrectly opened'}
# Default-deny projection: future diagnostics cannot silently copy arbitrary page data into Git.
function Project-Counts($Value,[string[]]$Names,[int]$Maximum){
    $safe=[ordered]@{}
    foreach($name in $Names){if($Value.PSObject.Properties[$name]){
        $count=[int]$Value.$name;if($count -lt 0 -or $count -gt $Maximum){throw 'Numeric evidence out of bound'}
        $safe[$name]=$count
    }}
    [pscustomobject]$safe
}
$runtime.Proof.NumericDocumentModes=Project-Counts $runtime.Proof.NumericDocumentModes @('plain','mode8','mode11') 11
$runtime.Proof.NegativeResourceRequests=Project-Counts $runtime.Proof.NegativeResourceRequests @('frame','script','css','image','xhr','other') 64
$runtime.Proof=$runtime.Proof|Select-Object RuntimeProofSuccess,FixedScriptSucceeded,NumericDocumentModes,ManagedNavigationDenials,PopupDenials,NegativeResourceRequests,NegativeConnections,ClientDisconnects,NegativeMainDocumentCompleted,NegativeFailureType,ResourceBoundaryValidated,RegistryWrites,ExternalBridge,MainDocumentCompletionObserved,ActualDpi,ProcessArchitecture,Os,Runtime,FailureType
$runtime=$runtime|Select-Object Success,NormalExit,NativeExitCode,ActualExit,ForcedCleanup,DeadlineSeconds,FailureType,Proof,BinarySha256
$nativeProof.Proof.ActualOwnedExits=@($nativeProof.Proof.ActualOwnedExits|Select-Object NormalExit,NativeExitCode,ForcedCleanup)
$nativeProof.Proof.ChromiumRegression.NegativeRequests=Project-Counts $nativeProof.Proof.ChromiumRegression.NegativeRequests @('frame','script','css','image','xhr','other') 64
$nativeProof.Proof.ChromiumRegression=$nativeProof.Proof.ChromiumRegression|Select-Object MainLoads,NegativeRequests,NegativeConnections,ClientDisconnects,NormalExit
$nativeProof.Proof=$nativeProof.Proof|Select-Object RuntimeProofSuccess,Cases,ActualOwnedExits,ForcedCleanupCount,FailureType,AssertionCode,LastPhase,LastHostState,LastHostCode,ActualDpi,MainMshtmlLoaded,MshtmlLoadedInOwnedHost,LegacyBinarySha256,ChromiumBinarySha256,ChromiumRegression,ResourceBoundaryValidated,RealFormValidated,IwaValidated
$nativeProof=$nativeProof|Select-Object Success,NormalExit,NativeExitCode,ActualExit,ForcedCleanup,DeadlineSeconds,FailureType,Proof,BinarySha256
foreach($lease in @($runtimeLease,$hostLease)){
    if(@($lease.Proof.RelevantInventory).Count -ne 0){throw 'Owned release inventory not empty'}
    $lease.Proof=$lease.Proof|Select-Object Readable,Reusable,Success,ObservedUtc,KnownIdentityCount,RelevantInventory
}
$runtimeLease=$runtimeLease|Select-Object Lease,Acquired,MutexReturned,Success,Proof,ForcedSupervisorCleanup,FailureType,ProofKind,GuardCommit,GuardSha256,SourceSha,SourceTree,SchemaChecksRun,SqlAccess,ArchiveAccess
$hostLease=$hostLease|Select-Object Lease,Acquired,MutexReturned,Success,Proof,ForcedSupervisorCleanup,FailureType,ProofKind,GuardCommit,GuardSha256,SourceSha,SourceTree,SchemaChecksRun,SqlAccess,ArchiveAccess
$publish=$publish|Select-Object Success,LegacyPublished,ChromiumPublished,LegacySha256,RootLegacyAssets,ProductionDeployed
$sourceFiles=@(git -C $repository diff --name-only d56550a HEAD -- src tests tools docs | Where-Object {
    $_ -notin @('docs/features/legacy-ie-adapter/receipt.json','docs/features/legacy-ie-adapter/agent-a-handoff.md')
})
$solutions=@(Get-ChildItem -LiteralPath $repository -Filter '*.sln' -File)
if($solutions.Count -ne 1){throw 'Exact solution required'}
$sourceFiles+=@($solutions[0].Name)
$files=@(foreach($path in $sourceFiles){
    [pscustomobject]@{Path=$path;Sha256=(Get-FileHash -LiteralPath (Join-Path $repository $path)).Hash;
        GitBlob=(git -C $repository rev-parse ('HEAD:'+$path))}
})
$binaryPaths=@(
    'src/DocView.Presentation.Wpf/bin/Release/net10.0-windows/DocView.Presentation.Wpf.exe',
    'src/DocView.Presentation.Wpf/bin/Release/net10.0-windows/DocView.Presentation.Wpf.dll',
    'src/DocView.Presentation.Wpf/bin/Release/net10.0-windows/DocView.Infrastructure.dll',
    'src/DocView.Presentation.Wpf/bin/Release/net10.0-windows/DocView.Browser.Contracts.dll',
    'src/DocView.Presentation.Wpf/bin/Release/net10.0-windows/LegacyBrowserHost/DocView.Browser.LegacyHost.exe',
    'src/DocView.Presentation.Wpf/bin/Release/net10.0-windows/LegacyBrowserHost/DocView.Browser.LegacyHost.dll',
    'src/DocView.Presentation.Wpf/bin/Release/net10.0-windows/BrowserHost/DocView.Browser.Host.exe',
    'src/DocView.Presentation.Wpf/bin/Release/net10.0-windows/BrowserHost/DocView.Browser.Host.dll',
    'tools/validation/legacy-ie/RuntimeProof/bin/Release/net10.0-windows/win-x64/DocView.LegacyIe.RuntimeProof.exe',
    'tools/validation/legacy-ie/RuntimeProof/bin/Release/net10.0-windows/win-x64/DocView.LegacyIe.RuntimeProof.dll',
    'tools/validation/legacy-ie/HostProof/bin/Release/net10.0-windows/win-x64/DocView.LegacyIe.HostProof.exe',
    'tools/validation/legacy-ie/HostProof/bin/Release/net10.0-windows/win-x64/DocView.LegacyIe.HostProof.dll',
    'tools/validation/legacy-ie/RuntimeSupervisor/bin/Release/net10.0/win-x64/DocView.LegacyIe.RuntimeSupervisor.exe',
    'tools/validation/legacy-ie/RuntimeSupervisor/bin/Release/net10.0/win-x64/DocView.LegacyIe.RuntimeSupervisor.dll')
$binaries=@(foreach($path in $binaryPaths){[pscustomobject]@{Path=$path;Sha256=(Get-FileHash -LiteralPath (Join-Path $repository $path)).Hash}})
foreach($pair in @(
    @($nativeProof.Proof.LegacyBinarySha256,'LegacyBrowserHost/DocView.Browser.LegacyHost.exe'),
    @($nativeProof.Proof.ChromiumBinarySha256,'BrowserHost/DocView.Browser.Host.exe'),
    @($runtime.BinarySha256,'RuntimeProof.exe'),@($nativeProof.BinarySha256,'HostProof.exe'))){
    if(-not @($binaries|Where-Object {$_.Path.EndsWith($pair[1]) -and $_.Sha256 -eq $pair[0]}).Count){throw 'Tested binary changed after evidence'}
}
$oldFiles=@(foreach($path in @('Kesco.Lib.Win.Win/Web/ExtendedBrowserControl.cs','Kesco.Lib.Win.Document/Controls/DocControl.cs')){
    [pscustomobject]@{Path=$path;Sha256=(Get-FileHash -LiteralPath (Join-Path 'C:/docView_migration/docView_old' $path)).Hash;ReadOnly=$true}
})
$pinEvidence=$null
if($GuardPinEvidence){
    $pinResult=ReadReceipt $GuardPinEvidence 'pin-result.json'
    if(-not $pinResult.Success -or -not $pinResult.ModifiedSourceRejected -or
        $pinResult.CanonicalGitBlob -ne '974e976e9e10a3ee3d4c63f3354284cfb416d845'){throw 'Guard source pin not validated'}
    $pinEvidence=[ordered]@{Success=$true;CanonicalGitBlob=$pinResult.CanonicalGitBlob;
        WorkingRaw=$pinResult.WorkingRaw;FreshRootRaw=$pinResult.FreshRootRaw;LfRaw=$pinResult.LfRaw;
        ModifiedSourceRejected=$true;Gui=$false;Sql=$false;ResultSha256=(EvidenceHash $GuardPinEvidence 'pin-result.json')}
}
$receipt=[ordered]@{
    Task='A-IE-01';Agent='A';Branch='codex/agent-a-legacy-ie';Date='2026-10-07';
    Status='CONTROLLED_POC_DELIVERED_REAL_ACTIVATION_BLOCKED';DefaultEngine='Chromium';
    ReportSourceSha=(git -C $repository rev-parse HEAD);ReportSourceTree=(git -C $repository rev-parse 'HEAD^{tree}');
    HashConvention='Raw working-file SHA256 plus canonical Git blob SHA1; final handoff-only files excluded to avoid self-reference';
    ReceiptWriterSha256=(Get-FileHash -LiteralPath $PSCommandPath).Hash;
    GuardSourcePin=$pinEvidence;
    Guard=[ordered]@{Passed=$guard.Passed;Failed=$guard.Failed;NativeChildren=$guard.NativeChildren;
        RemainingOwnNativeChildren=$guard.RemainingOwnNativeChildren;ObservedSourceSha=$guard.SourceSha;
        GuardCommit=$runtimeLease.GuardCommit;GuardSha256=$guard.GuardSha256;TestSha256=$guard.TestSha256;
        ResultSha256=(EvidenceHash $GuardEvidence 'result.json');Lease='Local\DocView.AgentAB.StandLease';
        ForeignUnreadableRunner='IGNORED_BEFORE_CLASSIFICATION';CurrentUnreadableRunner='DENIED';
        SharedSqlArchiveLease='Global scope retained';Authorization='Latest explicit user instruction overrides B guard read-only scope'};
    CrossSession=[ordered]@{Passed=$session.Passed;Success=$session.Success;Mode=$session.Mode;
        ResultSha256=(EvidenceHash $SessionEvidence 'session-scope-regression.json')};
    Contracts=[ordered]@{Passed=[int]$counts.passed;Failed=[int]$counts.failed;Total=[int]$counts.total;
        SourceSha='c55546b0fc51b3ec4730e5d1caa7d148764fa87f';
        Filter='LegacyBrowserConfigurationTests|DesktopWebSelectionTests|ElectronicFormNavigationTests|ElectronicFormHandoffTests|ArchitectureTests';
        TrxSha256=(EvidenceHash $ContractEvidence 'browser-contracts.trx');Gui=$false;Sql=$false};
    Runtime=[ordered]@{Result=$runtime;Lease=$runtimeLease;ArtifactId=[IO.Path]::GetFileName($RuntimeEvidence);
        ResultSha256=(EvidenceHash $RuntimeEvidence 'runtime-result.json');LeaseSha256=(EvidenceHash $RuntimeEvidence 'lease-release.json')};
    NativeHost=[ordered]@{Result=$nativeProof;Lease=$hostLease;ArtifactId=[IO.Path]::GetFileName($HostEvidence);
        ResultSha256=(EvidenceHash $HostEvidence 'runtime-result.json');LeaseSha256=(EvidenceHash $HostEvidence 'lease-release.json')};
    Publish=[ordered]@{Result=$publish;ResultSha256=(EvidenceHash $PublishEvidence 'publish-result.json');
        Scope='Ordinary framework-dependent TEMP layout only; published binary not called native-tested';
        PrivateRuntimeStandPackaging='UNVERIFIED';ProductionDeployed=$false};
    Registry=[ordered]@{Writes=0;RestoreRequired=$false;OwnExeEmulationHKCU='ABSENT';OwnExeEmulationHKLM='ABSENT';
        Executables=@('DocView.Browser.LegacyHost.exe','DocView.LegacyIe.RuntimeProof.exe');PolicyWrites=$false;GlobalZoneChanges=$false};
    Gates=[ordered]@{ResourceAllowlist='BLOCKED_4_CROSS_ORIGIN_GETS';RealForm='BLOCKED_NO_APPROVED_STAGING';Iwa='BLOCKED_NO_APPROVED_STAGING';
        LegacyExecutableMode='UNMEASURED';LegacyHostHttpDocumentMode='BLOCKED';Dpi96='PASS';Dpi120And144='UNVERIFIED';
        KeyboardTabBack='UNVERIFIED';NativeComHangCrashOwnerDeathMatrix='UNVERIFIED';WinInetProfileIsolation='NOT_GUARANTEED';
        BrowserIsolation='LIFETIME_RESOURCE_NOT_SANDBOX';Bridge='NOT_CREATED_NO_AUDITED_API';
        RedirectDownloadCustomSchemeMatrix='REQUIRED_BEFORE_GATE_OPEN';MshtmlInFullProductMainProcess='NOT_RUNTIME_MEASURED'};
    Safety=[ordered]@{SchemaChecksRun=$false;ColumnChecksRun=$false;SqlAccess=$false;ArchiveAccess=$false;LegacyCheckoutWrites=$false;
        CredentialsStorage=$false;CertificateBypass=$false;IeInstallation=$false;WinInetStoreCleared=$false;
        ThirdPartyPlugins=$false;SelectorsChanged=$false;DbSaveContractsChanged=$false;BWindowLifecycleChanged=$false};
    SourceFiles=$files;Binaries=$binaries;ReadOnlyLegacyFiles=$oldFiles;
    FirstFailures=@(
        [pscustomobject]@{ArtifactId='docview-ie-admission-0f72e75809884a4880ea34e8db58e820';Status='BLOCKED';Code='RUNNER_COMMAND_LINE_UNREADABLE';OriginalPidAndStackRetained=$false},
        [pscustomobject]@{ArtifactId='docview-ie-runtime-74dd3bb933984d74979cec8987a318d7';Status='FAILED';Code='NEGATIVE_MAIN_COMPLETION_TIMEOUT';RealResourceGets=4},
        [pscustomobject]@{ArtifactId='docview-ie-host-e953322bd7ab497297e3071872bc09c8';Status='BLOCKED';Code='CURRENT_SESSION_RUNNERS_BUSY';GuiStarted=$false},
        [pscustomobject]@{ArtifactId='docview-ie-host-8d2d6a961486499187f29acaddf5c9a1';Status='FAILED';Code='FIRST_EMBEDDING_FAILURE_UNCLASSIFIED_ASSERTION'},
        [pscustomobject]@{ArtifactId='docview-ie-host-54f8ac49b0544da0bb777ed99bc5d0c9';Status='FAILED';Code='ChildNotEmbedded'},
        [pscustomobject]@{ArtifactId='docview-ie-host-24db0725975c409cb7d81a0a5444feaf';Status='FAILED';Code='FIXTURE_IO_EXCEPTION'},
        [pscustomobject]@{ArtifactId='docview-ie-host-7c52ee8ebcc4456d9dc0f283e5184d65';Status='DISCARDED_STALE_BINARY';Code='PROOF_BUILD_FAILED_MISSING_IO_IMPORT'},
        [pscustomobject]@{ArtifactId='docview-ie-host-module-088420e3a9e64a11a61f00b6c88c639d';Status='FAILED';Code='MshtmlNotLoadedInHost'})
}
$destination=Join-Path $repository 'docs/features/legacy-ie-adapter/receipt.json'
[IO.File]::WriteAllText($destination,($receipt|ConvertTo-Json -Depth 16),[Text.UTF8Encoding]::new($false))
[pscustomobject]@{ReceiptWritten=$true;SourceSha=$receipt.ReportSourceSha;Status=$receipt.Status}
