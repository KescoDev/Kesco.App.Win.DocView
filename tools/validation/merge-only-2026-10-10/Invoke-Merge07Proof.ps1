#requires -Version 5.1
[CmdletBinding()]
param([Parameter(Mandatory)][ValidateSet('BuildProofs','BuildPrint','NativeForms','PrintWorker')][string]$Case,
    [Parameter(Mandatory)][string]$ArtifactDirectory,
    [ValidatePattern('^[A-Fa-f0-9]{64}$')][string]$ExpectedProofSha256,
    [string]$AdmissionFile)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$artifact=[IO.Path]::GetFullPath($ArtifactDirectory)
if(-not $artifact.StartsWith([IO.Path]::GetTempPath().TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'PRIVATE_TEMP_REQUIRED'}
if($AdmissionFile){
    $barrier=[Diagnostics.Stopwatch]::StartNew()
    while(-not [IO.File]::Exists($AdmissionFile)){if($barrier.Elapsed.TotalSeconds -gt 30){exit 2};Start-Sleep -Milliseconds 20}
    Set-Location -LiteralPath $root
    if($Case -eq 'BuildPrint'){
        & dotnet build tools/validation/native-save-forms-completion/EFormProof/DocView.EForm.Proof.csproj -c Release -m:1 --disable-build-servers -p:UseSharedCompilation=false -p:BuildProjectReferences=false -p:DocViewSkipPublishedWorkers=true -v:minimal
        if($LASTEXITCODE -ne 0){exit $LASTEXITCODE}
        & dotnet build src/DocView.Imaging.Worker/DocView.Imaging.Worker.csproj -c Debug -r win-x64 --self-contained false -m:1 --disable-build-servers -p:UseSharedCompilation=false -v:minimal
        exit $LASTEXITCODE
    }
    if($Case -eq 'BuildProofs'){
        foreach($project in @('tools/validation/runtime-settings-completion/Proof/DocView.RuntimeSettings.Proof.csproj','tools/validation/native-save-forms-completion/PostSaveProof/DocView.PostSave.Proof.csproj')){
            & dotnet build $project -c Release -m:1 --disable-build-servers -p:UseSharedCompilation=false -p:DocViewSkipPublishedWorkers=true -v:minimal
            if($LASTEXITCODE -ne 0){exit $LASTEXITCODE}
        }
        exit 0
    }
    $relative=if($Case -eq 'PrintWorker'){'tools/validation/native-save-forms-completion/EFormProof/bin/Release/net10.0-windows/DocView.EForm.Proof.exe'}else{'tools/validation/native-save-forms-completion/PostSaveProof/bin/Release/net10.0-windows/DocView.PostSave.Proof.exe'}
    $exe=Join-Path $root $relative
    if(-not $ExpectedProofSha256 -or (Get-FileHash -LiteralPath $exe).Hash -ne $ExpectedProofSha256){throw 'PROOF_TRUST_MISMATCH'}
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
$start=[Diagnostics.ProcessStartInfo]::new((Join-Path $PSHOME 'powershell.exe'),$arguments)
$start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.WorkingDirectory=$artifact
$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
$mutex=[Threading.Mutex]::new($false,('Local\DocView.MergeOnly07.'+[guid]::NewGuid().ToString('N')))
$held=$false;$success=$false
try{
    $held=$mutex.WaitOne(0);if(-not $held){throw 'OWN_MUTEX_UNAVAILABLE'}
    $deadline=if($Case -in @('BuildProofs','BuildPrint')){300}else{120}
    $result=Invoke-DocViewOwnedProcess -StartInfo $start -ArtifactDirectory $artifact -AdmissionFile $admission -DeadlineSeconds $deadline
    $success=$result.Success;$result
}finally{
    $returned=$false;if($held){$mutex.ReleaseMutex();$returned=$true};$mutex.Dispose()
    Write-DocViewScenarioJson (Join-Path $artifact 'invocation-release.json') ([pscustomobject]@{Success=$success;MutexReturned=$returned;SharedAdmission=$false})
}
