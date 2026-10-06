#requires -Version 5.1
<#
.SYNOPSIS
Deletes only this experiment's profiles/dumps after its processes have exited; never modifies installed Runtime.
#>
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$experimentRoot = [IO.Path]::GetFullPath($PSScriptRoot).TrimEnd('\')
$localRoot = [IO.Path]::GetFullPath((Join-Path $experimentRoot '.local')).TrimEnd('\')
$target = [IO.Path]::GetFullPath((Join-Path $localRoot 'profiles'))
if ($target -ne ($localRoot + '\profiles') -or -not $target.StartsWith($experimentRoot + '\.local\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Unsafe cleanup target.' }
if (Get-Process -Name 'Evaluation.Harness','Evaluation.Supervisor' -ErrorAction SilentlyContinue) { throw 'Evaluation is still active; defer cleanup.' }
if (-not (Test-Path -LiteralPath $target)) { return }
foreach ($path in @($localRoot, $target)) { if ((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse cleanup root refused.' } }
if (Get-ChildItem -LiteralPath $target -Recurse -Force | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint }) { throw 'Reparse descendant refused.' }
Remove-Item -LiteralPath $target -Recurse -Force
