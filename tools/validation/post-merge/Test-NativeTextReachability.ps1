<#
.SYNOPSIS
Two read-only last-line checks on exact MERGE-VAL-02 product assemblies.
.DESCRIPTION
Materialize both validation-only files under the merge tools/validation/post-merge/bin;
that ignored launch snapshot retains the exact product source. The recorded validation guard
overlay, existing UI driver and independent supervisor own the run. Artifacts stay in TEMP.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArtifactDirectory,[switch]$ScenarioWorker)
$ErrorActionPreference='Stop'
$directory=[IO.DirectoryInfo]::new($PSScriptRoot)
while($directory -and -not (Test-Path -LiteralPath (Join-Path $directory.FullName 'AGENTS.md'))){$directory=$directory.Parent}
if(-not $directory){throw 'Merge checkout required'}
$repository=$directory.FullName
if((git -C $repository rev-parse HEAD) -ne '00a1dec5a33d4965c636c0ff0abdc625ad71341b'){throw 'Exact MERGE-VAL-02 product required'}
$tools=Join-Path $repository 'tools'
$artifact=[IO.Path]::GetFullPath($ArtifactDirectory)
if(-not $artifact.StartsWith([IO.Path]::GetTempPath(),[StringComparison]::OrdinalIgnoreCase)){throw 'Private TEMP required'}
$null=New-Item -ItemType Directory -Path $artifact -Force
. (Join-Path $tools 'Write-DocViewUiScenarioState.ps1')
. (Join-Path $tools 'validation/workspace-composition/StandLeaseGuard.ps1')
. (Join-Path $tools 'validation/ui-parity/CompletedDialogStandGuard.ps1')
if(-not $ScenarioWorker){
    $mutex=[Threading.Mutex]::new($false,'Local\DocView.AgentAB.StandLease')
    $workerScript=$PSCommandPath
    $inventories=[Collections.Generic.List[object]]::new()
    try{
        $acquire={try{[pscustomobject]@{Held=$mutex.WaitOne(0)}}catch [Threading.AbandonedMutexException]{[pscustomobject]@{Held=$true}}}
        $inventory={
            # The GUI classifier ignores generic shells; retain strict current-session
            # CommandLine admission before using it, without inspecting foreign desktops.
            $null=Get-CompletedDialogStandSnapshot
            $facts=@(Get-DocViewStandProcessFacts -GuiSessionOnly)
            $inventories.Add([pscustomobject]@{Utc=[DateTime]::UtcNow.ToString('o');RelevantProcesses=$facts})
            Write-DocViewScenarioJson (Join-Path $artifact 'process-inventory.json') @($inventories.ToArray());$facts
        }
        $run={param($case) & (Join-Path $tools 'Invoke-DocViewUiScenario.ps1') -ScriptPath $workerScript -ArtifactDirectory (Join-Path $artifact $case) -TimeoutSeconds 180 -StepTimeoutSeconds 60}
        $proof={param($case) Test-DocViewOwnedCaseExit -CaseDirectory (Join-Path $artifact $case)}
        $null=Invoke-DocViewStandLeaseBatch -Cases @('NativeTextReachability') -Acquire $acquire -Release {$mutex.ReleaseMutex()} -GetLiveProcesses $inventory -RunCase $run -ProveOwnExit $proof -WriteReceipt {param($receipt) Write-DocViewScenarioJson (Join-Path $artifact 'lease-batch-receipt.json') $receipt}
    }finally{$mutex.Dispose()}
    return
}
$process=$null
$version=0
function Step([string]$name){$script:version++;Write-DocViewScenarioJson (Join-Path $artifact 'state.json') ([pscustomobject]@{Version=$version;LastAction=$name;ExpectedState=$name})}
try{
    Step 'compile validation-only native text probe'
    $buildFolder=Join-Path $repository ('src/DocView.Presentation.Wpf/bin/MpreText/'+[guid]::NewGuid().ToString('N').Substring(0,8))
    $null=New-Item -ItemType Directory -Path $buildFolder
    $appFolder=Join-Path $repository 'src/DocView.Presentation.Wpf/bin/Release/net10.0-windows'
    $references=foreach($dll in Get-ChildItem -LiteralPath $appFolder -Filter '*.dll' | Where-Object {$_.Name -like 'DocView.*' -or $_.Name -like 'Microsoft.Extensions.*'}){'<Reference Include="'+[Security.SecurityElement]::Escape($dll.BaseName)+'"><HintPath>'+[Security.SecurityElement]::Escape($dll.FullName)+'</HintPath></Reference>'}
    $source=Join-Path $PSScriptRoot 'NativeTextReachabilityProbe.cs'
    $project='<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>WinExe</OutputType><TargetFramework>net10.0-windows</TargetFramework><UseWPF>true</UseWPF><UseSharedCompilation>false</UseSharedCompilation><StartupObject>NativeTextReachabilityProbe</StartupObject><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><AssemblyName>DocView.MergeTextProbe</AssemblyName></PropertyGroup><ItemGroup>'+($references -join '')+'<Compile Include="'+[Security.SecurityElement]::Escape($source)+'" /></ItemGroup></Project>'
    $projectPath=Join-Path $buildFolder 'probe.csproj'
    [IO.File]::WriteAllText($projectPath,$project)
    $compileStart=[Diagnostics.ProcessStartInfo]::new((Get-Command dotnet.exe).Source,('build "'+$projectPath+'" -c Release --disable-build-servers -v:q'))
    $compileStart.UseShellExecute=$false;$compileStart.CreateNoWindow=$true;$compileStart.RedirectStandardOutput=$true;$compileStart.RedirectStandardError=$true
    $compiler=[Diagnostics.Process]::Start($compileStart);$null=$compiler.Handle
    $compileOutput=$compiler.StandardOutput.ReadToEndAsync();$compileError=$compiler.StandardError.ReadToEndAsync()
    try{
        if(-not $compiler.WaitForExit(45000)){throw 'Owned probe compiler deadline exceeded'}
        [IO.File]::WriteAllText((Join-Path $artifact 'compile.stdout.txt'),$compileOutput.GetAwaiter().GetResult())
        [IO.File]::WriteAllText((Join-Path $artifact 'compile.stderr.txt'),$compileError.GetAwaiter().GetResult())
        if($compiler.ExitCode -ne 0){throw 'Owned native text probe compile failed'}
    }finally{if(-not $compiler.HasExited){& taskkill.exe /PID $compiler.Id /T /F > $null;$null=$compiler.WaitForExit(5000)};$compiler.Dispose()}
    Step 'launch owned native text fixture'
    $exe=Join-Path $buildFolder 'bin/Release/net10.0-windows/DocView.MergeTextProbe.exe'
    $start=[Diagnostics.ProcessStartInfo]::new($exe,('"'+$artifact+'"'));$start.UseShellExecute=$false
    $process=[Diagnostics.Process]::Start($start);$null=$process.Handle
    $identity=[pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks;Executable=$process.Path;Kind='Application'}
    Write-DocViewScenarioJson (Join-Path $artifact 'owned-runtime-identities.json') @($identity)
    Write-DocViewScenarioJson (Join-Path $artifact 'owned-process.json') $identity
    foreach($phase in @('summary-last-line','prompt-last-line')){
        Step ('actual native '+$phase)
        $watch=[Diagnostics.Stopwatch]::StartNew()
        while(-not (Test-Path -LiteralPath (Join-Path $artifact ($phase+'.ready')))){
            if($process.HasExited -or $watch.Elapsed.TotalSeconds -gt 30){throw 'Native last-line assertion unfinished'}
            Start-Sleep -Milliseconds 80
        }
        $state=Get-Content -Encoding UTF8 (Join-Path $artifact ($phase+'.json')) -Raw | ConvertFrom-Json
        if(-not $state.AtEnd -or -not $state.LastLineVisible){throw 'Last line not visible'}
        $null=& (Join-Path $tools 'Invoke-DocViewUi.ps1') -Action screenshot -ProcessId $process.Id -WindowHandle $state.WindowHandle -OutputPath (Join-Path $artifact ($phase+'.png')) -TimeoutSeconds 8
        $null=& (Join-Path $tools 'Invoke-DocViewUi.ps1') -Action close -ProcessId $process.Id -WindowHandle $state.WindowHandle -TimeoutSeconds 8
    }
    Step 'actual native text host exit'
    if(-not $process.WaitForExit(15000) -or $process.ExitCode -ne 0){throw 'Native text host did not exit normally'}
    $result=Get-Content -Encoding UTF8 (Join-Path $artifact 'probe-result.json') -Raw | ConvertFrom-Json
    if(-not $result.Success){throw 'Native text assertions failed'}
    Write-DocViewScenarioJson (Join-Path $artifact 'result.json') $result
}finally{
    if($process){
        if(-not $process.HasExited){$process.Kill()}
        $observation=Get-DocViewOwnedExitObservation -Owned $process -Kind 'Application'
        Write-DocViewScenarioJson (Join-Path $artifact 'owned-exit-observations.json') ([pscustomobject]@{OwnExitProven=$observation.Exited;Processes=@($observation)})
        $process.Dispose()
    }
}
