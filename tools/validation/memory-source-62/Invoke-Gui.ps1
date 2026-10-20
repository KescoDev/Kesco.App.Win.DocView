#requires -Version 5.1
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Worker,[Parameter(Mandatory)][string]$ArtifactDirectory,[switch]$SkipBuild,
    [ValidateSet('TIF','PDF')][string]$Format='TIF',[switch]$FullPageCache)
$ErrorActionPreference='Stop'
if(-not $SkipBuild){
    & dotnet build (Join-Path $PSScriptRoot 'MemorySourceGuiProbe.csproj') -c Release -p:DocViewTiffBackend=Native -v:q
    if($LASTEXITCODE -ne 0){throw 'GUI probe build failed.'}
}
$artifact=[IO.Path]::GetFullPath($ArtifactDirectory)
if(Test-Path -LiteralPath $artifact){throw 'A new artifact directory is required.'}
$null=New-Item -ItemType Directory -Path $artifact
$exe=Join-Path $PSScriptRoot 'bin/tiff/Native/Release/net10.0-windows/MemorySourceGuiProbe.exe'
$start=[Diagnostics.ProcessStartInfo]::new($exe,('"'+$artifact+'" "'+[IO.Path]::GetFullPath($Worker)+'" '+$Format+' '+$FullPageCache.IsPresent))
$start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
$process=[Diagnostics.Process]::Start($start);$identity=$process.StartTime.ToUniversalTime().Ticks
$stdout=$process.StandardOutput.ReadToEndAsync();$stderr=$process.StandardError.ReadToEndAsync()
try{
    if(-not $process.WaitForExit(55000)){throw 'Owned GUI probe deadline.'}
    [IO.File]::WriteAllText((Join-Path $artifact 'stdout.txt'),$stdout.GetAwaiter().GetResult())
    [IO.File]::WriteAllText((Join-Path $artifact 'stderr.txt'),$stderr.GetAwaiter().GetResult())
    if(Test-Path -LiteralPath (Join-Path $artifact 'failure.txt')){Get-Content -LiteralPath (Join-Path $artifact 'failure.txt') -Encoding UTF8}
    if($process.ExitCode -ne 0){throw ('GUI probe failed: '+$artifact)}
    Get-Content -LiteralPath (Join-Path $artifact 'result.json') -Encoding UTF8
}finally{
    if(-not $process.HasExited -and $process.StartTime.ToUniversalTime().Ticks -eq $identity){$process.Kill();$null=$process.WaitForExit(10000)}
    $process.Dispose()
}
