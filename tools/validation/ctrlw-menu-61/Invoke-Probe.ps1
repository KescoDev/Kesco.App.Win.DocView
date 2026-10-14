#requires -Version 5.1
[CmdletBinding()]
param([switch]$SkipBuild, [string]$ArtifactDirectory=(Join-Path ([IO.Path]::GetTempPath()) ('docview-ctrlw61-'+[guid]::NewGuid().ToString('N'))))
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
if(-not $SkipBuild){
    & dotnet build (Join-Path $PSScriptRoot 'CtrlWMenuProbe.csproj') -c Release -p:DocViewTiffBackend=Native -v:q
    if($LASTEXITCODE -ne 0){throw 'CtrlW probe build failed.'}
}
$artifact=[IO.Path]::GetFullPath($ArtifactDirectory)
if(Test-Path -LiteralPath $artifact){throw 'New artifact directory required.'}
New-Item -ItemType Directory -Path $artifact | Out-Null
$exe=Join-Path $PSScriptRoot 'bin/tiff/Native/Release/net10.0-windows/CtrlWMenuProbe.exe'
$start=[Diagnostics.ProcessStartInfo]::new($exe,('"'+$artifact+'"'))
$start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
$process=[Diagnostics.Process]::Start($start)
$identity=$process.StartTime.ToUniversalTime().Ticks
$stdout=$process.StandardOutput.ReadToEndAsync();$stderr=$process.StandardError.ReadToEndAsync()
try {
    if(-not $process.WaitForExit(55000)){throw 'Owned CtrlW probe deadline.'}
    [IO.File]::WriteAllText((Join-Path $artifact 'stdout.txt'),$stdout.GetAwaiter().GetResult())
    [IO.File]::WriteAllText((Join-Path $artifact 'stderr.txt'),$stderr.GetAwaiter().GetResult())
    if(Test-Path -LiteralPath (Join-Path $artifact 'failure.txt')){Get-Content -LiteralPath (Join-Path $artifact 'failure.txt') -Encoding UTF8 | Write-Host}
    Get-Content -LiteralPath (Join-Path $artifact 'result.json') -Encoding UTF8
    if($process.ExitCode -ne 0){throw ('CtrlW probe failed: '+$artifact)}
    Write-Output $artifact
} finally {
    if(-not $process.HasExited -and $process.StartTime.ToUniversalTime().Ticks -eq $identity){$process.Kill();$null=$process.WaitForExit(10000)}
    $process.Dispose()
}
