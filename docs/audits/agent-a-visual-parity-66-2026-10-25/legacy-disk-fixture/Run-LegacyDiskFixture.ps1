param(
    [Parameter(Mandatory)][string] $FixtureExecutable,
    [Parameter(Mandatory)][string] $LegacyExecutable,
    [Parameter(Mandatory)][string] $OutputDirectory
)
$ErrorActionPreference = 'Stop'
foreach ($path in @($FixtureExecutable,$LegacyExecutable,$OutputDirectory)) {
    if (-not [IO.Path]::IsPathFullyQualified($path) -or $path.Contains('"')) { throw 'Absolute unquoted paths required.' }
}
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Fresh output directory required.' }
# Root must coordinate desktop/safety before invoking this script. Compile alone never invokes it.
$startArguments = '"' + $LegacyExecutable + '" "' + $OutputDirectory + '"'
# Root explicitly coordinates a visible real form for this diagnostic capture.
$owned = Start-Process -FilePath $FixtureExecutable -ArgumentList $startArguments -PassThru -WindowStyle Normal
$timedOut = $false
try {
    if (-not $owned.WaitForExit(90000)) {
        $timedOut = $true
        # Kill only the process object created above and its owned child tree.
        $owned.Kill($true)
        $owned.WaitForExit(10000) | Out-Null
    }
    if (-not (Test-Path -LiteralPath $OutputDirectory)) { New-Item -ItemType Directory -Path $OutputDirectory | Out-Null }
    [ordered]@{
        SchemaVersion=1; Purpose='DIAGNOSTIC_BINARY_FORM_FIXTURE'; NormalAppBaseline=$false
        ProcessId=$owned.Id; TimedOut=$timedOut; DeadlineSeconds=90; ExitCode=$owned.ExitCode
        FixtureSha256=(Get-FileHash -LiteralPath $FixtureExecutable).Hash
        LegacySha256=(Get-FileHash -LiteralPath $LegacyExecutable).Hash
        SourceBinaryEquivalence='UNKNOWN'; CollectionCompleted=(!$timedOut -and $owned.ExitCode -eq 0)
        RuntimeBaselineAccepted=$false; DownloadMailCatalogInvokedBySupervisor=$false
    } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $OutputDirectory 'supervisor.json') -Encoding utf8
    if ($timedOut -or $owned.ExitCode -ne 0) { throw 'Diagnostic incomplete/failed; inspect owned receipt.' }
} finally { $owned.Dispose() }
