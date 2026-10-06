#requires -Version 5.1
<#
.SYNOPSIS
Reads an artifact inventory without changing the artifact; writes only experiment-local CSV/summary/ZIP.
.DESCRIPTION
Logical file bytes, not allocated disk extents or deduplicated hardlinks. SHA256 aggregate is the UTF8
encoding of ordinal-sorted relative-path<TAB>length<TAB>file-hash<LF> records. Compression leaves all assets intact.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Source, [Parameter(Mandatory)][ValidatePattern('^[a-z0-9-]{1,40}$')][string]$Label, [switch]$Zip)
$ErrorActionPreference = 'Stop'
$sourceRoot = [IO.Path]::GetFullPath($Source).TrimEnd('\')
$localRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '.local'))
$destination = Join-Path $localRoot ('inventory-' + $Label)
if (Test-Path -LiteralPath $destination) { throw 'Inventory label already exists.' }
$null = New-Item -ItemType Directory -Path $destination -Force
$records = @(Get-ChildItem -LiteralPath $sourceRoot -File -Recurse | ForEach-Object {
    if ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Do not traverse artifact reparse files.' }
    $relative = $_.FullName.Substring($sourceRoot.Length + 1).Replace('\', '/')
    $category = if ($relative -match '^Runtime/|^shared/|^host/fxr/|^dotnet.exe$') { 'dotnet-runtime' }
      elseif ($relative -match '^\d{4}-\d{2}-\d{2}/|\.jsonl$') { 'operational-data' }
      elseif ($relative -match '(^|/)licenses/|(^|/)notices/') { 'notices' }
      elseif ($relative -match '\.pdb$|\.xml$') { 'symbols-docs' }
      elseif ($relative -match 'Microsoft.Web.WebView2|WebView2Loader') { 'browser-adapter' }
      elseif ($relative -match '(^|/)(libcef|CefSharp|chrome_|icudtl|resources.pak|v8_|d3dcompiler|dxcompiler|dxil|vk_|vulkan|Ijwhost)|(^|/)locales/') { 'cef' }
      elseif ($relative -match '^ImagingWorker/|Skia|pdfium|tiff|jpeg|zstd|Tiff|Native') { 'imaging' }
      elseif ($relative -match 'DocView\.|Evaluation\.|Microsoft.Web.WebView2|WebView2Loader') { 'managed-app-adapter' }
      else { 'resources-other' }
    [pscustomobject]@{ RelativePath = $relative; Bytes = $_.Length; Category = $category; SHA256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant() }
})
$records | Sort-Object RelativePath | Export-Csv -LiteralPath (Join-Path $destination 'files.csv') -NoTypeInformation -Encoding UTF8
$lines = [string[]]@($records | ForEach-Object { $_.RelativePath + "`t" + $_.Bytes.ToString([Globalization.CultureInfo]::InvariantCulture) + "`t" + $_.SHA256 })
[Array]::Sort($lines, [StringComparer]::Ordinal)
$hash = [Security.Cryptography.SHA256]::Create()
try { $aggregate = ([BitConverter]::ToString($hash.ComputeHash([Text.Encoding]::UTF8.GetBytes(($lines -join "`n") + "`n")))).Replace('-', '').ToLowerInvariant() } finally { $hash.Dispose() }
$summary = [ordered]@{ Label = $Label; FileCount = $records.Count; Bytes = ($records | Measure-Object Bytes -Sum).Sum; AggregateSHA256 = $aggregate; Categories = @($records | Group-Object Category | ForEach-Object { @{ Category = $_.Name; Bytes = ($_.Group | Measure-Object Bytes -Sum).Sum; Files = $_.Count } }); ZipBytes = $null }
if ($Zip) {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = Join-Path $destination 'artifact.zip'
    [IO.Compression.ZipFile]::CreateFromDirectory($sourceRoot, $archive, [IO.Compression.CompressionLevel]::Optimal, $false)
    $summary.ZipBytes = (Get-Item -LiteralPath $archive).Length
}
$summary | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $destination 'summary.json') -Encoding UTF8
$summary | ConvertTo-Json -Depth 6
