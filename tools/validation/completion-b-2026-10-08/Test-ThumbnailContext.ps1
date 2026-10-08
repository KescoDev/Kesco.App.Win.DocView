<# Finite thumbnail context regression. Actual WPF views; synthetic readonly content; private invocation guard. #>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArtifactDirectory,[switch]$ScenarioWorker)
$ErrorActionPreference='Stop'
$tools=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
. "$tools\validation\ui-parity\CompletedDialogStandGuard.ps1"
if(-not $ScenarioWorker){
    $lease=$null; $previous=$env:DOCVIEW_COMPLETION_B_LEASE_OWNER
    $context=[pscustomobject]@{Held=$false;AcquireKind='Normal';Preflight=$null;CaseStarted=$false;CaseSucceeded=$false}
    if((Test-Path -LiteralPath $ArtifactDirectory) -and @(Get-ChildItem -LiteralPath $ArtifactDirectory -Force).Count){throw 'FRESH_ARTIFACTS_REQUIRED'}
    try{
        $created=$false; $lease=[Threading.Mutex]::new($false,('Local\DocView.Run.'+[guid]::NewGuid().ToString('N')),[ref]$created)
        if($created){$context.AcquireKind='New'}
        Enter-CompletedDialogStandLease $lease $context
        $env:DOCVIEW_COMPLETION_B_LEASE_OWNER=[string]$PID; $context.CaseStarted=$true
        $case=& "$tools\Invoke-DocViewUiScenario.ps1" -ScriptPath $PSCommandPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds 240 -StepTimeoutSeconds 45
        if($case.Success -ne $true){throw 'NATIVE_ACCESS_CASE_FAILED'}
        $context.CaseSucceeded=$true; $case
    }finally{
        $proof=[pscustomobject]@{Readable=$false;Reusable=$false;Success=$false;Reason='FINAL_IDENTITY_UNREADABLE'}
        $mutexReturned=$false
        try{
            if($context.Held){
                try{
                    # Even artifact-directory or cleanup-proof failures must return the lease.
                    $null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
                    Save-CompletedDialogGuardJson (Join-Path $ArtifactDirectory 'stand-preflight.json') $context.Preflight
                    $proof=Get-CompletedDialogReleaseProof (Join-Path $ArtifactDirectory 'known-owned-processes.json') $context
                    Save-CompletedDialogGuardJson (Join-Path $ArtifactDirectory 'stand-first-postflight.json') $proof
                    $drain=[Diagnostics.Stopwatch]::StartNew()
                    while(-not $proof.Reusable -and $drain.Elapsed.TotalSeconds -lt 10){
                        Start-Sleep -Milliseconds 200
                        $proof=Get-CompletedDialogReleaseProof (Join-Path $ArtifactDirectory 'known-owned-processes.json') $context
                    }
                    Save-CompletedDialogGuardJson (Join-Path $ArtifactDirectory 'stand-final-inventory.json') $proof
                }catch{
                    $proof=[pscustomobject]@{Readable=$false;Reusable=$false;Success=$false;Reason='FINAL_IDENTITY_UNREADABLE'}
                    Save-CompletedDialogGuardJson (Join-Path $ArtifactDirectory 'stand-final-inventory.json') $proof
                }finally{
                    $lease.ReleaseMutex()
                    $mutexReturned=$true
                    # Returning a mutex alone never proves the shared stand reusable.
                    if($proof.Reusable){Write-Host 'RUN_FINISHED: owned processes exited; private mutex returned.'}
                    Save-CompletedDialogGuardJson (Join-Path $ArtifactDirectory 'lease-release.json') ([pscustomobject]@{Lease='PrivateInvocation';SharedLock=$false;MutexReturned=$true;ReusableStand=$proof.Reusable})
                }
            }
        }finally{
            try{if($lease){$lease.Dispose()}}
            finally{$env:DOCVIEW_COMPLETION_B_LEASE_OWNER=$previous}
        }
        if($context.Held -and (-not $mutexReturned -or -not $proof.Reusable)){throw 'STAND_NOT_REUSABLE'}
    }
    return
}

Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
. "$tools\Write-DocViewUiScenarioState.ps1"
$repository=[IO.Path]::GetFullPath((Join-Path $tools '..'))
$appFolder=Join-Path $repository 'src\DocView.Presentation.Wpf\bin\Release\net10.0-windows'
$source=Join-Path $PSScriptRoot 'ThumbnailContextProbe.cs'
$script:version=0;$script:handle=0;$process=$null
$script:ledger=Join-Path $ArtifactDirectory 'known-owned-processes.json'
$script:known=@(Get-CompletedDialogOwnIdentity $PID 'scenario-worker')
$owner=Get-CompletedDialogOwnIdentity ([int]$env:DOCVIEW_COMPLETION_B_LEASE_OWNER) 'lease-owner'
if($script:known[0].ParentId -ne $owner.Id){throw 'LEASE_OWNER_NOT_PARENT'}
$script:known+=$owner
Save-CompletedDialogGuardJson $script:ledger ([pscustomobject]@{Version=1;Known=$script:known})
function Step([string]$Action){$script:version++;Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'state.json') ([pscustomobject]@{Version=$script:version;LastAction=$Action;ExpectedState=$Action;WindowHandle=$handle})}
try{
 Step 'compile finite synthetic host from existing Release DLLs'
 $buildFolder=Join-Path $appFolder ('ThumbnailContextProbes\'+[guid]::NewGuid().ToString('N'))
 $null=New-Item -ItemType Directory -Path $buildFolder -Force
 Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'probe-build-location.json') ([pscustomobject]@{Path=$buildFolder;IgnoredBuildOnly=$true})
 $references=foreach($dll in Get-ChildItem -LiteralPath $appFolder -Filter '*.dll' | Where-Object {$_.Name -like 'DocView.*' -or $_.Name -like 'Microsoft.Extensions.*'}){
  '<Reference Include="'+[Security.SecurityElement]::Escape($dll.BaseName)+'"><HintPath>'+[Security.SecurityElement]::Escape($dll.FullName)+'</HintPath></Reference>'
 }
 $testAssembly=Join-Path $repository 'tests\DocView.Tests\bin\Release\net10.0\DocView.Tests.dll'
 $references+= '<Reference Include="DocView.Tests"><HintPath>'+[Security.SecurityElement]::Escape($testAssembly)+'</HintPath></Reference>'
 $project='<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0-windows</TargetFramework><UseWPF>true</UseWPF><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><AssemblyName>DocView.ThumbnailContextProbe</AssemblyName></PropertyGroup><ItemGroup>'+
 ($references -join '')+'<Compile Include="'+[Security.SecurityElement]::Escape($source)+'" /></ItemGroup></Project>'
 $projectPath=Join-Path $buildFolder 'probe.csproj';[IO.File]::WriteAllText($projectPath,$project)
 & dotnet build $projectPath -c Release --nologo -v minimal > (Join-Path $ArtifactDirectory 'probe-build.log')
 if($LASTEXITCODE -ne 0){throw 'Probe build failed; see private build receipt'}
 $exe=Join-Path $buildFolder 'bin\Release\net10.0-windows\DocView.ThumbnailContextProbe.exe'
 Step 'launch owned synthetic view host'
 $start=[Diagnostics.ProcessStartInfo]::new($exe,'"'+$ArtifactDirectory+'"');$start.UseShellExecute=$false;$start.CreateNoWindow=$true
 $start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
 $process=[Diagnostics.Process]::Start($start);$null=$process.Handle;$stdout=$process.StandardOutput.ReadToEndAsync();$stderr=$process.StandardError.ReadToEndAsync()
 $identity=[pscustomobject]@{Id=$process.Id;SessionId=$process.SessionId;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks;Host='synthetic view fixture; not normal application'}
 $script:known+=Get-CompletedDialogOwnIdentity $process.Id 'thumbnail-probe';Save-CompletedDialogGuardJson $script:ledger ([pscustomobject]@{Version=1;Known=$script:known})
 Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'probe-owned-process.json') $identity
 Step 'probe actually exits after owned surface/controller drain'
 if(-not $process.WaitForExit(30000) -or $process.ExitCode -ne 0){throw 'Probe failed to exit normally'}
 $result=Get-Content -LiteralPath (Join-Path $ArtifactDirectory 'probe-result.json') -Raw -Encoding UTF8 | ConvertFrom-Json
 if(-not $result.Success){throw 'Probe assertions failed'}
 $files=@('DocView.Presentation.Wpf.exe','DocView.Presentation.Wpf.dll','DocView.Presentation.Core.dll','DocView.Application.dll','DocView.Simulation.dll')
 $fingerprints=foreach($file in $files){[pscustomobject]@{File=$file;Sha256=(Get-FileHash -LiteralPath (Join-Path $appFolder $file) -Algorithm SHA256).Hash}}
 Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{
  Success=$true;SourceSha=(& git -C $repository rev-parse HEAD);TrackedSourceClean=(-not (& git -C $repository status --porcelain --untracked-files=no));
  BinaryFingerprints=$fingerprints;ProbeSourceSha256=(Get-FileHash -LiteralPath $source).Hash;ScriptSha256=(Get-FileHash -LiteralPath $PSCommandPath).Hash;
  ProbeBinarySha256=(Get-FileHash -LiteralPath $exe).Hash;Owner=$identity;FinishedUtc=[DateTime]::UtcNow.ToString('o');NativeExitCode=$process.ExitCode;NormalExit=$true;OwnedCleanup='both surfaces drained; previews disposed; host exited';
  Phases=$result.Phases;
  Fixture='synthetic read ports; actual product preview surfaces';MatchedLegacyRuntime=$false;VisualInspection='pending'
 })
}finally{
 if($process){if(-not $process.HasExited){& taskkill.exe /PID $process.Id /T /F > $null;$null=$process.WaitForExit(5000)}
  if($process.HasExited){[IO.File]::WriteAllText((Join-Path $ArtifactDirectory 'probe.stdout.log'),$stdout.GetAwaiter().GetResult());[IO.File]::WriteAllText((Join-Path $ArtifactDirectory 'probe.stderr.log'),$stderr.GetAwaiter().GetResult())};$process.Dispose()}
}
