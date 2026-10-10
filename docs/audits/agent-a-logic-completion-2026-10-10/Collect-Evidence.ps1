#requires -Version 5.1
# Derived report only. Raw logs, TRX, journals, UI records and binaries stay in private TEMP/build output.
# Historical pre-GUI-follow-up snapshot. Use Collect-GuiFollowUp.ps1 for current GUI evidence.
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
Set-Location -LiteralPath $root
$product='61934475dd3836a35d1731d73b42c8527730825b'
$productTree='cf8ed80d49dd969cebeb21cbcea8ef131b435a50'
$receipts=[Collections.Generic.List[object]]::new()
$runtime=[Collections.Generic.List[object]]::new()
$firstFailures=@(
    @{Category='PRODUCT_CAUSAL';Filter='DocView-Logic09-causal-70a30af838b14310883ee4456a5a62a5';Reason='Original native NewDocument entry recaptured revision1 after entry revision0; one controlled archive write, real SQL writes0'},
    @{Category='PRODUCT_CAUSAL';Filter='DocView-Logic09-abort-first-*';Reason='Two coordinator regressions: durable Aborted Denied recovered as None; no additional dispatch'},
    @{Category='HARNESS';Filter='DocView-Logic09-first-causal-*';Reason='Initial proof accidentally gave NewDocument a destination baseline; corrected before clean causal run'},
    @{Category='HARNESS';Filter='DocView-Logic09-final-tests-*';Reason='Test expected one property read; original authority contract reads before and after. Six assertion failures corrected; dirty-host cleanup moved to finally'},
    @{Category='INTRODUCED_BUILD';Filter='DocView-Logic09-final-build-e364f8f1899a4836bd4f30dae2b2d729';Reason='Removed local key still referenced by destination VM; fixed to captured baseline origin/image and guarded nullable runtime'},
    @{Category='INTRODUCED_BUILD';Filter='DocView-Logic09-commands-build-61a0f005debe4e21a7576f48aa155ac1';Reason='New Help composition used unqualified Window type; fixed System.Windows.Window'},
    @{Category='HARNESS_BUILD';Filter='DocView-Logic09-commands-build-fixed-d1249729ce264658a66402f2d54affaf';Reason='Proof PageFrame namespace missing; added Imaging.Contracts import'},
    @{Category='HARNESS_UIA';Filter='DocView-Logic09-pinned-ActualReadiness-*';Reason='TaskCanceledException at Invoke:Menu.SharedAccess; no checks passed; actual owned process normal drain'},
    @{Category='HARNESS_UIA_DIAGNOSTIC';Filter='DocView-Logic09-diagnostic-ActualReadiness-*';Reason='Same first refusal; fixed fixture tree selection is present but menu child not found. Safe observations retained'},
    @{Category='HARNESS_UIA';Filter='DocView-Logic09-final-pin-ActualReadiness-*';Reason='PID-scoped popup search alone did not resolve menu absence; do not treat as success'},
    @{Category='INTRODUCED_HARNESS_BUILD';Filter='DocView-Logic09-focus-readiness-build-*';Reason='Duplicate existing GetWindowThreadProcessId import (CS0111); reuse existing declaration'},
    @{Category='ORCHESTRATION';Filter='DocView-Logic09-pinned-Save-*';Reason='Successful nine-case runtime followed by wrong receipt.json filename check; remaining batch not started. Correct harness-result.json used thereafter'},
    @{Category='ORCHESTRATION';Filter='DocView-Logic09-format-3b323ea3d2914b85a8496399a5e1492f';Reason='Formatting succeeded; stale outer LASTEXITCODE incorrectly rejected wrapper; no product failure'},
    @{Category='FILTER_COVERAGE';Filter='DocView-Logic09-tests-ca907424f2704ee1807bf45493c8ef28';Reason='Folder name filter omitted new test classes; initial30 existing passes not counted as new regression evidence'}
)
function Collect($filter,$kind){
    $d=Get-ChildItem -LiteralPath ([IO.Path]::GetTempPath()) -Directory -Filter $filter|Sort-Object LastWriteTime -Descending|Select-Object -First 1
    if(-not $d){throw ('MISSING_EVIDENCE '+$filter)}
    $file=Join-Path $d.FullName 'harness-result.json';$r=Get-Content -Raw -LiteralPath $file|ConvertFrom-Json
    $releaseFile=Join-Path $d.FullName 'invocation-release.json';$release=Get-Content -Raw -LiteralPath $releaseFile|ConvertFrom-Json
    $item=[ordered]@{Kind=$kind;PrivateTempLeaf=$d.Name;Success=$r.Success;NativeExitCode=$r.NativeExitCode;NormalExit=$r.NormalExit;ForcedCleanup=$r.ForcedCleanup;WholeTreeProven=$r.WholeTreeProven;RetainedSubsetProven=$r.RetainedSubsetProven;PipesDrained=$r.PipesDrained;ObservedOwnProcesses=$r.ObservedOwnProcesses;DeadlineSeconds=$r.DeadlineSeconds;MutexReturned=$release.MutexReturned;SharedAdmission=$release.SharedAdmission;ReceiptSha256=(Get-FileHash -LiteralPath $file).Hash;ReleaseSha256=(Get-FileHash -LiteralPath $releaseFile).Hash}
    $trx=Join-Path $d.FullName 'targeted.trx'
    if(Test-Path -LiteralPath $trx){[xml]$x=Get-Content -Raw -LiteralPath $trx;$c=$x.TestRun.ResultSummary.Counters;$item.Tests=@{Total=[int]$c.total;Passed=[int]$c.passed;Failed=[int]$c.failed;NotExecuted=[int]$c.notExecuted;TrxSha256=(Get-FileHash -LiteralPath $trx).Hash}}
    foreach($name in @('editor-save-capture.json','actual-readiness.json','cold-worker.json')){
        $proof=Join-Path $d.FullName $name
        if(Test-Path -LiteralPath $proof){
            $p=Get-Content -Raw -LiteralPath $proof|ConvertFrom-Json
            $item.ProofSha256=(Get-FileHash -LiteralPath $proof).Hash
            $item.ProofFile=$name;$item.ProofSuccess=$p.Success
            $failureCode=if([string]::IsNullOrEmpty([string]$p.Failure)){$null}elseif([string]$p.Failure -eq 'OwnedForegroundUnavailable'){'OwnedForegroundUnavailable'}else{$m=[regex]::Match([string]$p.Failure,'(?:^|System\.)([A-Za-z]+Exception)');if($m.Success){$m.Groups[1].Value}else{'ProofFailure'}}
            $safe=[ordered]@{Kind=$kind;PrivateTempLeaf=$d.Name;Success=$p.Success;Checks=$p.Checks;Cases=$p.Cases;FailureCode=$failureCode;Step=$p.Step;NativeDpi=$p.NativeDpi;ExplicitDemo=$p.ExplicitDemo;OriginalNativeFailureReproduced=$p.OriginalNativeFailureReproduced;WpfSha256=$p.WpfSha256;CoreSha256=$p.CoreSha256;RemainingOwnWindows=$p.RemainingOwnWindows;RealSqlWrites=$p.RealSqlWrites;PhysicalOutput=$p.PhysicalOutput}
            $runtime.Add([pscustomobject]$safe)
        }
    }
    $receipts.Add([pscustomobject]$item)
}
foreach($f in $firstFailures){Collect $f.Filter ('First:'+ $f.Category);$f.Remove('Filter')}
foreach($entry in @(
    @('DocView-Logic09-final619-build-*','FinalBuild'),
    @('DocView-Logic09-final619-tests-*','FinalAffectedTests'),
    @('DocView-Logic09-final619-Save-*','FinalSave'),
    @('DocView-Logic09-final619-Copy-*','FinalCopy'),
    @('DocView-Logic09-final619-Commands-*','FinalCommands'),
    @('DocView-Logic09-focus-fixed-readiness-build-*','FinalReadinessBuild'),
    @('DocView-Logic09-final619-ColdWorker-*','FinalColdWorker'),
    @('DocView-Logic09-final619-ActualReadiness-*','FinalActualReadiness')
)){Collect $entry[0] $entry[1]}
$binaries=@(
 'src/DocView.Presentation.Wpf/bin/Release/net10.0-windows/DocView.exe',
 'src/DocView.Presentation.Wpf/bin/Release/net10.0-windows/DocView.Presentation.Wpf.dll',
 'src/DocView.Presentation.Core/bin/Release/net10.0/DocView.Presentation.Core.dll',
 'src/DocView.Application/bin/Release/net10.0/DocView.Application.dll',
 'tools/validation/non-fax-logic-09/SaveProof/bin/Release/net10.0-windows/DocView.NonFaxSave.Proof.exe',
 'tools/validation/non-fax-logic-09/SaveProof/bin/Release/net10.0-windows/DocView.Presentation.Wpf.dll',
 'tools/validation/non-fax-logic-09/SaveProof/bin/Release/net10.0-windows/DocView.Presentation.Core.dll',
 'tools/validation/runtime-settings-completion/Proof/bin/Release/net10.0-windows/DocView.RuntimeSettings.Proof.exe',
 'src/DocView.Imaging.Worker/bin/Release/net10.0/win-x64/DocView.Imaging.Worker.exe',
 'src/DocView.Imaging.Worker/bin/Release/net10.0/win-x64/DocView.Imaging.Worker.dll'
)|ForEach-Object {$p=Join-Path $root $_;if(-not (Test-Path -LiteralPath $p)){throw ('MISSING_BINARY '+$_)};[pscustomobject]@{RelativePath=$_;Sha256=(Get-FileHash -LiteralPath $p).Hash;ProductVersion=[Diagnostics.FileVersionInfo]::GetVersionInfo($p).ProductVersion}}
$ledger=Import-Csv docs/features/non-fax-logic-09/closure-ledger.csv
$ownPaths=@(& git diff --name-only 2da3bcfaf523a4a2d0164d3039e7df5c953b3161 $product)
$ownership=Get-Content -Raw -Encoding UTF8 docs/tasks/non-fax-logic-ui-ownership-2026-10-10.json|ConvertFrom-Json
$collisions=@($ownPaths|Where-Object {$ownership.B.existing_product_files -contains $_ -or $_ -like '*DocumentEditingHostService.cs'})
if($collisions.Count){throw 'OWNERSHIP_COLLISION'}
$final=@($receipts|Where-Object {$_.Kind -like 'Final*'})
$report=[ordered]@{
 Task='A-LOGIC-COMPLETION-09';Status='SCOPED_IMPLEMENTATION_AND_VALIDATION_FINISHED_REMAINING_P1_P2_OPEN';Branch='codex/agent-a-logic-completion-2026-10-10';RecordedUtc=[DateTime]::UtcNow.ToString('o');
 ProductSha=$product;ProductTree=$productTree;AcceptedBaseProduct='b35ed189fd7991d36eb6283d4ec27cf24937a6b3';AssignmentHead='2da3bcfaf523a4a2d0164d3039e7df5c953b3161';LegacySource='cda8bc4eb27e7c72189ed40781b1d10cbebf1537';
 ChangedPaths=$ownPaths;Binaries=$binaries;Receipts=$receipts;Runtime=$runtime;FirstFailures=$firstFailures;
 Coverage=@{LedgerRows=$ledger.Count;CommandRows=@($ledger|Where-Object {$_.Id -like 'CMD-*'}).Count;ContextRows=@($ledger|Where-Object {$_.Id -like 'CTX-*'}).Count;FindingRows=@($ledger|Where-Object {$_.Id -like 'BGA-*'}).Count;StageRows=@($ledger|Where-Object {$_.Id -match '^B\d\d\.\d\d$'}).Count;NonFaxStageRows=@($ledger|Where-Object {$_.Id -match '^B\d\d\.\d\d$' -and $_.Status -ne 'USER_DEFERRED_FAX'}).Count;StatusCounts=@($ledger|Group-Object Status|ForEach-Object {[pscustomobject]@{Status=$_.Name;Rows=$_.Count}})};
 FinalRuntimeAllGreen=@($final|Where-Object {-not $_.Success}).Count -eq 0;
 Cleanup=@{AllRecordedInvocationsMutexReturned=@($receipts|Where-Object {-not $_.MutexReturned}).Count -eq 0;AllRecordedInvocationsWholeTreeProven=@($receipts|Where-Object {-not $_.WholeTreeProven -or -not $_.RetainedSubsetProven -or -not $_.PipesDrained}).Count -eq 0;ForcedCleanupInvocations=@($receipts|Where-Object {$_.ForcedCleanup}).Count;SharedAdmission=$false;ForeignProcessCleanup=$false;RawEvidenceCommitted=$false};
 Scope=@{FullSuite=$false;Merge08Repeated=$false;Benchmark=$false;NewPublication=$false;LiveSqlWrites=0;DdlGrantsReinstall=$false;AccountingDsProbe=$false;PhysicalScanPrintMail=0;FaxProofs=$false;DefaultFullPageCache='OFF';SchemaChecks='OFF';UserProtectedSourceRead=$false;BProductFilesEdited=0;CanonicalRegistryFilesEdited=0;ServerSqlAccessPatterns='Preserved';SqlTrustCertificate='Existing default preserved; explicit setting preserved';WsIdAndIpAddress='Existing registry-first independent DS composition preserved'};
 Remaining=@(
  @{Id='LOGIC09-P1-REMAINDER';Priority='P1';Status='IMPLEMENTATION_OPEN';Owner='A backend / B existing view integration';Dependency='Native retained remainder owner/review/restart/cleanup contract; early refusal is tested; source overwrite ADR0007 remains disabled'},
  @{Id='LOGIC09-P2-STAMP';Priority='P2';Status='IMPLEMENTATION_OPEN';Owner='A administrative contract / B dialog';Dependency='Crop-to-BMP stamp catalog maintenance with original AddStamp/image/rights/rules and partial-write outcome; placement is separate'},
  @{Id='LOGIC09-P2-SCAN-IMAGELESS';Priority='P2';Status='IMPLEMENTATION_OPEN';Owner='A native target contract';Dependency='Actual document/property/content target without invented image identity; original actor/rights/signature guards'},
  @{Id='LOGIC09-P2-UI-HANDOFF';Priority='P2';Status='IMPLEMENTATION_OPEN';Owner='B exact views / coordinator';Dependency='Seven unapplied pinned menu/F1/selection constructor/composition patches; integrated build and actual menu clicks still required'},
  @{Id='LOGIC09-ADR0007';Priority='Gate';Status='DECISION_REQUIRED';Dependency='Ordinary/previous printed/source remainder overwrite specific decision'},
  @{Id='LOGIC09-HTML';Priority='Gate';Status='DECISION_REQUIRED';Dependency='MISSING_SPECIFIC_SOURCE HTML print renderer'},
  @{Id='LOGIC09-NATIVE-READINESS';Priority='Gate';Status='NOT_REPRODUCED';Dependency='Original native Shared/cold worker/Catalog/DPI fixture; controlled demo cannot establish original native cause'},
  @{Id='LOGIC09-GUI-FOREGROUND';Priority='Gate';Status='EXTERNAL_ACCEPTANCE_PENDING';Dependency='Current actual UIA probe returns OwnedForegroundUnavailable: Windows SetForegroundWindow refuses owned HWND activation. Need an interactive owned RDP/foreground context; no policy review rejection and no timeout inflation'},
  @{Id='LOGIC09-REPRINT-PRINTDOC';Priority='Gate';Status='EXTERNAL_ACCEPTANCE_PENDING';Dependency='Original UDC ReprintArgs and full multi-form PrintDoc source/device fixture; recording receipt does not establish parity'},
  @{Id='LOGIC09-EXTERNAL';Priority='Gate';Status='EXTERNAL_ACCEPTANCE_PENDING';Dependency='USER_DEFERRED domain/ordinary operator/SQL2008R2/Report/EWS/UDC/scanner/printer/publication; no production or B20 complete claim'}
 )
}
[IO.File]::WriteAllText((Join-Path $PSScriptRoot 'report.json'),($report|ConvertTo-Json -Depth 14),[Text.UTF8Encoding]::new($false))
Write-Output ('Collected '+$receipts.Count+' receipts; final all green='+$report.FinalRuntimeAllGreen+'; ledger rows='+$ledger.Count)
