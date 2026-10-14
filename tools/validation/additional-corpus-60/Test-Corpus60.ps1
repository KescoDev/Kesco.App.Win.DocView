[CmdletBinding()]
param(
    [string]$CorpusRoot = 'C:\docView_migration\additional_corpus\Files',
    [string]$EvidenceRoot = 'C:\docView_migration\artifacts\AgentB-Corpus60',
    [ValidateSet('Managed', 'Native', 'Both')][string]$Backend = 'Both',
    [ValidateRange(1, 65535)][int]$SourceCodePage,
    [string]$OnlyFile
)
$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..'))
$corpusPath = (Resolve-Path -LiteralPath $CorpusRoot).Path.TrimEnd('\')
$invocationRoot = [IO.Path]::GetFullPath((Join-Path $EvidenceRoot ('additional-corpus-' + [guid]::NewGuid().ToString('N'))))
if ($invocationRoot.StartsWith($corpusPath + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Evidence must be outside the read-only corpus.' }
New-Item -ItemType Directory -Path $invocationRoot | Out-Null
$backends = if ($Backend -eq 'Both') { @('Managed', 'Native') } else { @($Backend) }
Push-Location -LiteralPath $repoRoot
try {
    foreach ($selected in $backends) {
        & dotnet build src/DocView.Imaging.Worker/DocView.Imaging.Worker.csproj -c Release "-p:DocViewTiffBackend=$selected" -v:q *> (Join-Path $invocationRoot "worker-$selected-build.txt")
        if ($LASTEXITCODE -ne 0) { throw "Worker build failed: $selected" }
        & dotnet build tools/validation/additional-corpus-60/Corpus60.csproj -c Release "-p:DocViewTiffBackend=$selected" -v:q *> (Join-Path $invocationRoot "probe-$selected-build.txt")
        if ($LASTEXITCODE -ne 0) { throw "Probe build failed: $selected" }
        $target = Join-Path $invocationRoot $selected
        $exe = Join-Path $repoRoot "tools\validation\additional-corpus-60\bin\tiff\$selected\Release\net10.0-windows\Corpus60.exe"
        $arguments = @($corpusPath, $target, $selected)
        if ($PSBoundParameters.ContainsKey('SourceCodePage')) { $arguments += [string]$SourceCodePage }
        if ($OnlyFile) {
            if (-not $PSBoundParameters.ContainsKey('SourceCodePage')) { throw 'OnlyFile requires an explicit SourceCodePage.' }
            $arguments += $OnlyFile
        }
        if ($arguments | Where-Object { $_.Contains('"') }) { throw 'Unsupported quote in argument.' }
        # Use the owned Process object directly: Windows PowerShell 5.1 Start-Process
        # can return a null ExitCode after redirected output and Refresh().
        $start = New-Object Diagnostics.ProcessStartInfo
        $start.FileName = $exe
        $start.Arguments = ($arguments | ForEach-Object { '"' + $_ + '"' }) -join ' '
        $start.UseShellExecute = $false
        $start.CreateNoWindow = $true
        $start.RedirectStandardOutput = $true
        $start.RedirectStandardError = $true
        $process = New-Object Diagnostics.Process
        $process.StartInfo = $start
        if (-not $process.Start()) { throw "Owned probe start failed: $selected" }
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        try {
            $deadline = [DateTime]::UtcNow.AddMinutes(30)
            while (-not $process.WaitForExit(1000)) {
                if ([DateTime]::UtcNow -ge $deadline) { throw "Owned corpus probe deadline: $selected" }
            }
            [IO.File]::WriteAllText((Join-Path $invocationRoot "$selected-stdout.txt"), $stdout.GetAwaiter().GetResult())
            [IO.File]::WriteAllText((Join-Path $invocationRoot "$selected-stderr.txt"), $stderr.GetAwaiter().GetResult())
            if ($process.ExitCode -ne 0) { throw "Corpus probe failed: $selected exit $($process.ExitCode)" }
        }
        finally {
            if (-not $process.HasExited) {
                # The live owned Process object identifies this invocation; include only its descendants.
                & taskkill.exe /PID $process.Id /T /F | Out-Null
                $process.WaitForExit(5000) | Out-Null
            }
            $process.Dispose()
        }
        $report = Get-Content -LiteralPath (Join-Path $target 'corpus.json') -Encoding UTF8 -Raw | ConvertFrom-Json
        $report.Files | Group-Object Format, Outcome | Select-Object @{n='Backend';e={$selected}}, Name, Count | Format-Table
    }
}
finally { Pop-Location }
Write-Output "Evidence: $invocationRoot"
