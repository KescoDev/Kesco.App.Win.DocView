<#
.SYNOPSIS
Runs the real DocumentWindow shutdown probe under a finite independent GUI supervisor.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArtifactDirectory,[string]$Modes='Ordinary Owner Synchronous Repeated Failure',
    [string]$ExpectedSourceSha=$env:DOCVIEW_CORRECTION_SOURCE_SHA,[switch]$ScenarioWorker)
$ErrorActionPreference='Stop'
$repository=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$tools=Join-Path $repository 'tools'
. (Join-Path $tools 'Write-DocViewUiScenarioState.ps1')
. (Join-Path $tools 'validation/workspace-composition/StandLeaseGuard.ps1')
. (Join-Path $PSScriptRoot 'OwnedProcessIdentity.ps1')
. (Join-Path $PSScriptRoot 'Assert-ValidationSource.ps1')
$sourceReceipt=Assert-DocViewValidationSource -Repository $repository -ExpectedSourceSha $ExpectedSourceSha
if(-not $ScenarioWorker){
    $mutex=[Threading.Mutex]::new($false,('Local\DocView.Run.'+[guid]::NewGuid().ToString('N')))
    $prior=$env:DOCVIEW_SHUTDOWN_PROBE_MODES
    $priorSource=$env:DOCVIEW_CORRECTION_SOURCE_SHA;$env:DOCVIEW_CORRECTION_SOURCE_SHA=$ExpectedSourceSha
    $env:DOCVIEW_SHUTDOWN_PROBE_MODES=$Modes
    $scriptPath=$PSCommandPath
    try{
        $null=New-Item -ItemType Directory -Path $ArtifactDirectory
        $null=Invoke-DocViewStandLeaseBatch -Cases @('Shutdown') -Acquire {try{[pscustomobject]@{Held=$mutex.WaitOne(0)}}catch [Threading.AbandonedMutexException]{[pscustomobject]@{Held=$true}}} -Release {$mutex.ReleaseMutex()} -GetLiveProcesses {Get-DocViewStandProcessFacts -GuiSessionOnly} -RunCase {param($name)
            Invoke-DocViewOwnedUiScenario -ScriptPath $scriptPath -ArtifactDirectory (Join-Path $ArtifactDirectory $name) -TimeoutSeconds 180 -StepTimeoutSeconds 60
        } -ProveOwnExit {param($name) Test-DocViewOwnedCaseExit -CaseDirectory (Join-Path $ArtifactDirectory ($name+'-supervisor'))} -WriteReceipt {param($receipt) Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'lease-batch-receipt.json') $receipt}
    }finally{$mutex.Dispose();$env:DOCVIEW_SHUTDOWN_PROBE_MODES=$prior;$env:DOCVIEW_CORRECTION_SOURCE_SHA=$priorSource}
    return
}
Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'source.json') $sourceReceipt
$build=Join-Path $repository ('tools/validation/post-merge/bin/shutdown-'+[guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Directory -Path $build
$appFolder=Join-Path $repository 'src/DocView.Presentation.Wpf/bin/Release/net10.0-windows'
$references=foreach($dll in Get-ChildItem -LiteralPath $appFolder -Filter '*.dll' | Where-Object {$_.Name -like 'DocView.*' -or $_.Name -like 'Microsoft.Extensions.*'}){'<Reference Include="'+[Security.SecurityElement]::Escape($dll.BaseName)+'"><HintPath>'+[Security.SecurityElement]::Escape($dll.FullName)+'</HintPath></Reference>'}
$source=Join-Path $PSScriptRoot 'DocumentShutdownProbe.cs'
$project='<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>WinExe</OutputType><TargetFramework>net10.0-windows</TargetFramework><UseWPF>true</UseWPF><UseSharedCompilation>false</UseSharedCompilation><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><AssemblyName>DocView.ShutdownProbe</AssemblyName></PropertyGroup><ItemGroup>'+($references -join '')+'<Compile Include="'+[Security.SecurityElement]::Escape($source)+'" /></ItemGroup></Project>'
$projectPath=Join-Path $build 'probe.csproj'
[IO.File]::WriteAllText($projectPath,$project)
Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'state.json') ([pscustomobject]@{Version=1;LastAction='compile shutdown probe';ExpectedState='finite compiler exit'})
& dotnet build $projectPath -c Release --disable-build-servers -v:q > (Join-Path $ArtifactDirectory 'compile.txt')
if($LASTEXITCODE -ne 0){throw 'Shutdown probe compiler failed'}
$exe=Join-Path $build 'bin/Release/net10.0-windows/DocView.ShutdownProbe.exe'
$start=[Diagnostics.ProcessStartInfo]::new($exe,('"'+$ArtifactDirectory+'" '+$env:DOCVIEW_SHUTDOWN_PROBE_MODES));$start.UseShellExecute=$false;$start.CreateNoWindow=$true
$process=$null
try{
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'state.json') ([pscustomobject]@{Version=2;LastAction='real child shutdown';ExpectedState='actual Closed and normal exit'})
    $process=[Diagnostics.Process]::Start($start);$null=$process.Handle
    $identity=[pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks;Executable=$process.Path;Kind='Application'}
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-runtime-identities.json') @($identity)
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-process.json') $identity
    if(-not $process.WaitForExit(30000)){throw 'Shutdown probe deadline exceeded'}
    if($process.ExitCode -ne 0){throw 'Shutdown probe failed; typed failure retained'}
    Get-Content -Raw -Encoding UTF8 (Join-Path $ArtifactDirectory 'result.json')|ConvertFrom-Json
}finally{
    if($process){
        if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)}
        $observation=Get-DocViewOwnedExitObservation -Owned $process -Kind 'Application'
        Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-exit-observations.json') ([pscustomobject]@{OwnExitProven=$observation.Exited;Processes=@($observation)})
        $process.Dispose()
    }
}
