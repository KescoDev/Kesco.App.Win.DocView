$ErrorActionPreference='Stop'
$root=Join-Path $env:TEMP ('DocView-CleanupTest-'+[guid]::NewGuid().ToString('N'))
$null=[IO.Directory]::CreateDirectory($root)
$run=Join-Path $root 'run-1';$null=[IO.Directory]::CreateDirectory($run)
$stamp=[DateTime]::UtcNow
@([pscustomobject]@{Iteration=1;Output=$run})|ConvertTo-Json|Set-Content (Join-Path $root 'runs.json') -Encoding UTF8
@(1,2,3,4)|ForEach-Object {[pscustomobject]@{Id=$_;StartUtcTicks=$stamp.Ticks;Exited=$false}}|ConvertTo-Json|Set-Content (Join-Path $run 'owned-cleanup.json') -Encoding UTF8
function Get-CimInstance {
    param($ClassName,$Filter)
    switch($Filter){
        'ProcessId=1' {return $null}
        'ProcessId=2' {return [pscustomobject]@{CreationDate=$stamp.AddSeconds(1)}}
        'ProcessId=3' {return [pscustomobject]@{CreationDate=$stamp}}
        'ProcessId=4' {throw 'Access denied'}
        default {throw 'Unexpected PID query'}
    }
}
$summary=& (Join-Path $PSScriptRoot 'Confirm-OwnedCleanup.ps1') -SeriesDirectory $root
$rows=Get-Content (Join-Path $root 'cleanup-postmortem.json') -Raw|ConvertFrom-Json
if($summary.OriginalUnverified -ne 4 -or $summary.PostmortemUnverified -ne 2){throw 'Cleanup uncertainty lost'}
if(!($rows|Where-Object Id -eq 1).OwnedProcessAbsent -or !($rows|Where-Object Id -eq 2).OwnedProcessAbsent){throw 'Absent/reused PID not recognized'}
if(($rows|Where-Object Id -eq 3).OwnedProcessAbsent -or ($rows|Where-Object Id -eq 4).OwnedProcessAbsent){throw 'Same process/unreadable metadata became false success'}
$original=Get-Content (Join-Path $run 'owned-cleanup.json') -Raw|ConvertFrom-Json
if(@($original|Where-Object Exited).Count){throw 'Original receipts were overwritten'}
'PASS: absent/reused PID recognized; same start and access denied remain unverified; original receipts preserved'