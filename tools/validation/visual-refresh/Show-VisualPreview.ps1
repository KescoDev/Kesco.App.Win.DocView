param([ValidateSet('light', 'dark', 'legacy')][string]$Theme = 'light')
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'VisualRefresh.Probe.csproj'
$output = Join-Path $PSScriptRoot 'bin/tiff/Managed/Debug/net10.0-windows/VisualRefresh.Probe.dll'
$evidence = Join-Path $env:TEMP 'DocView-VisualRefresh-Preview'
dotnet build $project -p:DocViewSkipPublishedWorkers=true -v:q -clp:ErrorsOnly
if ($LASTEXITCODE -ne 0) { throw 'Preview build failed.' }
# The user explicitly launches these two interactive windows; no SQL or production composition is used.
# Closing LookupWindow finishes the preview and drains its synthetic main window.
dotnet $output $evidence $Theme --preview
exit $LASTEXITCODE
