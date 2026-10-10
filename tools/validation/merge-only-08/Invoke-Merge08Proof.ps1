#requires -Version 5.1
<#
.SYNOPSIS
Builds or runs the existing affected merge08 proofs in a private finite invocation.
.DESCRIPTION
Only validation harnesses are built here. Runtime pins executable and loaded WPF/Core
copies against the reviewed common build. No publication, live SQL/device call or
shared admission. The owned process job drains before its unique Local mutex release.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][ValidateSet('BuildProofs','Copy','Desktop','Fax','Format')][string]$Case,
    [Parameter(Mandatory)][string]$ArtifactDirectory,
    [ValidatePattern('^[A-Fa-f0-9]{64}$')][string]$ExpectedProofSha256,
    [ValidatePattern('^[A-Fa-f0-9]{64}$')][string]$ExpectedWpfSha256,
    [ValidatePattern('^[A-Fa-f0-9]{64}$')][string]$ExpectedCoreSha256,
    [string]$AdmissionFile)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$artifact=[IO.Path]::GetFullPath($ArtifactDirectory)
if(-not $artifact.StartsWith([IO.Path]::GetTempPath().TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'PRIVATE_TEMP_REQUIRED'}
if($AdmissionFile){
    $barrier=[Diagnostics.Stopwatch]::StartNew()
    while(-not [IO.File]::Exists($AdmissionFile)){if($barrier.Elapsed.TotalSeconds -gt 30){exit 2};Start-Sleep -Milliseconds 20}
    Set-Location -LiteralPath $root
    if($Case -eq 'Format'){
        # Whitespace needs no WPF design-time workspace or package/build side effects.
        $folder=Join-Path $root 'tools/validation/native-contracts-fax-8h/FaxProof'
        $file=Join-Path $folder 'Program.Literals.cs'
        & dotnet format whitespace $folder --folder --include $file --verbosity quiet
        if($LASTEXITCODE -ne 0){exit $LASTEXITCODE}
        & dotnet format whitespace $folder --folder --include $file --verify-no-changes --verbosity quiet
        exit $LASTEXITCODE
    }
    if($Case -eq 'BuildProofs'){
        foreach($project in @('tools/validation/copy-capture-r1/Proof/DocView.CopyCapture.Proof.csproj',
            'tools/validation/desktop-integration-8h/Proof/DocView.DesktopIntegration.Proof.csproj',
            'tools/validation/native-contracts-fax-8h/FaxProof/DocView.FaxRecipient.Proof.csproj')){
            & dotnet build $project -c Release -m:1 --disable-build-servers -p:UseSharedCompilation=false -p:BuildProjectReferences=false -p:DocViewSkipPublishedWorkers=true -v:minimal
            if($LASTEXITCODE -ne 0){exit $LASTEXITCODE}
        }
        & dotnet build src/DocView.Imaging.Worker/DocView.Imaging.Worker.csproj -c Debug -r win-x64 --self-contained false -m:1 --disable-build-servers -p:UseSharedCompilation=false -v:minimal
        exit $LASTEXITCODE
    }
    $relative=switch($Case){
        Copy {'tools/validation/copy-capture-r1/Proof/bin/Release/net10.0-windows/DocView.CopyCapture.Proof.exe'}
        Desktop {'tools/validation/desktop-integration-8h/Proof/bin/Release/net10.0-windows/DocView.DesktopIntegration.Proof.exe'}
        Fax {'tools/validation/native-contracts-fax-8h/FaxProof/bin/Release/net10.0-windows/DocView.FaxRecipient.Proof.exe'}
    }
    $exe=Join-Path $root $relative
    if(-not $ExpectedProofSha256 -or (Get-FileHash -LiteralPath $exe).Hash -ne $ExpectedProofSha256){throw 'PROOF_TRUST_MISMATCH'}
    $bin=Split-Path -Parent $exe
    foreach($pin in @(@{Name='DocView.Presentation.Wpf.dll';Expected=$ExpectedWpfSha256},@{Name='DocView.Presentation.Core.dll';Expected=$ExpectedCoreSha256})){
        if(-not $pin.Expected -or (Get-FileHash -LiteralPath (Join-Path $bin $pin.Name)).Hash -ne $pin.Expected){throw 'COMMON_PRODUCT_BINARY_MISMATCH'}
    }
    & $exe $artifact
    exit $LASTEXITCODE
}
if(Test-Path -LiteralPath $artifact){throw 'NEW_PRIVATE_TEMP_REQUIRED'}
$null=New-Item -ItemType Directory -Path $artifact
. (Join-Path $root 'tools/validation/post-merge/OwnedProcessIdentity.ps1')
. (Join-Path $root 'tools/Write-DocViewUiScenarioState.ps1')
$admission=Join-Path $artifact 'admitted'
foreach($value in @($PSCommandPath,$artifact,$admission)){if($value.Contains('"')){throw 'LITERAL_ARGUMENTS_REQUIRED'}}
$arguments='-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "'+$PSCommandPath+'" -Case '+$Case+' -ArtifactDirectory "'+$artifact+'" -AdmissionFile "'+$admission+'"'
if($ExpectedProofSha256){$arguments+=' -ExpectedProofSha256 '+$ExpectedProofSha256}
if($ExpectedWpfSha256){$arguments+=' -ExpectedWpfSha256 '+$ExpectedWpfSha256}
if($ExpectedCoreSha256){$arguments+=' -ExpectedCoreSha256 '+$ExpectedCoreSha256}
$start=[Diagnostics.ProcessStartInfo]::new((Join-Path $PSHOME 'powershell.exe'),$arguments)
$start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.WorkingDirectory=$artifact
$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
$mutex=[Threading.Mutex]::new($false,('Local\DocView.Merge08.'+[guid]::NewGuid().ToString('N')))
$held=$false;$success=$false
try{
    $held=$mutex.WaitOne(0);if(-not $held){throw 'OWN_MUTEX_UNAVAILABLE'}
    $deadline=if($Case -eq 'BuildProofs'){300}else{180}
    $result=Invoke-DocViewOwnedProcess -StartInfo $start -ArtifactDirectory $artifact -AdmissionFile $admission -DeadlineSeconds $deadline
    $success=$result.Success;$result
}finally{
    $returned=$false;if($held){$mutex.ReleaseMutex();$returned=$true};$mutex.Dispose()
    Write-DocViewScenarioJson (Join-Path $artifact 'invocation-release.json') ([pscustomobject]@{Success=$success;MutexReturned=$returned;SharedAdmission=$false})
}
