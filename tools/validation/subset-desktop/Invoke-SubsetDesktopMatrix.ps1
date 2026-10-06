<#
.SYNOPSIS
Runs the subset GUI matrix sequentially; every child remains independently supervised.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArtifactDirectory)
$ErrorActionPreference='Stop'
$null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
$rows=[Collections.Generic.List[object]]::new()
$cases=@('Save','Discard','Copy','UnknownFirst','UnknownSecond','CloseChooser','CloseSave','CloseConfirm','CloseSubmit','InterleavedFirst')
$uncCases=@('Save','Discard','Copy','UnknownFirst','UnknownSecond','InterleavedFirst')
try{
    foreach($stand in @('local','unc')){
        foreach($case in $(if($stand -eq 'local'){$cases}else{$uncCases})){
            $folder=Join-Path $ArtifactDirectory ($stand+'-'+$case.ToLowerInvariant())
            & "$PSScriptRoot\Test-DocViewSubsetDesktop.ps1" -ArtifactDirectory $folder -Case $case -Unc:($stand -eq 'unc') | Out-Host
            $receipt=Get-Content (Join-Path $folder 'result.json') -Raw -Encoding UTF8 | ConvertFrom-Json
            if(-not $receipt.Success -or $receipt.NativeExitCode -ne 0){throw 'Missing actual successful scenario exit'}
            $rows.Add([pscustomobject]@{Stand=$stand;Case=$case;Success=$true;NativeExitCode=$receipt.NativeExitCode})
        }
    }
    [pscustomobject]@{Success=$true;Expected=16;Completed=$rows.Count;Scenarios=$rows;ProductionParity=$false} |
        ConvertTo-Json -Depth 6 | Set-Content (Join-Path $ArtifactDirectory 'matrix.json') -Encoding UTF8
}catch{
    [pscustomobject]@{Success=$false;Expected=16;Completed=$rows.Count;Scenarios=$rows;Failure=[string]$_} |
        ConvertTo-Json -Depth 6 | Set-Content (Join-Path $ArtifactDirectory 'matrix.json') -Encoding UTF8
    throw
}
