#requires -Version 5.1
<#
.SYNOPSIS
Rejects an installed shared .NET runtime in an explicitly owned published process.
.DESCRIPTION
Dot-sourced by finite publication GUI scenarios. This reads only the supplied owned
process modules, never scans unrelated applications and does not log module paths.
It confirms runtime origin on this VM, not portability to a clean Windows machine.
#>
function Assert-DocViewPublishedRuntime([Diagnostics.Process]$OwnedProcess, [string]$PublicationExecutable) {
    $OwnedProcess.Refresh()
    $runtime = @($OwnedProcess.Modules | Where-Object ModuleName -eq 'coreclr.dll')
    if ($runtime.Count -ne 1) { throw 'Owned process has no unique loaded .NET runtime.' }
    $runtimePath = [IO.Path]::GetFullPath($runtime[0].FileName)
    $publicationRoot = [IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($PublicationExecutable)).TrimEnd('\') + '\'
    $receipt = Get-Content -LiteralPath (Join-Path $publicationRoot 'publish-receipt.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    if($receipt.PrivateSharedRuntime){
        $expectedRuntime=Join-Path $publicationRoot ('Runtime\shared\Microsoft.NETCore.App\' + $receipt.RuntimeVersion + '\coreclr.dll')
        if($runtimePath -ne $expectedRuntime){throw 'Owned process did not load the packaged private shared runtime.'}
        return
    }
    if ($OwnedProcess.ProcessName -eq 'DocView.Presentation.Wpf') {
        $extractionRoot = if ($env:DOTNET_BUNDLE_EXTRACT_BASE_DIR) { [IO.Path]::GetFullPath($env:DOTNET_BUNDLE_EXTRACT_BASE_DIR) } else { Join-Path $env:TEMP '.net' }
        if (-not $runtimePath.StartsWith($extractionRoot.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) {
            throw 'Main executable did not use its extracted self-contained runtime.'
        }
    } elseif ($OwnedProcess.ProcessName -in @('DocView.Imaging.Worker', 'DocView.Browser.Host')) {
        if (-not $runtimePath.StartsWith($publicationRoot, [StringComparison]::OrdinalIgnoreCase)) {
            throw 'Helper did not load the runtime in its publication directory.'
        }
    } else { throw 'Runtime probe accepts only an owned DocView application/helper.' }
}
