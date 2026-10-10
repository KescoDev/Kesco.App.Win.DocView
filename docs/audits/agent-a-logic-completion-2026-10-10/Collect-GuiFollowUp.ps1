#requires -Version 5.1
# Derived safe receipts only; raw logs and UI records stay in invocation-owned TEMP.
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
Set-Location -LiteralPath $root
$source='0757ef1863c58f40c009307789a3933f1e434f61'
$baseline=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'report.json') -Raw -Encoding UTF8|ConvertFrom-Json
$binaryManifest=[Collections.Generic.List[object]]::new()
foreach($b in @($baseline.Binaries|Where-Object {$_.RelativePath -like 'src/*'})){
    if((Get-FileHash -LiteralPath $b.RelativePath).Hash -ne $b.Sha256){throw ('PRODUCT_BINARY_CHANGED '+$b.RelativePath)}
    $binaryManifest.Add($b)
}
foreach($path in @('tools/validation/runtime-settings-completion/Proof/bin/Release/net10.0-windows/DocView.RuntimeSettings.Proof.exe','tools/validation/runtime-settings-completion/Proof/bin/Release/net10.0-windows/DocView.RuntimeSettings.Proof.dll','tools/validation/runtime-settings-completion/Proof/bin/Release/net10.0-windows/DocView.Presentation.Wpf.dll','tools/validation/runtime-settings-completion/Proof/bin/Release/net10.0-windows/DocView.Presentation.Core.dll')){
    $binaryManifest.Add([pscustomobject]@{RelativePath=$path;Sha256=(Get-FileHash -LiteralPath $path).Hash;ProductVersion=[Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $root $path)).ProductVersion})
}
$sourceManifest=@(foreach($path in @('tools/validation/runtime-settings-completion/Invoke-RuntimeSettingsProof.ps1','tools/validation/runtime-settings-completion/Proof/Program.cs','tools/validation/runtime-settings-completion/Proof/ActualRuntimeEdges.cs','tools/validation/runtime-settings-completion/Proof/ActualNonFaxWindows.cs')){
    $expected=(& git rev-parse ($source+':'+$path)).Trim();if($LASTEXITCODE -ne 0){throw 'SOURCE_PIN_MISSING'}
    $actual=(& git hash-object ('--path='+$path) $path).Trim();if($LASTEXITCODE -ne 0 -or $expected -ne $actual){throw 'SOURCE_PIN_CHANGED'}
    [pscustomobject]@{RelativePath=$path;GitBlob=$expected;FileSha256=(Get-FileHash -LiteralPath $path).Hash}
})
$receipts=[Collections.Generic.List[object]]::new()
foreach($entry in @(
 @('DocView-Logic09-gui-focus-build-*','Build'),@('DocView-Logic09-gui-windows-build-*','Build'),
 @('DocView-Logic09-gui-captured-build-*','Build'),@('DocView-Logic09-gui-final-build-*','Build'),
 @('DocView-Logic09-gui-uia-focus-*','InitialFocusPass'),@('DocView-Logic09-gui-NonFaxWindows-*','FirstHarnessFailure'),
 @('DocView-Logic09-gui-Notifications-*','InitialNotificationsPass'),@('DocView-Logic09-gui-NonFaxWindowsCaptured-*','CapturedProviderDiagnosis'),
 @('DocView-Logic09-gui-final-ActualReadiness-*','FinalActualReadiness'),
 @('DocView-Logic09-gui-final-ActualNonFaxWindows-*','FinalActualNonFaxWindows'),
 @('DocView-Logic09-gui-final-ActualNotifications-*','FinalActualNotifications')
)){
    $d=Get-ChildItem -LiteralPath ([IO.Path]::GetTempPath()) -Directory -Filter $entry[0]|Sort-Object LastWriteTime -Descending|Select-Object -First 1
    if(-not $d){throw 'OWN_RECEIPT_MISSING'}
    $file=Join-Path $d.FullName 'harness-result.json';$releaseFile=Join-Path $d.FullName 'invocation-release.json'
    $r=Get-Content -LiteralPath $file -Raw -Encoding UTF8|ConvertFrom-Json;$release=Get-Content -LiteralPath $releaseFile -Raw -Encoding UTF8|ConvertFrom-Json
    if(-not $r.WholeTreeProven -or -not $r.RetainedSubsetProven -or -not $r.PipesDrained -or -not $release.MutexReturned -or $r.ForcedCleanup -or $release.SharedAdmission){throw 'OWN_CLEANUP_NOT_PROVEN'}
    $item=[ordered]@{Kind=$entry[1];PrivateTempLeaf=$d.Name;Success=$r.Success;NativeExitCode=$r.NativeExitCode;NormalExit=$r.NormalExit;ForcedCleanup=$r.ForcedCleanup;WholeTreeProven=$r.WholeTreeProven;RetainedSubsetProven=$r.RetainedSubsetProven;PipesDrained=$r.PipesDrained;ObservedOwnProcesses=$r.ObservedOwnProcesses;MutexReturned=$release.MutexReturned;SharedAdmission=$release.SharedAdmission;ReceiptSha256=(Get-FileHash -LiteralPath $file).Hash;ReleaseSha256=(Get-FileHash -LiteralPath $releaseFile).Hash}
    foreach($name in @('actual-readiness.json','actual-non-fax-windows.json','actual-notifications.json')){
        $proof=Join-Path $d.FullName $name
        if(Test-Path -LiteralPath $proof){
            $p=Get-Content -LiteralPath $proof -Raw -Encoding UTF8|ConvertFrom-Json
            $safeObservations=@(foreach($o in @($p.Observations)){
                if($o.Step -eq 'Activate:OwnedMain'){[pscustomobject]@{Step=$o.Step;FocusRequested=$o.FocusRequested;FocusFailure=$o.FocusFailure;NativeActivation=$o.NativeActivation;ForegroundMatchesOwner=$o.ForegroundMatchesOwner}}
                elseif($o.Step -eq 'ChildOpened'){[pscustomobject]@{Step=$o.Step;CapturedMainPage=$o.CapturedMainPage;DescendantSearchPage=$o.DescendantSearchPage;ChildPage=$o.ChildPage}}
            })
            $item.Proof=[ordered]@{File=$name;Sha256=(Get-FileHash -LiteralPath $proof).Hash;Success=$p.Success;Failure=$p.Failure;Step=$p.Step;Checks=@($p.Checks);NativeDpi=$p.NativeDpi;ExplicitDemo=$p.ExplicitDemo;Observations=$safeObservations;NoticeOpenedEvents=$p.NoticeOpenedEvents}
        }
    }
    $receipts.Add([pscustomobject]$item)
}
$final=@($receipts|Where-Object {$_.Kind -like 'Final*'})
$checks=(@($final|ForEach-Object {$_.Proof.Checks})).Count
if($final.Count -ne 3 -or $checks -ne 14 -or @($final|Where-Object {-not $_.Success -or -not $_.Proof.Success}).Count){throw 'FINAL_GUI_CHECKS_NOT_PASSED'}
$report=[ordered]@{Task='A-LOGIC-COMPLETION-09';Status='GUI_FOLLOWUP_PASS_SCOPED';RecordedUtc=[DateTime]::UtcNow.ToString('o');ProductSha=$baseline.ProductSha;ProductTree=$baseline.ProductTree;ProductBinariesUnchanged=$true;ProbeSourceSha=$source;ProbeBuildMetadataSha='2a05132f887cdf0e3b0e1f84485709e81d9d61ab';ProbeSourceFiles=$sourceManifest;Binaries=$binaryManifest;Receipts=$receipts;FinalScenarios=3;FinalChecks=14;FinalAllGreen=$true;CurrentForegroundGate='IMPLEMENTED_SCOPED';OriginalNativeFailureReproduced=$false;Scope=@{ExplicitDemo=$true;NativeDpi=96;LiveSqlWrites=0;PhysicalOutput=0;Notifications='Own PID loopback UDP only';FaxChecks=$false;FullSuite=$false;Benchmark=$false;NewPublication=$false;ForeignProcessCleanup=$false;SharedAdmission=$false;ForcedCleanup=0;AllRecordedGuardsReleased=$true};Remaining='Base report P1/P2/native fixture/B UI integration gates unchanged; initial runner foreground gate superseded by this scoped follow-up'}
[IO.File]::WriteAllText((Join-Path $PSScriptRoot 'gui-follow-up.json'),($report|ConvertTo-Json -Depth 12),[Text.UTF8Encoding]::new($false))
'Collected GUI follow-up: '+$receipts.Count+' receipts, '+$checks+' final checks'
