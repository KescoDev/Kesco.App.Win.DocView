param(
    [ValidateSet('Managed','Native')][string]$Backend = 'Managed',
    [string]$SourceRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path,
    [string]$EvidenceRoot = (Join-Path 'C:\docView_migration\artifacts' ('B57-' + [guid]::NewGuid().ToString('N'))),
    [string]$CorpusPdf,
    [string]$CorpusTif,
    [switch]$Sql,
    [switch]$Forms,
    [switch]$DesktopInput
)
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'Proof\B57.Proof.csproj'
$evidence = [IO.Path]::GetFullPath($EvidenceRoot)
New-Item -ItemType Directory -Path $evidence -Force | Out-Null
$binary = Join-Path $evidence 'bin'
& dotnet build $project -c Release "-p:DocViewTiffBackend=$Backend" "-p:DocViewSourceRoot=$SourceRoot" "-p:ProofOutputPath=$binary\" -p:WarningLevel=0 -v quiet *> (Join-Path $evidence 'build.txt')
if ($LASTEXITCODE -ne 0) { throw "Build failed; see $evidence\build.txt" }
$arguments = @(('"{0}"' -f $evidence), ('"{0}"' -f (Join-Path $binary 'ImagingWorker\DocView.Imaging.Worker.exe')))
if ($Sql) { $arguments += '--sql' }
if ($Forms) { $arguments += '--forms' }
if ($DesktopInput) { $arguments += '--desktop-input' }
if ($CorpusPdf) { $arguments += ('"--corpus-pdf={0}"' -f ([IO.Path]::GetFullPath($CorpusPdf))) }
if ($CorpusTif) { $arguments += ('"--corpus-tif={0}"' -f ([IO.Path]::GetFullPath($CorpusTif))) }
$owned = $null
try {
    $owned = Start-Process -FilePath (Join-Path $binary 'B57.Proof.exe') -ArgumentList $arguments -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $evidence 'stdout.txt') -RedirectStandardError (Join-Path $evidence 'stderr.txt')
    $null = $owned.Handle
    $identity = @{ Pid=$owned.Id; StartTimeUtcTicks=$owned.StartTime.ToUniversalTime().Ticks; SessionId=$owned.SessionId }
    $identity | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $evidence 'owned-main.json') -Encoding UTF8
    $watch = [Diagnostics.Stopwatch]::StartNew()
    while (-not $owned.WaitForExit(1000)) { if ($watch.Elapsed.TotalMinutes -gt 8) { throw 'Owned proof exceeded supervisor deadline' } }
    if ($owned.ExitCode -ne 0) { throw "Proof failed ($($owned.ExitCode)); see $evidence\proof.json" }
    Get-Content -LiteralPath (Join-Path $evidence 'proof.json') -Raw | ConvertFrom-Json | Select-Object Passed,Failure,SourceVersion,Backend
}
finally {
    if ($owned -and -not $owned.HasExited) {
        $current = Get-Process -Id $identity.Pid -ErrorAction SilentlyContinue
        if ($current -and $current.StartTime.ToUniversalTime().Ticks -eq $identity.StartTimeUtcTicks -and $current.SessionId -eq $identity.SessionId) {
            & taskkill.exe /PID $identity.Pid /T /F | Out-Null
            $owned.WaitForExit(10000) | Out-Null
        }
    }
    @{ Released = ($null -eq $owned -or $owned.HasExited); OwnedPid = $identity.Pid; Guard = 'None'; ForeignCleanup = $false } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $evidence 'release.json') -Encoding UTF8
    if ($owned) { $owned.Dispose() }
}
