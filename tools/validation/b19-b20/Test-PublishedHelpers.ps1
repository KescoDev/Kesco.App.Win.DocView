#requires -Version 5.1
<# Bounded actual native TIFF/PDF IPC and browser startup/EOF checks. Synthetic files only; no endpoint/DB/UI focus. #>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$PackageDirectory,
    [Parameter(Mandatory)][ValidatePattern('^[A-Fa-f0-9]{64}$')][string]$ExpectedManifestSha256,
    [string]$ArtifactDirectory=(Join-Path ([IO.Path]::GetTempPath()) ('DocView-B20-helpers-'+[guid]::NewGuid().ToString('N'))),
    [string]$AdmissionFile)
$ErrorActionPreference='Stop'
$checkout=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$artifact=[IO.Path]::GetFullPath($ArtifactDirectory);$package=[IO.Path]::GetFullPath($PackageDirectory)
if(-not $artifact.StartsWith([IO.Path]::GetTempPath().TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'PRIVATE_TEMP_REQUIRED'}
. (Join-Path $checkout 'tools/Write-DocViewUiScenarioState.ps1')
if(-not $AdmissionFile){
    . (Join-Path $checkout 'tools/deployment/PackageIntegrity.ps1')
    if((Get-FileHash -LiteralPath (Join-Path $package 'package-manifest.json')).Hash -ne $ExpectedManifestSha256){throw 'PACKAGE_TRUST_MISMATCH'}
    $null=Test-DocViewPackageManifest $package
    if(Test-Path -LiteralPath $artifact){throw 'NEW_PRIVATE_TEMP_REQUIRED'}
    $null=New-Item -ItemType Directory -Path $artifact
    . (Join-Path $checkout 'tools/validation/post-merge/OwnedProcessIdentity.ps1')
    foreach($value in @($PSCommandPath,$package,$artifact)){if($value.Contains('"')){throw 'LITERAL_ARGUMENTS_REQUIRED'}}
    $barrier=Join-Path $artifact 'admitted'
    $arguments='-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "'+$PSCommandPath+'" -PackageDirectory "'+$package+'" -ExpectedManifestSha256 '+$ExpectedManifestSha256+' -ArtifactDirectory "'+$artifact+'" -AdmissionFile "'+$barrier+'"'
    $start=[Diagnostics.ProcessStartInfo]::new((Join-Path $PSHOME 'powershell.exe'),$arguments)
    $start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
    $mutex=[Threading.Mutex]::new($false,('Local\DocView.B20.Helpers.'+[guid]::NewGuid().ToString('N')))
    $held=$false;$success=$false
    try{$held=$mutex.WaitOne(0);if(-not $held){throw 'OWN_MUTEX_UNAVAILABLE'};$result=Invoke-DocViewOwnedProcess -StartInfo $start -ArtifactDirectory $artifact -AdmissionFile $barrier -DeadlineSeconds 180;$success=$result.Success;$result}
    finally{if($held){$mutex.ReleaseMutex()};$mutex.Dispose();Write-DocViewScenarioJson (Join-Path $artifact 'invocation-release.json') ([pscustomobject]@{MutexReturned=$held;Success=$success;SharedAdmission=$false})}
    return
}
$watch=[Diagnostics.Stopwatch]::StartNew()
while(-not [IO.File]::Exists($AdmissionFile)){if($watch.Elapsed.TotalSeconds -gt 30){throw 'ADMISSION_DEADLINE'};Start-Sleep -Milliseconds 20}
$rows=[Collections.Generic.List[object]]::new();$children=[Collections.Generic.List[Diagnostics.Process]]::new()
$receipt=Get-Content -LiteralPath (Join-Path $package 'publish-receipt.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$phase='corpus';$own=Get-Process -Id $PID
function Start-Helper([string]$Relative){
    $start=[Diagnostics.ProcessStartInfo]::new((Join-Path $package $Relative),'--stdio')
    $start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.WorkingDirectory=$artifact
    $start.RedirectStandardInput=$true;$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
    $start.EnvironmentVariables['DOTNET_ROOT']=Join-Path $artifact 'missing-global-runtime'
    $start.EnvironmentVariables['DOTNET_ROOT_X64']=Join-Path $artifact 'missing-global-runtime'
    $start.EnvironmentVariables['PATH']=Join-Path $env:SystemRoot 'System32'
    $child=[Diagnostics.Process]::Start($start);$null=$child.Handle;$children.Add($child)
    $timer=[Diagnostics.Stopwatch]::StartNew();$private=$false
    while(-not $private -and $timer.Elapsed.TotalSeconds -lt 8){
        $child.Refresh();if($child.HasExited){throw 'HELPER_EXITED_BEFORE_ADMISSION_CHECK'}
        $core=@($child.Modules | Where-Object ModuleName -eq 'coreclr.dll')
        $runtimeDirectory=if($receipt.PrivateSharedRuntime){Join-Path $package 'Runtime'}else{Split-Path -Parent (Join-Path $package $Relative)}
        $private=$core.Count -eq 1 -and $core[0].FileName.StartsWith($runtimeDirectory+'\',[StringComparison]::OrdinalIgnoreCase)
        if(-not $private){Start-Sleep -Milliseconds 40}
    }
    if(-not $private){throw 'HELPER_PRIVATE_RUNTIME_UNVERIFIED'}
    return $child
}
function Read-Bytes($Stream,[int]$Count){
    if($Count -lt 1 -or $Count -gt 16000000){throw 'FRAME_ALLOCATION_LIMIT'}
    $bytes=New-Object byte[] $Count;$offset=0
    while($offset -lt $Count){$read=$Stream.Read($bytes,$offset,$Count-$offset);if($read -eq 0){throw 'FRAME_TRUNCATED'};$offset+=$read}
    return ,$bytes
}
function Reply($Child){
    $prefix=Read-Bytes $Child.StandardOutput.BaseStream 4
    $length=[BitConverter]::ToInt32($prefix,0);if($length -lt 1 -or $length -gt 16384){throw 'FRAME_HEADER_LIMIT'}
    $payload=Read-Bytes $Child.StandardOutput.BaseStream $length
    [Text.Encoding]::UTF8.GetString($payload) | ConvertFrom-Json
}
try{
    $corpus=Join-Path $artifact 'synthetic corpus';$fixtureExe=Join-Path $checkout 'tools/DocView.ImagingFixtures/bin/Release/net10.0/win-x64/DocView.ImagingFixtures.exe'
    $generate=[Diagnostics.ProcessStartInfo]::new($fixtureExe,('create "'+$corpus+'"'))
    $generate.UseShellExecute=$false;$generate.CreateNoWindow=$true;$generate.RedirectStandardOutput=$true;$generate.RedirectStandardError=$true
    $generator=[Diagnostics.Process]::Start($generate);$null=$generator.Handle;$children.Add($generator)
    $generated=$generator.StandardOutput.ReadToEndAsync();$generationErrors=$generator.StandardError.ReadToEndAsync()
    if(-not $generator.WaitForExit(30000) -or $generator.ExitCode -ne 0){throw 'SYNTHETIC_CORPUS_GENERATION_FAILED'}
    $null=$generated.GetAwaiter().GetResult();$null=$generationErrors.GetAwaiter().GetResult()
    $phase='native-render';$renderer=Start-Helper 'ImagingWorker/DocView.Imaging.Worker.exe';$renderErrors=$renderer.StandardError.ReadToEndAsync()
    foreach($file in @('color.tif','document.pdf')){
        $path=Join-Path $corpus $file;$before=(Get-FileHash -LiteralPath $path).Hash;$format=if($file.EndsWith('.pdf')){'PDF'}else{'TIF'}
        foreach($page in @(0,2)){
            $request=@{FilePath=$path;PageIndex=$page;MaxWidth=800;MaxHeight=1000;QuarterTurns=0;ExpectedBytes=(Get-Item -LiteralPath $path).Length;ExpectedFormat=$format;ExpectedPages=3}
            $json=[Text.Encoding]::UTF8.GetBytes(($request | ConvertTo-Json -Compress));$prefix=[BitConverter]::GetBytes([int]$json.Length)
            $timer=[Diagnostics.Stopwatch]::StartNew()
            $renderer.StandardInput.BaseStream.Write($prefix,0,$prefix.Length);$renderer.StandardInput.BaseStream.Write($json,0,$json.Length);$renderer.StandardInput.BaseStream.Flush()
            $reply=Reply $renderer
            if($reply.Error -or $reply.PageCount -ne 3 -or $reply.Width -lt 1 -or $reply.Height -lt 1 -or $reply.ByteCount -ne $reply.Width*$reply.Height*4){throw 'NATIVE_RENDER_REPLY_FAILED'}
            $pixels=Read-Bytes $renderer.StandardOutput.BaseStream $reply.ByteCount
            $hash=[Security.Cryptography.SHA256]::Create();try{$pixelHash=[BitConverter]::ToString($hash.ComputeHash($pixels)).Replace('-','')}finally{$hash.Dispose()}
            $renderer.Refresh();$own.Refresh()
            $rows.Add([pscustomobject]@{Format=$format;Page=$page;Width=$reply.Width;Height=$reply.Height;CodecMs=$reply.DecodeMilliseconds;ElapsedMs=$timer.ElapsedMilliseconds;PixelSha256=$pixelHash;
                ParentWorkingSet=$own.WorkingSet64;ParentCpuMs=$own.TotalProcessorTime.TotalMilliseconds;ParentHandles=$own.HandleCount;
                WorkerWorkingSet=$renderer.WorkingSet64;WorkerPeakWorkingSet=$renderer.PeakWorkingSet64;WorkerCpuMs=$renderer.TotalProcessorTime.TotalMilliseconds;WorkerHandles=$renderer.HandleCount;PrivateRuntime=$true})
        }
        if((Get-FileHash -LiteralPath $path).Hash -ne $before){throw 'SOURCE_FIXTURE_CHANGED'}
    }
    $renderer.StandardInput.Close();if(-not $renderer.WaitForExit(15000) -or $renderer.ExitCode -ne 0){throw 'RENDERER_SHUTDOWN_FAILED'};$null=$renderErrors.GetAwaiter().GetResult()
    $phase='browser-startup-boundary'
    foreach($relative in @('BrowserHost/DocView.Browser.Host.exe','LegacyBrowserHost/DocView.Browser.LegacyHost.exe')){
        $child=Start-Helper $relative;$errors=$child.StandardError.ReadToEndAsync();$child.StandardInput.Close()
        $notice=Reply $child
        if(-not $child.WaitForExit(15000) -or $child.ExitCode -ne 1 -or $notice.State -ne 3){throw 'BROWSER_OWNER_EOF_NOT_REJECTED'}
        $null=$errors.GetAwaiter().GetResult()
        $rows.Add([pscustomobject]@{Helper=$relative;PrivateRuntime=$true;NoOwnerRejected=$true;NormalProcessExit=$true;EngineNavigationVerified=$false})
    }
    Write-DocViewScenarioJson (Join-Path $artifact 'result.json') ([pscustomobject]@{Success=$true;SourceFixturesUnchanged=$true;Rows=$rows.ToArray();NativeDecoder=$true;BrowserScope='Actual private-runtime startup and owner EOF rejection, no CEF/IE navigation claim';Corpus='Generated project-owned small TIFF/PDF; no stress/benchmark sweep';GlobalRuntimeRequiredForPublishedHelpers=$false})
}catch{Write-DocViewScenarioJson (Join-Path $artifact 'result.json') ([pscustomobject]@{Success=$false;FirstFailurePhase=$phase;FailureType=$_.Exception.GetType().Name});throw}
finally{foreach($child in $children){if(-not $child.HasExited){$child.StandardInput.Close();$null=$child.WaitForExit(1000)};$child.Dispose()};$own.Dispose()}
