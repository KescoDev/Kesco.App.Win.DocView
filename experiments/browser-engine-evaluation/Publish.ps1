#requires -Version 5.1
<#
.SYNOPSIS
Publishes the two isolated engine payloads in matching Release/x64/FDD/no-symbol modes; never launches Runtime.
#>
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
foreach ($item in @(@{ Project = 'Harness/Evaluation.Harness.csproj'; Name = 'publish-webview' }, @{ Project = 'CefBaseline/Evaluation.CefBaseline.csproj'; Name = 'publish-cef' })) {
    $target = Join-Path $PSScriptRoot ('.local/' + $item.Name)
    if (Test-Path -LiteralPath $target) { throw 'Publication target exists. Use a fresh checkout or review experiment-local outputs manually.' }
    & dotnet publish (Join-Path $PSScriptRoot $item.Project) -c Release -r win-x64 --self-contained false -o $target -p:PublishSingleFile=false -p:PublishTrimmed=false -p:DebugType=None -p:DebugSymbols=false -p:GenerateDocumentationFile=false -v:minimal
    if ($LASTEXITCODE -ne 0) { throw 'Isolated publication failed.' }
}
& dotnet build (Join-Path $PSScriptRoot 'Supervisor/Evaluation.Supervisor.csproj') -c Release -v:minimal
if ($LASTEXITCODE -ne 0) { throw 'Supervisor build failed.' }
