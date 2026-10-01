<#
.SYNOPSIS
Checks state publication while the supervisor-equivalent reader keeps its file open.
#>
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
. "$PSScriptRoot\Write-DocViewUiScenarioState.ps1"
$path=Join-Path $env:TEMP ('docview-state-contract-'+[guid]::NewGuid().ToString('N')+'.json')
$reader=$null
try{
    Write-DocViewScenarioJson $path ([pscustomobject]@{Version=0;LastAction='initial'})
    $reader=[IO.FileStream]::new($path,[IO.FileMode]::Open,[IO.FileAccess]::Read,([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
    for($version=1;$version -le 200;$version++){Write-DocViewScenarioJson $path ([pscustomobject]@{Version=$version;LastAction='shared write';ExpectedState='supervisor can read'})}
    $reader.Dispose();$reader=$null
    $state=[IO.File]::ReadAllText($path) | ConvertFrom-Json
    if($state.Version -ne 200 -or $state.LastAction -ne 'shared write'){throw 'State publication lost the final version.'}
    Write-Host 'INFO: PASS — 200 state writes with an open supervisor-equivalent reader.'
}finally{if($reader){$reader.Dispose()};if(Test-Path -LiteralPath $path){Remove-Item -LiteralPath $path}}
